using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Hangfire.Storage;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed class SecurityMonitoringJob(CokerDbContext db, IHttpClientFactory clients, IBackgroundJobClient jobs,
    JobStorage storage, ILogger<SecurityMonitoringJob> logger)
{
    public const string ClientName = "SecurityAdvisories";
    private Dictionary<string, SecurityFinding>? findings;

    public async Task<long> RequestAsync(long? userId, CancellationToken token)
    {
        using var connection = storage.GetConnection();
        using var guard = connection.AcquireDistributedLock("security-monitoring-request", TimeSpan.FromSeconds(10));
        var now = DateTime.UtcNow;
        var active = await db.SecurityScans.SingleOrDefaultAsync(x => x.ActiveKey == "security-monitoring", token);
        if (active != null && active.RequestedAtUtc > now.AddHours(-1)) return active.Id;
        if (active != null)
        {
            active.ActiveKey = null; active.Status = "Failed"; active.CompletedAtUtc = now;
            active.Summary = "工作逾時或未完成派送，請重新檢查；不能視為沒有風險。";
            await db.SaveChangesAsync(token);
        }
        var scan = new SecurityScan { RequestedAtUtc = now, RequestedBy = userId, ActiveKey = "security-monitoring" };
        db.SecurityScans.Add(scan);
        await db.SaveChangesAsync(token);
        try { jobs.Enqueue<SecurityMonitoringJob>(job => job.RunAsync(scan.Id, CancellationToken.None)); }
        catch
        {
            scan.ActiveKey = null; scan.Status = "Failed"; scan.CompletedAtUtc = DateTime.UtcNow;
            scan.Summary = "工作派送失敗，請稍後重試。";
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        return scan.Id;
    }

    public async Task ScheduledAsync(CancellationToken token)
    {
        await RequestAsync(null, token);
    }

    [DisableConcurrentExecution(3600)]
    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(long scanId, CancellationToken token)
    {
        var scan = await db.SecurityScans.SingleAsync(x => x.Id == scanId, token);
        if (scan.Status != "Queued" || scan.ActiveKey == null) return;
        scan.Status = "Running"; scan.StartedAtUtc = DateTime.UtcNow; scan.Summary = "正在取得公告並比對主機版本";
        await db.SaveChangesAsync(token);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(40));
        var workToken = deadline.Token;
        var problems = new List<string>();
        var notifications = new List<SecurityFinding>();
        try
        {
            var states = await db.ProvisioningAgentStatuses.AsNoTracking().Select(x => new { x.ServerId, x.LastSeenAtUtc }).ToListAsync(workToken);
            var inventoryRows = await db.SecurityInventories.AsNoTracking().ToListAsync(workToken);
            var latest = inventoryRows.GroupBy(x => x.ServerId).Select(x => x.OrderByDescending(r => r.CollectedAtUtc).ThenByDescending(r => r.Id).First()).ToArray();
            foreach (var server in states)
                if (!latest.Any(x => x.ServerId == server.ServerId)) problems.Add("部分已監聽主機尚未回報版本盤點");
            var inventories = new List<(string ServerId, SecurityInventory Snapshot)>();
            foreach (var row in latest)
            {
                var snapshot = JsonSerializer.Deserialize<SecurityInventory>(row.SnapshotJson)!;
                if (row.Fingerprint.Length == 0 || row.LastReportedAtUtc < DateTime.UtcNow.AddHours(-24) || row.LastError != null
                    || snapshot.OsInventoryComplete == false
                    || !states.Any(x => x.ServerId == row.ServerId && x.LastSeenAtUtc > DateTime.UtcNow.AddMinutes(-10)))
                { problems.Add("部分主機離線、盤點失敗或資料過期，結果待確認"); continue; }
                if (snapshot.Error != null) problems.Add("部分主機的作業系統資訊已更新，但應用程式盤點尚未完整");
                inventories.Add((row.ServerId, snapshot));
            }
            if (inventories.Count == 0) throw new InvalidOperationException("No current inventory");
            var before = await db.SecurityFindings.AsNoTracking().Select(x => new { x.Id, x.IsClosed, x.AssessmentKind })
                .ToDictionaryAsync(x => x.Id, x => x, workToken);
            var servers = inventories.Select(x => x.ServerId).ToArray();
            findings = (await db.SecurityFindings.Where(x => servers.Contains(x.ServerId)).ToListAsync(workToken))
                .ToDictionary(x => x.FindingKey, StringComparer.Ordinal);
            var knownKeys = findings.Keys.ToHashSet(StringComparer.Ordinal);
            // Host facts can prove a legacy platform mismatch even when the remote source is unavailable.
            foreach (var host in inventories)
                foreach (var prior in findings.Values.Where(x => x.ServerId == host.ServerId
                    && (!x.IsClosed || x.AssessmentKind == "")
                    && x.SourceUrl.StartsWith("https://msrc.microsoft.com/", StringComparison.OrdinalIgnoreCase)))
                    if (SecurityAdvisories.Applicable(prior.Product, host.Snapshot) == false)
                        SecurityFindingLifecycle.Apply(db, prior, new("NotApplicable", "重新盤點確認作業系統、安裝型態、架構或版本不適用"), scan.Id);
            await db.SaveChangesAsync(workToken);
            using var client = clients.CreateClient(ClientName);
            // Official .NET release metadata for each installed runtime line, used when MSRC omits the fixed version.
            var dotnet = new Dictionary<string, DotnetLine>(StringComparer.Ordinal);
            foreach (var line in inventories.SelectMany(x => x.Snapshot.Products)
                .Where(x => x.Name is "Microsoft.NETCore.App" or "Microsoft.AspNetCore.App" && x.Usage is "Installed" or "Loaded" or "BundledRuntime")
                .Select(x => Regex.Match(x.Version, @"^(\d+)\.(\d+)\.\d+")).Where(x => x.Success)
                .Select(x => x.Groups[1].Value + "." + x.Groups[2].Value).Distinct())
            {
                try
                {
                    dotnet[line] = SecurityAdvisories.ParseDotnetReleases(await DownloadAsync(client,
                        $"https://builds.dotnet.microsoft.com/dotnet/release-metadata/{line}/releases.json", workToken));
                }
                catch (Exception ex) when (!workToken.IsCancellationRequested)
                { problems.Add("部分 .NET 官方版本資訊取得失敗"); logger.LogWarning(".NET release metadata {Line} failed: {Type} {Message}", line, ex.GetType().Name, ex.Message); }
            }
            try
            {
                var updates = await ReadMsrcIndexAsync(client, workToken);
                var processedAdvisories = new HashSet<string>(StringComparer.Ordinal);
                foreach (var update in updates.OrderByDescending(x => SecurityAdvisories.UtcDate(x.GetProperty("CurrentReleaseDate"))))
                {
                    var id = update.GetProperty("ID").GetString() ?? "";
                    if (!Regex.IsMatch(id, @"^\d{4}-[A-Za-z]{3}$")) continue;
                    var revision = SecurityAdvisories.UtcDate(update.GetProperty("CurrentReleaseDate"));
                    var source = await db.SecuritySourceDocuments.FindAsync([id], workToken);
                    try
                    {
                        string json;
                        if (source != null && source.RevisionAtUtc >= revision) json = source.Json;
                        else
                        {
                            json = await DownloadAsync(client, "https://api.msrc.microsoft.com/cvrf/v3.0/cvrf/" + id, workToken);
                            // Validate before replacing the last usable source.
                            _ = SecurityAdvisories.ParseMsrc(json, revision);
                            if (source == null) { source = new SecuritySourceDocument { Id = id }; db.SecuritySourceDocuments.Add(source); }
                            source.RevisionAtUtc = revision; source.Json = json;
                            await db.SaveChangesAsync(workToken);
                        }
                        foreach (var advisory in SecurityAdvisories.ParseMsrc(json, revision).Where(x => MonitoredProduct(x.Product)))
                        {
                            if (!processedAdvisories.Add(advisory.Cve + "|" + advisory.Product)) continue;
                            foreach (var host in inventories)
                            {
                                var applicable = SecurityAdvisories.Applicable(advisory.Product, host.Snapshot);
                                var assessment = SecurityAdvisories.Assess(advisory, host.Snapshot, dotnet);
                                var key = SecurityAdvisories.Hash(host.ServerId + "|" + advisory.Cve + "|" + advisory.Product);
                                if ((applicable != true || assessment.IsClosed) && !knownKeys.Contains(key)) continue;
                                await SaveFindingAsync(host.ServerId, advisory, scan.Id, false, notifications, workToken,
                                    assessment, applicable == true);
                            }
                        }
                        await db.SaveChangesAsync(workToken);
                        db.Entry(source!).State = EntityState.Detached;
                    }
                    catch (Exception ex) when (!workToken.IsCancellationRequested && ex is not DbUpdateException)
                    { problems.Add("部分 Microsoft 公告取得或解析失敗"); logger.LogWarning("Security document {Document} failed: {Type} {Message}", id, ex.GetType().Name, ex.Message); }
                }
            }
            catch (Exception ex) when (!workToken.IsCancellationRequested && ex is not DbUpdateException)
            { problems.Add("Microsoft 公告來源檢查失敗"); logger.LogWarning("MSRC scan failed: {Type}", ex.GetType().Name); }

            // Exact deployed NuGet versions; OSV does not receive machine names, paths or credentials.
            var packageHosts = inventories.Where(x => x.Snapshot.PackageInventoryComplete).ToArray();
            var packages = packageHosts.SelectMany(x => x.Snapshot.Products).Where(x => x.Usage == "NuGet").Distinct().ToArray();
            var packagesComplete = true;
            foreach (var package in packages)
            {
                try
                {
                    var advisories = await ReadPackageAsync(client, package, workToken);
                    foreach (var advisory in advisories)
                        foreach (var host in packageHosts.Where(x => x.Snapshot.Products.Contains(package)))
                            await SaveFindingAsync(host.ServerId, advisory, scan.Id, true, notifications, workToken);
                    foreach (var host in packageHosts.Where(x => x.Snapshot.Products.Contains(package)))
                        await ReconcilePackageAsync(host.ServerId, package, advisories, scan.Id, workToken);
                    await db.SaveChangesAsync(workToken);
                }
                catch (Exception ex) when (!workToken.IsCancellationRequested && ex is not DbUpdateException)
                { packagesComplete = false; problems.Add("部分 NuGet 套件公告查詢失敗"); logger.LogWarning("NuGet advisory query failed: {Type}", ex.GetType().Name); }
            }
            if (packagesComplete)
                foreach (var host in inventories.Where(x => x.Snapshot.PackageInventoryComplete))
                {
                    var current = host.Snapshot.Products.Where(x => x.Usage == "NuGet").Select(x => x.Name + " " + x.Version).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var prior in await db.SecurityFindings.Where(x => x.ServerId == host.ServerId && !x.IsClosed
                        && x.SourceUrl.StartsWith("https://osv.dev/")).ToListAsync(workToken))
                        if (!current.Contains(prior.Product)) SecurityFindingLifecycle.Apply(db, prior,
                            new("NotApplicable", "目前啟用應用程式的完整盤點已無此受影響套件版本"), scan.Id);
                }
            await db.SaveChangesAsync(workToken);
            var noticeCount = await PublishNotificationsAsync(workToken);
            var after = await db.SecurityFindings.AsNoTracking().Select(x => new { x.Id, x.IsClosed, x.ScanId, x.AssessmentKind }).ToListAsync(workToken);
            scan.Status = problems.Count == 0 ? "Completed" : "Partial";
            scan.Summary = $"比對 {inventories.Count} 台主機、{packages.Length} 個套件；新增 {after.Count(x => !before.ContainsKey(x.Id))} 筆明細、排除 {after.Count(x => x.IsClosed && x.AssessmentKind == "NotApplicable" && before.TryGetValue(x.Id, out var prior) && (!prior.IsClosed || prior.AssessmentKind != "NotApplicable"))} 筆、關閉 {after.Count(x => x.IsClosed && x.AssessmentKind != "NotApplicable" && before.TryGetValue(x.Id, out var prior) && !prior.IsClosed)} 筆、重新開啟 {after.Count(x => !x.IsClosed && before.TryGetValue(x.Id, out var prior) && prior.IsClosed)} 筆；"
                + $"仍追蹤 {after.Count(x => !x.IsClosed)} 筆（其中 {after.Count(x => !x.IsClosed && x.ScanId != scan.Id)} 筆本次未重新判定）；新增或更新 {noticeCount} 則資安提醒。"
                + string.Join("；", problems.Distinct());
        }
        catch (Exception ex)
        {
            scan.Status = "Failed";
            scan.Summary = "檢查未完成：主機盤點不可用、來源失敗或執行中斷；已取得的項目保留，不代表沒有其他風險。";
            logger.LogWarning("Security scan {ScanId} failed: {Type}", scanId, ex.GetType().Name);
        }
        finally
        {
            findings = null;
            // A failed SQL batch must not be committed accidentally while recording the failed run.
            foreach (var entry in db.ChangeTracker.Entries().Where(x => !ReferenceEquals(x.Entity, scan)).ToArray())
                entry.State = EntityState.Detached;
            scan.ActiveKey = null; scan.CompletedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    internal async Task SaveFindingAsync(string server, SecurityAdvisory advisory, long scanId, bool exactPackage,
        List<SecurityFinding> notifications, CancellationToken token, SecurityAssessment? assessment = null, bool allowCreate = true)
    {
        var key = SecurityAdvisories.Hash(server + "|" + advisory.Cve + "|" + advisory.Product);
        var finding = findings != null ? findings.GetValueOrDefault(key)
            : db.SecurityFindings.Local.FirstOrDefault(x => x.FindingKey == key)
                ?? await db.SecurityFindings.SingleOrDefaultAsync(x => x.FindingKey == key, token);
        if (finding != null && advisory.UpdatedAtUtc < finding.SourceUpdatedAtUtc) return;
        if (finding?.IsClosed == true && assessment?.Kind == "Unknown") return;
        if (finding == null)
        {
            if (!allowCreate || assessment?.IsClosed == true) return;
            finding = new SecurityFinding { FindingKey = key, ServerId = server, Cve = advisory.Cve, Product = advisory.Product };
            db.SecurityFindings.Add(finding);
            findings?.Add(key, finding);
        }
        var changed = finding.Revision != advisory.Revision || finding.IsClosed;
        finding.Title = advisory.Title; finding.Severity = advisory.Severity; finding.SourceUrl = advisory.Url;
        finding.SourceUpdatedAtUtc = advisory.UpdatedAtUtc; finding.LastSeenAtUtc = DateTime.UtcNow;
        finding.ScanId = scanId; finding.Revision = advisory.Revision;
        finding.FixedVersions = string.Join(", ", (advisory.Fixes ?? []).Select(x => x.Version).Distinct());
        finding.FixKnowledgeBases = string.Join(", ", (advisory.Fixes ?? []).Select(x => x.KnowledgeBase).Where(x => x != null).Distinct());
        SecurityFindingLifecycle.Apply(db, finding, assessment ?? new("Affected", exactPackage
            ? "部署版本符合公告受影響範圍" : "產品符合公告範圍，尚待核對修補版本", true), scanId);
        if (changed && finding.NotificationEligible) notifications.Add(finding);
    }

    private static bool MonitoredProduct(string product) => product.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase)
        || product.StartsWith(".NET ", StringComparison.OrdinalIgnoreCase) || product.StartsWith("ASP.NET Core ", StringComparison.OrdinalIgnoreCase)
        || SecurityAdvisories.IsFrameworkProduct(product);

    internal async Task ReconcilePackageAsync(string server, SecurityProduct package, IReadOnlyList<SecurityAdvisory> advisories, long scanId, CancellationToken token)
    {
        var product = package.Name + " " + package.Version;
        var ids = advisories.Select(x => x.Cve).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var prior in await db.SecurityFindings.Where(x => x.ServerId == server && x.Product == product && !x.IsClosed
            && x.SourceUrl.StartsWith("https://osv.dev/")).ToListAsync(token))
            if (!ids.Contains(prior.Cve)) SecurityFindingLifecycle.Apply(db, prior,
                new("NotApplicable", "完整套件公告查詢已不再將目前版本列為受影響"), scanId);
    }

    internal async Task<int> PublishNotificationsAsync(CancellationToken token)
    {
        var notices = await db.SystemAnnouncements.Where(x => x.SystemAdministratorsOnly && !x.IsDeleted).ToListAsync(token);
        var findingsByCve = await db.SecurityFindings.AsNoTracking().ToListAsync(token);
        var active = await db.SecurityFindings.Where(x => !x.IsClosed && x.NotificationEligible).ToListAsync(token);
        var count = 0;
        var groups = active.GroupBy(x => x.Cve).ToDictionary(x => x.Key, x => x.OrderBy(r => r.ServerId).ThenBy(r => r.Product).ToArray());
        foreach (var old in notices.Where(x => x.Status == SystemAnnouncementStatusEnum.發佈))
        {
            var cve = old.SecurityCve ?? Regex.Match(old.Title, @"(?:CVE-\d{4}-\d+|GHSA-[\w-]+)").Value;
            var known = findingsByCve.Where(x => x.Cve == cve).ToArray();
            if (old.SecurityCve == null && groups.ContainsKey(cve) || known.Length > 0 && known.All(x => x.IsClosed))
                old.Status = SystemAnnouncementStatusEnum.草稿;
        }
        foreach (var (cve, findings) in groups)
        {
            var fingerprint = SecurityAdvisories.Hash(string.Join("|", findings.Select(x => x.ServerId + x.Product + x.Revision + x.Assessment)));
            var prior = notices.Where(x => x.SecurityCve == cve).OrderByDescending(x => x.Id).FirstOrDefault();
            if (prior?.SecurityFingerprint == fingerprint && prior.Status == SystemAnnouncementStatusEnum.發佈) continue;
            foreach (var old in notices.Where(x => x.SecurityCve == cve)) old.Status = SystemAnnouncementStatusEnum.草稿;
            static string E(string value) => WebUtility.HtmlEncode(value);
            var now = DateTime.UtcNow;
            var severity = findings.OrderByDescending(x => x.Severity switch { "Critical" => 3, "High" => 2, _ => 1 }).First().Severity;
            db.SystemAnnouncements.Add(new SystemAnnouncement { SystemAdministratorsOnly = true, SecurityCve = cve,
                SecurityFingerprint = fingerprint, Status = SystemAnnouncementStatusEnum.發佈, CreationTime = DateTime.Now,
                PublishDate = now.AddHours(8).Date, Title = $"【資安提醒】{cve}（{SeverityLabel(severity)}）",
                Content = $"<p>{E(findings[0].Title)}</p><ul>" + string.Join("", findings.Select(x =>
                    $"<li>{E(x.ServerId)}：{E(x.Product)} — {E(x.Assessment)}</li>"))
                    + "</ul><p><a href=\"/SecurityMonitoring/Index\">查看資安監控紀錄</a></p>" });
            foreach (var finding in findings) finding.NotifiedAtUtc = now;
            count++;
        }
        await db.SaveChangesAsync(token);
        return count;
    }

    public static string SeverityLabel(string severity) => severity switch
    { "Critical" => "重大", "High" => "高", "Medium" => "中", "Low" => "低", _ => "待確認" };

    private static async Task<List<JsonElement>> ReadMsrcIndexAsync(HttpClient client, CancellationToken token)
    {
        var result = new List<JsonElement>();
        string? url = "https://api.msrc.microsoft.com/cvrf/v3.0/updates";
        var visited = new HashSet<string>();
        while (url != null)
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https" || uri.Host != "api.msrc.microsoft.com" || !uri.IsDefaultPort
                || uri.UserInfo.Length > 0 || !uri.AbsolutePath.Equals("/cvrf/v3.0/updates", StringComparison.OrdinalIgnoreCase)
                || !visited.Add(url) || visited.Count > 100) throw new InvalidDataException("Invalid MSRC pagination");
            using var page = JsonDocument.Parse(await DownloadAsync(client, url, token));
            if (!page.RootElement.TryGetProperty("value", out var items) || items.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Invalid MSRC index");
            result.AddRange(items.EnumerateArray().Select(x => x.Clone()));
            url = page.RootElement.TryGetProperty("@odata.nextLink", out var next) ? next.GetString() : null;
        }
        if (!result.Any(x => x.TryGetProperty("ID", out var id) && Regex.IsMatch(id.GetString() ?? "", @"^\d{4}-[A-Za-z]{3}$")))
            throw new InvalidDataException("Empty MSRC index");
        return result;
    }

    private static async Task<List<SecurityAdvisory>> ReadPackageAsync(HttpClient client, SecurityProduct package, CancellationToken token)
    {
        var result = new List<SecurityAdvisory>();
        var visited = new HashSet<string>();
        string? pageToken = null;
        do
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.osv.dev/v1/query")
            { Content = JsonContent.Create(new { package = new { name = package.Name, ecosystem = "NuGet" }, version = package.Version, page_token = pageToken }) };
            var json = await SendAsync(client, request, token);
            result.AddRange(SecurityAdvisories.ParseOsv(json, package));
            using var page = JsonDocument.Parse(json);
            pageToken = page.RootElement.TryGetProperty("next_page_token", out var next) ? next.GetString() : null;
            if (pageToken != null && (pageToken.Length > 4096 || !visited.Add(pageToken) || visited.Count > 100))
                throw new InvalidDataException("Invalid OSV pagination");
        } while (!string.IsNullOrEmpty(pageToken));
        return result;
    }

    private static async Task<string> DownloadAsync(HttpClient client, string url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        return await SendAsync(client, request, token);
    }
    private static async Task<string> SendAsync(HttpClient client, HttpRequestMessage request, CancellationToken token)
    {
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        const int limit = 64 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("Advisory response too large");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(bytes, token)) > 0)
        {
            if (buffer.Length + count > limit) throw new InvalidDataException("Advisory response too large");
            await buffer.WriteAsync(bytes.AsMemory(0, count), token);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }
}
