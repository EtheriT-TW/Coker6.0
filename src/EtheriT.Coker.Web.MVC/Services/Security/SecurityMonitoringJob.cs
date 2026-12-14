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
                if (row.Fingerprint.Length == 0 || row.LastReportedAtUtc < DateTime.UtcNow.AddHours(-24) || row.LastError != null
                    || !states.Any(x => x.ServerId == row.ServerId && x.LastSeenAtUtc > DateTime.UtcNow.AddMinutes(-10)))
                { problems.Add("部分主機離線、盤點失敗或資料過期，結果待確認"); continue; }
                inventories.Add((row.ServerId, JsonSerializer.Deserialize<SecurityInventory>(row.SnapshotJson)!));
            }
            if (inventories.Count == 0) throw new InvalidOperationException("No current inventory");
            using var client = clients.CreateClient(ClientName);
            try
            {
                var updates = await ReadMsrcIndexAsync(client, workToken);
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
                        foreach (var advisory in SecurityAdvisories.ParseMsrc(json, revision))
                            foreach (var host in inventories.Where(x => SecurityAdvisories.Matches(advisory.Product, x.Snapshot)))
                                await SaveFindingAsync(host.ServerId, advisory, scan.Id, false, notifications, workToken);
                        await db.SaveChangesAsync(workToken);
                        db.Entry(source!).State = EntityState.Detached;
                    }
                    catch (Exception ex) when (!workToken.IsCancellationRequested && ex is not DbUpdateException)
                    { problems.Add("部分 Microsoft 公告取得或解析失敗"); logger.LogWarning("Security document {Document} failed: {Type}", id, ex.GetType().Name); }
                }
            }
            catch (Exception ex) when (!workToken.IsCancellationRequested && ex is not DbUpdateException)
            { problems.Add("Microsoft 公告來源檢查失敗"); logger.LogWarning("MSRC scan failed: {Type}", ex.GetType().Name); }

            // Exact deployed NuGet versions; OSV does not receive machine names, paths or credentials.
            var packages = inventories.SelectMany(x => x.Snapshot.Products).Where(x => x.Usage == "NuGet").Distinct().ToArray();
            foreach (var package in packages)
            {
                try
                {
                    foreach (var advisory in await ReadPackageAsync(client, package, workToken))
                        foreach (var host in inventories.Where(x => x.Snapshot.Products.Contains(package)))
                            await SaveFindingAsync(host.ServerId, advisory, scan.Id, true, notifications, workToken);
                    await db.SaveChangesAsync(workToken);
                }
                catch (Exception ex) when (!workToken.IsCancellationRequested && ex is not DbUpdateException)
                { problems.Add("部分 NuGet 套件公告查詢失敗"); logger.LogWarning("NuGet advisory query failed: {Type}", ex.GetType().Name); }
            }
            scan.Status = problems.Count == 0 ? "Completed" : "Partial";
            scan.Summary = $"比對 {inventories.Count} 台主機、{packages.Length} 個套件；本次新增或更新 {notifications.Count} 項中風險以上提醒。"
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
            // A failed SQL batch must not be committed accidentally while recording the failed run.
            foreach (var entry in db.ChangeTracker.Entries().Where(x => !ReferenceEquals(x.Entity, scan)).ToArray())
                entry.State = EntityState.Detached;
            scan.ActiveKey = null; scan.CompletedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    internal async Task SaveFindingAsync(string server, SecurityAdvisory advisory, long scanId, bool exactPackage,
        List<SecurityFinding> notifications, CancellationToken token)
    {
        var key = SecurityAdvisories.Hash(server + "|" + advisory.Cve + "|" + advisory.Product);
        var finding = db.SecurityFindings.Local.FirstOrDefault(x => x.FindingKey == key)
            ?? await db.SecurityFindings.SingleOrDefaultAsync(x => x.FindingKey == key, token);
        if (finding != null && advisory.UpdatedAtUtc < finding.SourceUpdatedAtUtc) return;
        if (finding == null)
        {
            finding = new SecurityFinding { FindingKey = key, ServerId = server, Cve = advisory.Cve, Product = advisory.Product };
            db.SecurityFindings.Add(finding);
        }
        var changed = finding.Revision != advisory.Revision;
        finding.Title = advisory.Title; finding.Severity = advisory.Severity; finding.SourceUrl = advisory.Url;
        finding.SourceUpdatedAtUtc = advisory.UpdatedAtUtc; finding.LastSeenAtUtc = DateTime.UtcNow;
        finding.ScanId = scanId; finding.Revision = advisory.Revision;
        finding.Assessment = exactPackage ? "版本符合公告受影響範圍，需評估使用條件及修補" : "待確認：產品符合公告範圍，尚未核對 KB 與修補狀態";
        if (!changed || !SecurityAdvisories.Notifiable(advisory.Severity)) return;
        var now = DateTime.UtcNow;
        finding.NotifiedAtUtc = now;
        // Announcement and deduplication marker commit together. Retrying cannot create a second announcement.
        static string E(string value) => WebUtility.HtmlEncode(value);
        var title = $"【資安更新】{advisory.Cve}（{SeverityLabel(advisory.Severity)}）";
        db.SystemAnnouncements.Add(new SystemAnnouncement { Title = title[..Math.Min(100, title.Length)],
            Content = $"<p>主機：{E(server)}</p><p>{E(advisory.Title)}</p><p>產品：{E(advisory.Product)}</p><p>{E(finding.Assessment)}</p>"
                + $"<p>建議依官方公告核對適用條件、修補版本及服務影響。</p><p><a href=\"{E(advisory.Url)}\" rel=\"noopener noreferrer\">查看原始公告</a></p>"
                + "<p><a href=\"/SecurityMonitoring/Index\">查看資安監控紀錄</a></p>",
            SystemAdministratorsOnly = true, PublishDate = now.AddHours(8).Date, CreationTime = DateTime.Now,
            Status = SystemAnnouncementStatusEnum.發佈 });
        notifications.Add(finding);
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
