using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EtheriT.Coker.Application.Configuration;

namespace EtheriT.Coker.Application.SiteCrawl;

// RestoreId：還原到這一列要復原到哪個版本之前；null＝目前版本，或在全站清除之前（不能用匯入紀錄還原）。
// IsFull：清除站台資料（全站或指定類別）或它的還原，沒有新增／更新筆數；FullRestoreId：可以還原的清除版本。
public sealed record SiteImportHistoryRow(string Label, DateTime? Time, string? UserName, int Created, int Updated, string? RestoreId,
    bool IsFull = false, string? FullRestoreId = null);

public sealed class SiteImportHistory(CokerDbContext db, LoginUserData user, SiteCrawlStateStore states,
    SiteImportRecorder recorder, IOptions<FileCleanupOptions> fileOptions, ILogger<SiteImportHistory> logger)
{
    internal static readonly SiteImportVersionKind[] ClearKinds = [SiteImportVersionKind.FullClear, SiteImportVersionKind.PartialClear];
    internal static readonly SiteImportVersionKind[] FullKinds = [.. ClearKinds, SiteImportVersionKind.FullRestore];

    // 匯入紀錄的數量只算使用者看得到的資料，不算標籤綁定、圖片綁定這類附屬資料。
    private static readonly string[] Counted =
        [nameof(WebMenu), "Article", nameof(Prod), nameof(Marquee), nameof(FooterTemplate), nameof(TemplateSections)];

    public Task<OldUrlPage> OldUrlsAsync(long websiteId, string? keyword, OldUrlKind? kind, int page, CancellationToken token) =>
        OldUrlRedirect.ListAsync(db, websiteId, keyword, kind, page, token);

    internal async Task<SiteImportVersion> BeginAsync(SiteImportVersionKind kind, long websiteId, string orgName,
        long? taskId, string? sourceUrl, string? note = null)
    {
        var userId = await user.GetUserId();
        var version = new SiteImportVersion
        {
            FK_WebsiteId = websiteId,
            FK_BackgroundTaskId = taskId,
            Kind = kind,
            SourceUrl = sourceUrl,
            Note = note,
            StateJson = await states.ReadTextAsync(orgName, CancellationToken.None),
            CreationTime = DateTime.Now,
            CreatorUserId = userId
        };
        db.Set<SiteImportVersion>().Add(version);
        await db.SaveChangesAsync();
        recorder.Start(version.Id, websiteId);
        return version;
    }

    internal async Task<long> BeginOrResumeImportAsync(long site, string orgName, long taskId, string sourceUrl)
    {
        var id = await db.SiteImportVersions.Where(x => x.FK_WebsiteId == site && x.FK_BackgroundTaskId == taskId
                && x.Kind == SiteImportVersionKind.Import)
            .OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync();
        if (id is null) return (await BeginAsync(SiteImportVersionKind.Import, site, orgName, taskId, sourceUrl)).Id;
        recorder.Start(id.Value, site);
        return id.Value;
    }

    // 沒有任何異動的匯入不留版本。
    internal async Task EndAsync(long versionId)
    {
        recorder.Stop();
        try
        {
            if (!await db.SiteImportChanges.AnyAsync(x => x.FK_VersionId == versionId))
                await db.SiteImportVersions.Where(x => x.Id == versionId).ExecuteDeleteAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not finish site import version {VersionId}", versionId);
        }
    }

    // 匯入後的套用衝突、下架算進同一次匯入；更新前的匯入沒有版本，不記錄。
    internal async Task<IDisposable> ResumeAsync(long websiteId, long taskId, CancellationToken token)
    {
        var id = await db.SiteImportVersions.Where(x => x.FK_WebsiteId == websiteId && x.FK_BackgroundTaskId == taskId
                && x.Kind == SiteImportVersionKind.Import)
            .OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(token);
        if (id is { } versionId) recorder.Start(versionId, websiteId);
        return new Recording(recorder);
    }

    public async Task<IReadOnlyList<SiteImportHistoryRow>> ListAsync(long websiteId, CancellationToken token)
    {
        var versions = await db.SiteImportVersions.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Kind, x.Note, x.CreationTime, x.CreatorUserId, HadImport = x.StateJson != null }).ToListAsync(token);
        if (versions.Count == 0) return [];
        // 清除站台資料之前的版本不能再用匯入紀錄還原（會把清除一起倒回去），要先還原那次清除。
        var lastFullClear = versions.LastOrDefault(x => ClearKinds.Contains(x.Kind))?.Id ?? 0;
        var restoredClears = (await db.SiteImportVersions.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && x.Kind == SiteImportVersionKind.FullRestore && x.FK_SourceVersionId != null)
            .Select(x => x.FK_SourceVersionId!.Value).ToListAsync(token)).ToHashSet();
        var restorableAfter = DateTime.Now.AddDays(-Math.Max(1, fileOptions.Value.RecycleBinRetentionDays));
        string? RestoreAt(long id) => id > lastFullClear ? id.ToString() : null;
        var counts = (await db.SiteImportChanges.AsNoTracking()
                .Where(x => x.FK_WebsiteId == websiteId && Counted.Contains(x.EntityName))
                .Select(x => new { x.FK_VersionId, x.EntityName, x.EntityId, x.IsCreated }).Distinct().ToListAsync(token))
            .GroupBy(x => x.FK_VersionId)
            .ToDictionary(group => group.Key, group =>
            {
                var items = group.GroupBy(x => (x.EntityName, x.EntityId)).ToList();
                var created = items.Count(x => x.Any(y => y.IsCreated));
                return (Created: created, Updated: items.Count - created);
            });
        var userIds = versions.Select(x => x.CreatorUserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, token);

        var rows = new List<SiteImportHistoryRow>
        {
            new(versions[0].HadImport ? "開始記錄前" : "第一次匯入前", null, null, 0, 0, RestoreAt(versions[0].Id))
        };
        var imports = 0;
        for (var index = 0; index < versions.Count; index++)
        {
            var version = versions[index];
            var label = version.Kind == SiteImportVersionKind.Import ? $"第 {++imports} 次匯入"
                : version.Kind == SiteImportVersionKind.Restore && version.Note != null ? RestoreNote(version.Note) : version.Note ?? "還原";
            var count = counts.GetValueOrDefault(version.Id);
            var isFull = FullKinds.Contains(version.Kind);
            var fullRestoreId = ClearKinds.Contains(version.Kind) && !restoredClears.Contains(version.Id)
                && version.CreationTime >= restorableAfter ? version.Id.ToString() : null;
            rows.Add(new(label, version.CreationTime, names.GetValueOrDefault(version.CreatorUserId), isFull ? 0 : count.Created,
                isFull ? 0 : count.Updated, index + 1 < versions.Count ? RestoreAt(versions[index + 1].Id) : null, isFull, fullRestoreId));
        }
        rows.Reverse();
        return rows;
    }

    // 還原到某個版本後，內容就等於那個版本，所以還原到「還原到「X」」也只寫成還原到「X」。
    private const string RestorePrefix = "還原到「";

    internal static string RestoreNote(string label)
    {
        var note = RestorePrefix + Unwrap(label) + "」";
        return note.Length <= 200 ? note : note[..200];
    }

    private static string Unwrap(string label)
    {
        while (label.StartsWith(RestorePrefix, StringComparison.Ordinal) && label.EndsWith('」'))
            label = label[RestorePrefix.Length..^1];
        return label;
    }

    private sealed class Recording(SiteImportRecorder recorder) : IDisposable
    {
        public void Dispose() => recorder.Stop();
    }
}
