using System.Data;
using System.Net;
using System.Text.Json;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Platform.Models.Provisioning;
using EtheriT.Coker.Web.Platform.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.Platform.Controllers.Api;

[ApiController]
[Route("api/provisioning/tasks")]
public sealed class ProvisioningTasksController(CokerDbContext db, IConfiguration configuration,
    SiteMetricRecorder siteMetricRecorder) : ControllerBase
{
    [HttpGet("servers")]
    public IReadOnlyList<ProvisioningServerDto> GetServers() => GetConfiguredServers()
        .Select(x => new ProvisioningServerDto(x.Id, string.IsNullOrWhiteSpace(x.DisplayName) ? x.Id : x.DisplayName, x.IsDnsServer,
            x.AllowedDnsZones.Where(IsDnsName).Select(zone => zone.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()))
        .ToList();

    [HttpGet("servers/{serverId}/tls")]
    [Authorize(Policy = EtheriT.Coker.Authentication.Backoffice.BackofficeAuthorizationPolicies.PlatformServerControl)]
    public async Task<ActionResult<ServerTlsStatusDto>> GetTlsStatus(string serverId)
    {
        var server = GetConfiguredServers().FirstOrDefault(x => string.Equals(x.Id, serverId, StringComparison.OrdinalIgnoreCase));
        if (server is null) return NotFound();
        var state = await db.ProvisioningAgentStatuses.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ServerId == server.Id, HttpContext.RequestAborted);
        var snapshot = string.IsNullOrWhiteSpace(state?.TlsSnapshotJson)
            ? null : JsonSerializer.Deserialize<TlsSnapshotDto>(state.TlsSnapshotJson);
        var urlIssues = new List<TlsUrlIssueDto>();
        if (snapshot?.Websites is not null)
        {
            // Match the monitoring page's system website scope, rather than IIS running state.
            var defaultUrls = await db.Websites.AsNoTracking()
                .Where(x => !x.IsDeleted && x.DefaultUrl != null && x.DefaultUrl != "")
                .Select(x => new { x.Title, x.DefaultUrl })
                .ToListAsync(HttpContext.RequestAborted);
            var systemHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var website in defaultUrls)
            {
                var host = PlatformDomainName.ToHost(website.DefaultUrl, out var reason);
                if (host is not null) systemHosts.Add(host);
                else urlIssues.Add(new TlsUrlIssueDto("系統網站設定（尚無法確認所屬伺服器）", website.Title,
                    website.DefaultUrl ?? "", reason ?? "無法解析網址。"));
            }
            var activeSites = snapshot.Websites.Where(site => !string.Equals(site.State, "Stopped", StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var site in activeSites)
                foreach (var url in site.HttpsUrls)
                    if (PlatformDomainName.ToHost(url, out var reason) is null)
                        urlIssues.Add(new TlsUrlIssueDto("此伺服器網站回報", site.SiteName, url, reason ?? "無法解析網址。"));
            var additionalPools = (configuration
                .GetSection($"Provisioning:Monitoring:AdditionalApplicationPools:{server.Id}")
                .Get<string[]>() ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var additionalSites = DeserializeList<ProvisioningAppPoolMetricDto>(state?.AppPoolMetricsJson)
                .Where(pool => additionalPools.Contains(pool.ApplicationPoolName))
                .SelectMany(pool => pool.SiteNames)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            snapshot = snapshot with
            {
                Websites = activeSites.Select(site => additionalSites.Contains(site.SiteName)
                    ? site : site with
                    {
                        HttpsUrls = site.HttpsUrls.Where(url =>
                            PlatformDomainName.ToHost(url) is { } host && systemHosts.Contains(host)).ToArray(),
                        HttpsBindings = site.HttpsBindings.Where(binding =>
                            systemHosts.Contains(binding[(binding.LastIndexOf(':') + 1)..].Trim().TrimEnd('.'))).ToArray()
                    })
                    .Where(site => additionalSites.Contains(site.SiteName) || site.HttpsBindings.Count > 0)
                    .ToArray()
            };
        }
        var threshold = DateTime.UtcNow.AddSeconds(-Math.Max(15, configuration.GetValue("Provisioning:AgentOfflineSeconds", 45)));
        return new ServerTlsStatusDto(server.Id, state?.LastSeenAtUtc >= threshold, state?.LastSeenAtUtc, snapshot, urlIssues);
    }

    [HttpGet("agents")]
    public async Task<IReadOnlyList<ProvisioningAgentStatusDto>> GetAgents()
    {
        var configuredServers = GetConfiguredServers();
        var serverIds = configuredServers.Select(x => x.Id).ToList();
        var states = await db.ProvisioningAgentStatuses.AsNoTracking()
            .Where(x => serverIds.Contains(x.ServerId))
            .ToDictionaryAsync(x => x.ServerId, StringComparer.OrdinalIgnoreCase, HttpContext.RequestAborted);
        var websiteRows = await db.Websites.AsNoTracking()
            .Where(x => !x.IsDeleted && x.DefaultUrl != null && x.DefaultUrl != "")
            .Select(x => new { x.OrgName, x.Title, x.DefaultUrl })
            .ToListAsync(HttpContext.RequestAborted);
        var websitesByHost = websiteRows
            .Select(x => new
            {
                Host = PlatformDomainName.ToHost(x.DefaultUrl),
                Name = string.IsNullOrWhiteSpace(x.Title) ? x.OrgName : $"{x.OrgName}｜{x.Title}"
            })
            .Where(x => x.Host is not null && !string.IsNullOrWhiteSpace(x.Name))
            .GroupBy(x => x.Host!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group.Select(x => x.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                StringComparer.OrdinalIgnoreCase);
        var offlineSeconds = Math.Max(15, configuration.GetValue("Provisioning:AgentOfflineSeconds", 45));
        var onlineThreshold = DateTime.UtcNow.AddSeconds(-offlineSeconds);

        return configuredServers.Select(server =>
        {
            states.TryGetValue(server.Id, out var state);
            var additionalPoolNames = configuration
                .GetSection($"Provisioning:Monitoring:AdditionalApplicationPools:{server.Id}")
                .Get<string[]>() ?? [];
            var additionalPools = additionalPoolNames
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var applicationPools = DeserializeList<ProvisioningAppPoolMetricDto>(state?.AppPoolMetricsJson)
                .Select(pool => pool with
                {
                    WebsiteNames = (pool.HostNames ?? [])
                        .SelectMany(host => websitesByHost.TryGetValue(host, out var names) ? names : [])
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                        .ToList()
                })
                .Where(pool =>
                    (pool.WebsiteNames?.Count ?? 0) > 0 ||
                    additionalPools.Contains(pool.ApplicationPoolName))
                .ToList();
            return new ProvisioningAgentStatusDto(
                server.Id,
                string.IsNullOrWhiteSpace(server.DisplayName) ? server.Id : server.DisplayName,
                server.IsDnsServer,
                state?.LastSeenAtUtc >= onlineThreshold,
                state?.WorkerId,
                state?.MachineName,
                state?.AgentVersion,
                state?.DryRun,
                state?.CpuUsagePercent,
                state?.MemoryUsedBytes,
                state?.MemoryTotalBytes,
                state?.MemoryUsagePercent,
                DeserializeList<ProvisioningDiskMetricDto>(state?.DiskMetricsJson),
                applicationPools,
                state?.LastSeenAtUtc,
                siteMetricRecorder.Enabled);
        }).ToList();
    }

    [HttpGet("agents/{serverId}/site-metrics")]
    public async Task<ActionResult<ProvisioningSiteMetricHistoryDto>> GetSiteMetrics(string serverId,
        [FromQuery] string applicationPoolName, [FromQuery] int hours = 1)
    {
        var server = GetConfiguredServers().FirstOrDefault(x => string.Equals(x.Id, serverId, StringComparison.OrdinalIgnoreCase));
        if (server == null) return NotFound();
        if (string.IsNullOrWhiteSpace(applicationPoolName) || applicationPoolName.Length > 200) return BadRequest();
        var to = DateTime.UtcNow;
        var from = to.AddHours(-Math.Clamp(hours, 1, 168));
        var seconds = Math.Max(30, configuration.GetValue("Provisioning:HistorySampleSeconds", 60));
        if (!siteMetricRecorder.Enabled)
            return new ProvisioningSiteMetricHistoryDto(false, server.Id, applicationPoolName, from, to, seconds, []);
        var samples = await db.ProvisioningSiteMetricSamples.AsNoTracking()
            .Where(s => s.ServerId == server.Id && s.ApplicationPoolName == applicationPoolName
                && s.SampledAtUtc >= from && s.SampledAtUtc <= to)
            // 七天、最短 30 秒取樣共 20,160 個間隔，另保留一筆邊界樣本。
            .OrderByDescending(s => s.SampledAtUtc).Take(20161).ToListAsync(HttpContext.RequestAborted);
        return new ProvisioningSiteMetricHistoryDto(true, server.Id, applicationPoolName, from, to, seconds,
            samples.OrderBy(s => s.SampledAtUtc).Select(s => new ProvisioningSiteMetricPointDto(
                DateTime.SpecifyKind(s.SampledAtUtc, DateTimeKind.Utc), s.PrivateMemoryBytes, s.WorkingSetBytes,
                s.CpuUsagePercent, s.OnlineVisitors, DeserializeList<int>(s.ProcessIdsJson),
                DeserializeList<long>(s.WebsiteIdsJson), DeserializeList<string>(s.WebsiteNamesJson),
                s.RuntimeMetricsJson == null ? null : DeserializeList<RuntimeMetricSnapshotDto>(s.RuntimeMetricsJson))).ToArray());
    }

    [HttpGet("agents/{serverId}/metrics")]
    public async Task<ActionResult<ProvisioningMetricHistoryDto>> GetMetrics(string serverId, [FromQuery] int days = 1)
    {
        var configuredServer = GetConfiguredServers().FirstOrDefault(x =>
            string.Equals(x.Id, serverId, StringComparison.OrdinalIgnoreCase));
        if (configuredServer is null) return NotFound();

        days = Math.Clamp(days, 1, 30);
        var toUtc = DateTime.UtcNow;
        var fromUtc = toUtc.AddDays(-days);
        var bucketMinutes = days switch { <= 1 => 5, <= 7 => 30, _ => 60 };
        var samples = await db.ProvisioningMetricSamples.AsNoTracking()
            .Where(x => x.ServerId == configuredServer.Id && x.SampledAtUtc >= fromUtc && x.SampledAtUtc <= toUtc)
            .OrderBy(x => x.SampledAtUtc)
            .ToListAsync(HttpContext.RequestAborted);

        var serverMetrics = samples
            .GroupBy(x => BucketTime(x.SampledAtUtc, bucketMinutes))
            .Select(group => new ProvisioningServerMetricPointDto(
                group.Key,
                Average(group.Select(x => x.CpuUsagePercent)),
                Average(group.Select(x => x.MemoryUsagePercent)),
                AverageLong(group.Select(x => x.MemoryUsedBytes)),
                AverageLong(group.Select(x => x.MemoryTotalBytes))))
            .ToList();
        var diskSamples = samples.SelectMany(sample =>
                DeserializeList<ProvisioningDiskMetricDto>(sample.DiskMetricsJson)
                    .Select(disk => new { sample.SampledAtUtc, Disk = disk }))
            .GroupBy(x => new { x.Disk.Name, x.Disk.VolumeLabel })
            .Select(disk => new ProvisioningDiskMetricSeriesDto(
                disk.Key.Name,
                disk.Key.VolumeLabel,
                disk.GroupBy(x => BucketTime(x.SampledAtUtc, bucketMinutes))
                    .Select(group => new ProvisioningDiskMetricPointDto(
                        group.Key,
                        group.Average(x => x.Disk.UsagePercent),
                        AverageLong(group.Select(x => x.Disk.UsedBytes)) ?? 0,
                        AverageLong(group.Select(x => x.Disk.TotalBytes)) ?? 0,
                        AverageLong(group.Select(x => x.Disk.FreeBytes)) ?? 0))
                    .OrderBy(x => x.SampledAtUtc)
                    .ToList()))
            .OrderBy(x => x.Name)
            .ToList();

        return new ProvisioningMetricHistoryDto(
            configuredServer.Id, fromUtc, toUtc, bucketMinutes, serverMetrics, diskSamples);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProvisioningTaskDto>>> GetList(
        [FromQuery] string? serverId = null, [FromQuery] ProvisioningTaskStatus? status = null)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value)) return BadRequest();
        var query = db.ProvisioningTasks.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(serverId)) query = query.Where(x => x.TargetServerId == serverId);
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        var tasks = await query
            .OrderByDescending(x => x.Id)
            .Take(100)
            .ToListAsync(HttpContext.RequestAborted);
        return tasks.Select(ToDto).ToList();
    }

    [HttpPost]
    [Authorize(Policy = EtheriT.Coker.Authentication.Backoffice.BackofficeAuthorizationPolicies.PlatformServerControl)]
    public async Task<ActionResult<ProvisioningTaskDto>> Create(CreateProvisioningTaskRequest request)
    {
        Validate(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var task = new ProvisioningTask
        {
            TargetServerId = request.TargetServerId.Trim(),
            Type = request.Type,
            Status = ProvisioningTaskStatus.Pending,
            PayloadJson = JsonSerializer.Serialize(new ProvisioningTaskPayload(
                Clean(request.SiteName), request.StartSite, Clean(request.ZoneName),
                Clean(request.RecordName), Clean(request.IPv4Address),
                NormalizeHosts(request.HostNames), Clean(request.DnsRecordType)?.ToUpperInvariant(),
                request.DnsRecordValue, request.MxPreference)),
            CreatedAtUtc = DateTime.UtcNow
        };
        db.ProvisioningTasks.Add(task);
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        return Created($"/api/provisioning/tasks/{task.Id}", ToDto(task));
    }

    private void Validate(CreateProvisioningTaskRequest request)
    {
        var servers = GetConfiguredServers();
        if (string.IsNullOrWhiteSpace(request.TargetServerId) ||
            !servers.Any(x => string.Equals(x.Id, request.TargetServerId.Trim(), StringComparison.OrdinalIgnoreCase)))
            ModelState.AddModelError(nameof(request.TargetServerId), "目標伺服器不在允許清單中。");

        if (!Enum.IsDefined(request.Type))
            ModelState.AddModelError(nameof(request.Type), "不支援的任務類型。");
        if (request.Type == ProvisioningTaskType.SyncWebsiteBindings)
            ModelState.AddModelError(nameof(request.Type), "網址同步任務只能由網站管理儲存時建立。");

        if (request.Type == ProvisioningTaskType.SetIisSiteState && string.IsNullOrWhiteSpace(request.SiteName))
            ModelState.AddModelError(nameof(request.SiteName), "請輸入 IIS 網站名稱。");

        if (request.Type is ProvisioningTaskType.CreateDnsARecord or ProvisioningTaskType.DeleteDnsARecord or
            ProvisioningTaskType.CreateDnsRecord or ProvisioningTaskType.DeleteDnsRecord)
        {
            var dnsServer = servers.FirstOrDefault(x => x.IsDnsServer &&
                string.Equals(x.Id, request.TargetServerId?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (dnsServer is null)
                ModelState.AddModelError(nameof(request.TargetServerId), "DNS 任務只能交由 DNS Server 執行。");
            if (!IsDnsName(request.ZoneName)) ModelState.AddModelError(nameof(request.ZoneName), "DNS Zone 格式不正確。");
            if (dnsServer is null || !dnsServer.AllowedDnsZones.Any(zone =>
                string.Equals(zone.Trim(), request.ZoneName?.Trim(), StringComparison.OrdinalIgnoreCase)))
                ModelState.AddModelError(nameof(request.ZoneName), "只能操作設定允許的既有 DNS Zone，不能建立 Zone。");
            if (!IsRecordName(request.RecordName)) ModelState.AddModelError(nameof(request.RecordName), "DNS 記錄名稱格式不正確。");
            var legacy = request.Type is ProvisioningTaskType.CreateDnsARecord or ProvisioningTaskType.DeleteDnsARecord;
            var recordType = legacy ? "A" : Clean(request.DnsRecordType)?.ToUpperInvariant();
            var value = legacy ? request.IPv4Address : request.DnsRecordValue;
            switch (recordType)
            {
                case "A":
                    if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                        ModelState.AddModelError(nameof(request.DnsRecordValue), "請輸入正確的 IPv4 位址。");
                    break;
                case "TXT":
                    if (string.IsNullOrWhiteSpace(value) || System.Text.Encoding.UTF8.GetByteCount(value) > 255)
                        ModelState.AddModelError(nameof(request.DnsRecordValue), "TXT 內容需為 1 到 255 個 UTF-8 bytes。");
                    break;
                case "MX":
                case "CNAME":
                    if (!IsDnsName(value?.TrimEnd('.')))
                        ModelState.AddModelError(nameof(request.DnsRecordValue), "請輸入完整目標主機名稱。");
                    if (recordType == "MX" && (request.MxPreference is null or < 0 or > 65535))
                        ModelState.AddModelError(nameof(request.MxPreference), "MX 優先序需為 0 到 65535。");
                    if (recordType == "CNAME" && request.RecordName?.Trim() == "@")
                        ModelState.AddModelError(nameof(request.RecordName), "Zone 根節點不能建立 CNAME。");
                    break;
                default:
                    ModelState.AddModelError(nameof(request.DnsRecordType), "只支援 A、TXT、MX、CNAME。");
                    break;
            }
        }

        if (request.Type == ProvisioningTaskType.InstallSsl)
        {
            if (string.IsNullOrWhiteSpace(request.SiteName))
                ModelState.AddModelError(nameof(request.SiteName), "TLS 安裝必須指定單一 IIS 網站。");
            var hosts = NormalizeHosts(request.HostNames);
            if (hosts.Count == 0) ModelState.AddModelError(nameof(request.HostNames), "請至少輸入一個 SSL 主機名稱。");
            else if (hosts.Count > 100) ModelState.AddModelError(nameof(request.HostNames), "一次最多處理 100 個 SSL 主機名稱。");
            else if (hosts.Any(x => !IsDnsName(x))) ModelState.AddModelError(nameof(request.HostNames), "SSL 主機名稱格式不正確。");
        }
    }

    private static bool IsDnsName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Uri.CheckHostName(value.Trim()) == UriHostNameType.Dns;

    private static bool IsRecordName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && (value.Trim() == "@" ||
        System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), @"\A[a-zA-Z0-9_](?:[a-zA-Z0-9_-]*[a-zA-Z0-9_])?(?:\.[a-zA-Z0-9_](?:[a-zA-Z0-9_-]*[a-zA-Z0-9_])?)*\z") &&
        value.Trim().Length <= 253);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private List<ProvisioningServerOptions> GetConfiguredServers() =>
        (configuration.GetSection("Provisioning:Servers").Get<List<ProvisioningServerOptions>>() ?? [])
            .Where(x => x.ShowInMonitoring && !string.IsNullOrWhiteSpace(x.Id))
            .ToList();

    private static IReadOnlyList<string> NormalizeHosts(IReadOnlyList<string>? hosts) =>
        (hosts ?? []).SelectMany(x => x.Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            .Select(x => x.Trim().ToLowerInvariant())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    internal static ProvisioningTaskDto ToDto(ProvisioningTask task) => new(
        task.Id, task.TargetServerId, task.Type, task.Status,
        JsonSerializer.Deserialize<ProvisioningTaskPayload>(task.PayloadJson) ?? new(null, null, null, null, null, null),
        task.AttemptCount, task.CreatedAtUtc, task.StartedAtUtc, task.CompletedAtUtc, task.ResultMessage);

    private static IReadOnlyList<T> DeserializeList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static DateTime BucketTime(DateTime value, int minutes)
    {
        var ticks = TimeSpan.FromMinutes(minutes).Ticks;
        return new DateTime(value.Ticks / ticks * ticks, DateTimeKind.Utc);
    }

    private static double? Average(IEnumerable<double?> values)
    {
        var available = values.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        return available.Count == 0 ? null : Math.Round(available.Average(), 1);
    }

    private static long? AverageLong(IEnumerable<long> values)
    {
        var available = values.ToList();
        return available.Count == 0 ? null : (long)available.Average(x => (double)x);
    }
}

[ApiController]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("api/provisioning/agent/tasks")]
public sealed class ProvisioningAgentTasksController(
    CokerDbContext db,
    ProvisioningAgentAuthenticator authenticator,
    IConfiguration configuration,
    SiteMetricRecorder siteMetricRecorder,
    ILogger<ProvisioningAgentTasksController> logger) : ControllerBase
{
    private const string ApiKeyHeader = "X-Provisioning-Key";

    [HttpGet("tls-snapshot")]
    public async Task<ActionResult<TlsSnapshotDto>> GetTlsSnapshot([FromQuery] string serverId)
    {
        if (string.IsNullOrWhiteSpace(serverId)) return BadRequest();
        serverId = serverId.Trim();
        if (!Authenticate(serverId)) return Unauthorized();
        var state = await db.ProvisioningAgentStatuses.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ServerId == serverId, HttpContext.RequestAborted);
        if (string.IsNullOrWhiteSpace(state?.TlsSnapshotJson)) return NoContent();
        return Ok(JsonSerializer.Deserialize<TlsSnapshotDto>(state.TlsSnapshotJson));
    }

    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat(ProvisioningAgentHeartbeatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ServerId) || string.IsNullOrWhiteSpace(request.WorkerId)) return BadRequest();
        var serverId = request.ServerId.Trim();
        if (!Authenticate(serverId)) return Unauthorized();

        var state = await db.ProvisioningAgentStatuses
            .FirstOrDefaultAsync(x => x.ServerId == serverId, HttpContext.RequestAborted);
        if (state is null)
        {
            state = new ProvisioningAgentStatus { ServerId = serverId };
            db.ProvisioningAgentStatuses.Add(state);
        }

        state.WorkerId = Truncate(request.WorkerId, 200);
        state.MachineName = Truncate(request.MachineName, 200);
        state.AgentVersion = Truncate(request.AgentVersion, 50);
        state.DryRun = request.DryRun;
        state.CpuUsagePercent = ClampPercent(request.CpuUsagePercent);
        state.MemoryUsedBytes = Math.Max(0, request.MemoryUsedBytes);
        state.MemoryTotalBytes = Math.Max(0, request.MemoryTotalBytes);
        state.MemoryUsagePercent = ClampPercent(request.MemoryUsagePercent);
        var disks = (request.Disks ?? []).Take(32).ToList();
        var applicationPools = (request.ApplicationPools ?? []).Take(1000).ToList();
        state.DiskMetricsJson = JsonSerializer.Serialize(disks);
        state.AppPoolMetricsJson = JsonSerializer.Serialize(applicationPools);
        if (request.TlsSnapshot is not null)
            state.TlsSnapshotJson = JsonSerializer.Serialize(request.TlsSnapshot);
        var now = DateTime.UtcNow;
        state.LastSeenAtUtc = now;

        var sampleSeconds = Math.Max(30, configuration.GetValue("Provisioning:HistorySampleSeconds", 60));
        var lastSampleAt = await db.ProvisioningMetricSamples
            .Where(x => x.ServerId == serverId)
            .MaxAsync(x => (DateTime?)x.SampledAtUtc, HttpContext.RequestAborted);
        var takeSample = lastSampleAt is null || lastSampleAt <= now.AddSeconds(-sampleSeconds);
        if (takeSample)
        {
            db.ProvisioningMetricSamples.Add(new ProvisioningMetricSample
            {
                ServerId = serverId,
                SampledAtUtc = now,
                CpuUsagePercent = state.CpuUsagePercent,
                MemoryUsedBytes = state.MemoryUsedBytes,
                MemoryTotalBytes = state.MemoryTotalBytes,
                MemoryUsagePercent = state.MemoryUsagePercent,
                DiskMetricsJson = state.DiskMetricsJson
            });
            var retentionDays = Math.Clamp(configuration.GetValue("Provisioning:HistoryRetentionDays", 30), 1, 365);
            var expiresBefore = now.AddDays(-retentionDays);
            await db.ProvisioningMetricSamples
                .Where(x => x.SampledAtUtc < expiresBefore)
                .ExecuteDeleteAsync(HttpContext.RequestAborted);
        }
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        // 心跳已先提交；資安盤點寫入失敗（重複鍵、逾時）只記錄警告，不能讓整台主機被判成離線。
        if (request.SecurityInventory is not null)
        {
            try
            {
                await SecurityInventoryRecorder.RecordAsync(db, serverId, request.SecurityInventory, HttpContext.RequestAborted);
                await db.SaveChangesAsync(HttpContext.RequestAborted);
            }
            catch (Exception ex) when (!HttpContext.RequestAborted.IsCancellationRequested)
            {
                foreach (var entry in db.ChangeTracker.Entries<SecurityInventoryRecord>().ToArray()) entry.State = EntityState.Detached;
                logger.LogWarning(ex, "Security inventory was not recorded for {ServerId}", serverId);
            }
        }
        // 現有心跳已先提交；歷史取樣失敗不阻斷目前狀態回報。
        if (takeSample)
            await siteMetricRecorder.RecordAsync(serverId, now, applicationPools, HttpContext.RequestAborted);
        return NoContent();
    }

    [HttpPost("claim")]
    public async Task<ActionResult<ProvisioningTaskDto>> Claim(ClaimProvisioningTaskRequest request)
    {
        if (!Authenticate(request.ServerId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.ServerId) || string.IsNullOrWhiteSpace(request.WorkerId))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Provisioning agent identity is incomplete.",
                Detail = "ServerId and WorkerId are required.",
                Extensions =
                {
                    ["requestId"] = HttpContext.TraceIdentifier,
                    ["serverIdPresent"] = !string.IsNullOrWhiteSpace(request.ServerId),
                    ["serverIdLength"] = request.ServerId?.Length ?? 0,
                    ["workerIdPresent"] = !string.IsNullOrWhiteSpace(request.WorkerId),
                    ["workerIdLength"] = request.WorkerId?.Length ?? 0
                }
            });
        }

        var executionStrategy = db.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync<ActionResult<ProvisioningTaskDto>>(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, HttpContext.RequestAborted);
            var now = DateTime.UtcNow;
            // 無法得知 Worker 中斷前是否已完成主機操作，故逾時任務標記失敗、禁止自動重跑，避免重複重啟或重複異動 DNS。
            await db.ProvisioningTasks
                .Where(x => x.TargetServerId == request.ServerId &&
                    x.Status == ProvisioningTaskStatus.Running && x.LeaseExpiresAtUtc < now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, ProvisioningTaskStatus.Failed)
                    .SetProperty(x => x.CompletedAtUtc, now)
                    .SetProperty(x => x.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(x => x.ResultMessage, "Worker 執行逾時；為避免重複操作，系統未自動重試。請人工確認主機狀態。"),
                    HttpContext.RequestAborted);
            var task = await db.ProvisioningTasks
                .Where(x => x.TargetServerId == request.ServerId &&
                    x.Status == ProvisioningTaskStatus.Pending)
                .OrderBy(x => x.CreatedAtUtc)
                .ThenBy(x => x.Id)
                .FirstOrDefaultAsync(HttpContext.RequestAborted);

            if (task is null)
            {
                await transaction.CommitAsync(HttpContext.RequestAborted);
                return NoContent();
            }

            task.Status = ProvisioningTaskStatus.Running;
            task.ClaimedBy = request.WorkerId.Trim();
            task.StartedAtUtc ??= now;
            task.LeaseExpiresAtUtc = now.AddMinutes(10);
            task.AttemptCount++;
            await db.SaveChangesAsync(HttpContext.RequestAborted);
            await transaction.CommitAsync(HttpContext.RequestAborted);
            return ProvisioningTasksController.ToDto(task);
        });
    }

    [HttpPost("{id:long}/complete")]
    public async Task<IActionResult> Complete(long id, CompleteProvisioningTaskRequest request)
    {
        if (!Authenticate(request.ServerId)) return Unauthorized();
        var task = await db.ProvisioningTasks.FirstOrDefaultAsync(x => x.Id == id, HttpContext.RequestAborted);
        if (task is null) return NotFound();
        if (!string.Equals(task.TargetServerId, request.ServerId, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(task.ClaimedBy, request.WorkerId, StringComparison.Ordinal)) return Conflict();

        task.Status = request.Succeeded ? ProvisioningTaskStatus.Succeeded : ProvisioningTaskStatus.Failed;
        task.CompletedAtUtc = DateTime.UtcNow;
        task.LeaseExpiresAtUtc = null;
        task.ResultMessage = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim()[..Math.Min(request.Message.Trim().Length, 4000)];
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        return NoContent();
    }

    private bool Authenticate(string? serverId)
    {
        return authenticator.IsValid(serverId, Request.Headers[ApiKeyHeader].FirstOrDefault());
    }

    private static string Truncate(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim()[..Math.Min(value.Trim().Length, length)];

    private static double? ClampPercent(double? value) =>
        value is null || double.IsNaN(value.Value) || double.IsInfinity(value.Value)
            ? null
            : Math.Clamp(value.Value, 0, 100);
}
