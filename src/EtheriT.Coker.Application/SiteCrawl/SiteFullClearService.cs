using System.Text.Json;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

public sealed record SiteDataCount(string Group, string Label, int Count);
public sealed record SiteFullClearPreview(string SiteTitle, IReadOnlyList<SiteDataCount> Items, int FileCount, int RetentionDays);
// Id：勾選＝救回清除前的資料（現在的同名資料會刪除）；沒勾＝保留現在的資料。
public sealed record SiteFullRestoreConflict(string Id, string Kind, string Title, string Reason);
public sealed record SiteFullRestorePreview(IReadOnlyList<SiteDataCount> Items, int FileCount,
    IReadOnlyList<SiteFullRestoreConflict> Conflicts, DateTime ExpireTime);
// Kept：還原時選擇保留現在資料的衝突數；FilesKept：清除時還在其他地方使用而沒有移走的檔案；
// FilesFailed：搬到資源回收桶時發生錯誤，有部分檔案沒有處理（細節在系統紀錄）。
public sealed record SiteFullClearResult(int Rows, int Files, int FilesKept, int FilesMissing, int Kept, bool FilesFailed = false);

// 清除全站資料、還原全站清除。由 SiteDataClearBackgroundJob 在背景執行，呼叫前已取得網站匯入的鎖。
public sealed partial class SiteFullClearService(CokerDbContext db, LoginUserData user, SiteCrawlStateStore states,
    SiteCrawlPendingStore pending, SiteImportRecorder recorder, IWebsiteCacheStateAppService cache,
    IFileManagementAppService fileManager, FileReferenceIndexingService references, IFileReferenceScanner scanner, IOptions<FileCleanupOptions> fileOptions,
    ILogger<SiteFullClearService> logger)
{
    private const string RecycleReason = "由清除全站資料移入";
    private const string ClearNote = "清除全站資料";

    private int RetentionDays => Math.Max(1, fileOptions.Value.RecycleBinRetentionDays);

    public async Task<SiteFullClearPreview> PreviewClearAsync(long site, CancellationToken token)
    {
        var items = new List<SiteDataCount>();
        foreach (var table in SiteDataScope.SoftTables.Where(x => x.Label != null))
            items.Add(new(table.Group, table.Label!, await table.CountLiveAsync(db, site, token)));
        foreach (var table in SiteDataScope.BackupTables.Where(x => x.Label != null))
            items.Add(new(table.Group, table.Label!, await table.CountAsync(db, site, token)));
        var website = await db.Websites.AsNoTracking().Where(x => x.Id == site)
            .Select(x => new { x.Title, x.Logo, x.Icon, x.Css }).SingleAsync(token);
        var fields = new[] { website.Logo, website.Icon, website.Css }.Count(x => !string.IsNullOrEmpty(x));
        items.Add(new(SiteDataScope.Setting, "網站 Logo、圖示與全站樣式", fields));
        var files = await db.FileUploads.CountAsync(x => x.FK_WebsiteId == site, token);
        return new(website.Title, items.Where(x => x.Count > 0).ToList(), files, RetentionDays);
    }

    public async Task<SiteFullClearResult> ClearAsync(long site, long taskId, Func<int, string, Task> progress, CancellationToken token)
    {
        var userId = await user.GetUserId();
        var orgName = await user.GetWebsiteOrgName(site);
        var version = await AddClearVersionAsync(site, taskId, SiteImportVersionKind.FullClear, ClearNote, userId, token);
        var marker = new SiteDataMarker(version.CreationTime, userId);
        var steps = SiteDataScope.BackupTables.Count + SiteDataScope.SoftTables.Count;
        var step = 0;
        // 筆數只算預覽列出的主資料（規格、圖片綁定這類附屬資料不算），結果才會和預覽對得起來。
        var rows = 0;

        // 先備份沒有 IsDeleted 的資料：判斷屬於哪個站要靠上層，上層軟刪除後就找不到了。
        foreach (var table in SiteDataScope.BackupTables.Reverse())
        {
            await progress(Percent(++step, steps, 2, 60), "正在備份並清除" + (table.Label ?? "分析統計"));
            var count = await table.BackupAndDeleteAsync(db, site, version.Id, token);
            if (table.Label != null) rows += count;
        }
        foreach (var table in SiteDataScope.SoftTables.Reverse().Where(t => t.EntityType != typeof(M.SiteOldUrl)))
        {
            await progress(Percent(++step, steps, 2, 60), "正在清除" + (table.Label ?? table.Group));
            var count = await table.DeleteAsync(db, site, marker, token);
            if (table.Label != null) rows += count;
        }
        rows += await ClearWebsiteFieldsAsync(site, version.Id, userId, token);

        await progress(65, "正在把圖片與附件移到資源回收桶");
        var (moved, kept, failed) = await RecycleFilesAsync(site, version.Id, userId, null, RecycleReason,
            includeReferenced: false, token);
        await TableOf<M.SiteOldUrl>().DeleteAsync(db, site, marker, token);

        await progress(95, "正在更新網站設定");
        pending.Clear(orgName);
        await states.ReplaceAsync(orgName, null, false);
        foreach (var key in WebsiteCacheKeys.FixedKeys) await cache.TouchByWebsiteIdAsync(site, key);
        return new(rows, moved, kept, 0, 0, failed);
    }

    private async Task<SiteImportVersion> AddClearVersionAsync(long site, long taskId, SiteImportVersionKind kind, string note, long userId,
        CancellationToken token)
    {
        var version = new SiteImportVersion
        {
            FK_WebsiteId = site,
            FK_BackgroundTaskId = taskId,
            Kind = kind,
            Note = note,
            StateJson = await states.ReadTextAsync(await user.GetWebsiteOrgName(site), token),
            CreationTime = TruncateToSecond(DateTime.Now),
            CreatorUserId = userId
        };
        db.SiteImportVersions.Add(version);
        await db.SaveChangesAsync(token);
        return version;
    }

    // 網站 Logo、圖示、全站樣式存在 Website 上，不能整筆刪，清空前把原值記在異動帳。
    private async Task<int> ClearWebsiteFieldsAsync(long site, long versionId, long userId, CancellationToken token)
    {
        var before = await ReadWebsiteFieldsAsync(site, token);
        if (before.Count == 0) return 0;
        db.SiteImportChanges.Add(new SiteImportChange
        {
            FK_VersionId = versionId,
            FK_WebsiteId = site,
            EntityName = nameof(M.Website),
            EntityId = site,
            BeforeJson = JsonSerializer.Serialize(before),
            AfterJson = "{}"
        });
        await db.SaveChangesAsync(token);
        var now = DateTime.Now;
        await db.Websites.Where(x => x.Id == site).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.Logo, (string?)null)
            .SetProperty(x => x.Icon, (string?)null)
            .SetProperty(x => x.Css, (string?)null)
            .SetProperty(x => x.LastModificationTime, (DateTime?)now)
            .SetProperty(x => x.LastModifierUserId, (long?)userId), token);
        return before.Count;
    }

    private async Task<Dictionary<string, string>> ReadWebsiteFieldsAsync(long site, CancellationToken token)
    {
        var website = await db.Websites.AsNoTracking().Where(x => x.Id == site)
            .Select(x => new { x.Logo, x.Icon, x.Css }).SingleAsync(token);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(website.Logo)) values[nameof(M.Website.Logo)] = website.Logo;
        if (!string.IsNullOrEmpty(website.Icon)) values[nameof(M.Website.Icon)] = website.Icon;
        if (!string.IsNullOrEmpty(website.Css)) values[nameof(M.Website.Css)] = website.Css;
        return values;
    }

    // 資料都清掉後重建引用索引，網站裡已經沒有地方在用的檔案才能移走；搬動記在這次的異動帳，還原時照著拿回。
    // fileIds：只處理這些檔案，null＝全部；includeReferenced：連使用中的一起移走。Kept 是處理完還留著的檔案數。
    private async Task<(int Moved, int Kept, bool Failed)> RecycleFilesAsync(long site, long versionId, long userId,
        IReadOnlySet<long>? fileIds, string reason, bool includeReferenced, CancellationToken token)
    {
        var failed = false;
        recorder.Start(versionId, site);
        try
        {
            await references.RebuildWebsiteAsync(site, userId, token);
            var ids = await LiveFileIdsAsync();
            if (ids.Count > 0) await fileManager.MoveFilesToRecycleBinAsync(ids, reason, includeReferenced);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or DbUpdateException)
        {
            db.ChangeTracker.Clear();
            failed = true;
            logger.LogError(ex, "Site data clear could not move files for site {WebsiteId}", site);
        }
        finally
        {
            recorder.Stop();
        }
        var moved = await db.SiteImportChanges.Where(x => x.FK_VersionId == versionId && x.EntityName == nameof(M.FileUpload))
            .Select(x => x.EntityId).Distinct().CountAsync(token);
        return (moved, (await LiveFileIdsAsync()).Count, failed);

        async Task<List<long>> LiveFileIdsAsync()
        {
            var live = await db.FileUploads.Where(x => x.FK_WebsiteId == site).Select(x => x.Id).ToListAsync(token);
            return fileIds == null ? live : live.Where(fileIds.Contains).ToList();
        }
    }

    public async Task<SiteFullRestorePreview> PreviewRestoreAsync(long site, long versionId, CancellationToken token)
    {
        var clear = await LoadClearAsync(site, versionId, token);
        if (clear.Kind == SiteImportVersionKind.PartialClear) return await PreviewPartialRestoreAsync(clear, token);
        var marker = new SiteDataMarker(clear.CreationTime, clear.CreatorUserId);
        var items = new List<SiteDataCount>();
        foreach (var table in SiteDataScope.SoftTables.Where(x => x.Label != null))
            items.Add(new(table.Group, table.Label!, await table.CountMarkedAsync(db, site, marker, token)));
        foreach (var table in SiteDataScope.BackupTables.Where(x => x.Label != null))
            items.Add(new(table.Group, table.Label!, await table.CountBackedUpAsync(db, versionId, token)));
        var conflicts = await FindConflictsAsync(site, versionId, marker, token);
        return new(items.Where(x => x.Count > 0).ToList(), await CountRecycledFilesAsync(versionId, token),
            conflicts.Select(x => new SiteFullRestoreConflict(x.Id, x.Kind, x.Title, x.Reason)).ToList(),
            clear.CreationTime.AddDays(RetentionDays));
    }

    // 只把清除前的資料加回來，清除後新增的資料不動；同名衝突照使用者的勾選處理。中途失敗可以再執行一次。
    public async Task<SiteFullClearResult> RestoreAsync(long site, long versionId, IReadOnlySet<string> selected, long taskId,
        Func<int, string, Task> progress, CancellationToken token)
    {
        var clear = await LoadClearAsync(site, versionId, token);
        if (clear.Kind == SiteImportVersionKind.PartialClear) return await RestorePartialAsync(clear, selected, taskId, progress, token);
        var marker = new SiteDataMarker(clear.CreationTime, clear.CreatorUserId);
        var userId = await user.GetUserId();
        var orgName = await user.GetWebsiteOrgName(site);
        var stateBefore = await states.ReadTextAsync(orgName, token);

        await progress(5, "正在從資源回收桶拿回圖片與附件");
        var (filesRestored, filesMissing) = await RestoreFilesAsync(site, versionId, token);

        await progress(15, "正在處理同名資料");
        var conflicts = await FindConflictsAsync(site, versionId, marker, token);
        var skip = new Dictionary<Type, HashSet<long>>();
        var kept = 0;
        foreach (var conflict in conflicts.Where(x => x.Table != null))
        {
            if (selected.Contains(conflict.Id))
                await TableOf(conflict.Table!).DeleteIdsAsync(db, conflict.NewIds, userId, token);
            else
            {
                kept++;
                if (!skip.TryGetValue(conflict.Table!, out var ids)) skip.Add(conflict.Table!, ids = []);
                ids.UnionWith(conflict.OldIds);
            }
        }
        await ExpandMenuSkipAsync(site, marker, skip, token);
        var active = db.SiteOldUrls.Where(x => x.FK_WebsiteId == site && !x.IsDeleted);
        var skippedMenus = skip.GetValueOrDefault(typeof(M.WebMenu))?.ToArray() ?? [];
        skip[typeof(M.SiteOldUrl)] = (await TableOf<M.SiteOldUrl>().Marked(db, site, marker)
            .Where(x => active.Any(y => y.Hash == x.Hash)
                || x.Kind == M.OldUrlKind.File && !db.FileUploads.Any(f => f.FK_WebsiteId == site && !f.IsDeleted && f.Id == x.TargetId)
                || x.Kind == M.OldUrlKind.Menu && skippedMenus.Contains(x.TargetId)
                || x.ListMenuId.HasValue && skippedMenus.Contains(x.ListMenuId.Value))
            .Select(x => x.Id).ToListAsync(token)).ToHashSet();

        var steps = SiteDataScope.SoftTables.Count + SiteDataScope.BackupTables.Count;
        var step = 0;
        var rows = 0;
        foreach (var table in SiteDataScope.SoftTables)
        {
            await progress(Percent(++step, steps, 20, 70), "正在還原" + (table.Label ?? table.Group));
            var count = await table.RestoreAsync(db, site, marker, skip.GetValueOrDefault(table.EntityType) ?? [], userId, token);
            if (table.Label != null) rows += count;
        }
        foreach (var table in SiteDataScope.BackupTables)
        {
            await progress(Percent(++step, steps, 20, 70), "正在還原" + (table.Label ?? "分析統計"));
            var count = await table.RestoreAsync(db, site, versionId, token);
            if (table.Label != null) rows += count;
        }
        kept += await RestoreWebsiteFieldsAsync(site, versionId, conflicts, selected, userId, token);

        await progress(95, "正在更新網站設定");
        // 清除後又匯入過就保留新的對照；舊的匯入資料救回來後不會被「清除匯入資料」處理。
        if (clear.StateJson != null && stateBefore == null) await states.ReplaceAsync(orgName, clear.StateJson, false);
        await FinishRestoreAsync(clear, $"還原全站資料（{clear.CreationTime:yyyy/MM/dd HH:mm} 清除）", stateBefore, taskId, userId, token);
        return new(rows, filesRestored, 0, filesMissing, kept);
    }

    // 重建引用索引、讓快取失效，並記一筆還原版本（之後同一次清除就不能再還原）。
    private async Task FinishRestoreAsync(SiteImportVersion clear, string note, string? stateBefore, long taskId, long userId, CancellationToken token)
    {
        var site = clear.FK_WebsiteId;
        try
        {
            await references.RebuildWebsiteAsync(site, userId, token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbUpdateException)
        {
            logger.LogWarning(ex, "Could not rebuild file references after site data restore of site {WebsiteId}", site);
        }
        foreach (var key in WebsiteCacheKeys.FixedKeys) await cache.TouchByWebsiteIdAsync(site, key);

        db.ChangeTracker.Clear();
        db.SiteImportVersions.Add(new SiteImportVersion
        {
            FK_WebsiteId = site,
            FK_BackgroundTaskId = taskId,
            FK_SourceVersionId = clear.Id,
            Kind = SiteImportVersionKind.FullRestore,
            Note = note,
            StateJson = stateBefore,
            CreationTime = DateTime.Now,
            CreatorUserId = userId
        });
        await db.SaveChangesAsync(token);
    }

    private async Task<SiteImportVersion> LoadClearAsync(long site, long versionId, CancellationToken token)
    {
        var clear = await db.SiteImportVersions.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == versionId && x.FK_WebsiteId == site && SiteImportHistory.ClearKinds.Contains(x.Kind), token)
            ?? throw new BackgroundTaskConflictException("找不到這次清除，請重新載入匯入紀錄。");
        if (await db.SiteImportVersions.AnyAsync(x => x.FK_WebsiteId == site && x.Kind == SiteImportVersionKind.FullRestore
                && x.FK_SourceVersionId == versionId, token))
            throw new BackgroundTaskConflictException("這次清除已經還原過了。");
        if (clear.CreationTime.AddDays(RetentionDays) < DateTime.Now)
            throw new BackgroundTaskConflictException($"這次清除已超過 {RetentionDays} 天，圖片與附件已從資源回收桶永久刪除，不能再還原。");
        // 之後又清除全站的要先還原那一次，否則標籤等上層資料不在，只救得回一部分。
        if (clear.Kind == SiteImportVersionKind.PartialClear && await db.SiteImportVersions.AnyAsync(x => x.FK_WebsiteId == site
                && x.Id > versionId && x.Kind == SiteImportVersionKind.FullClear
                && !db.SiteImportVersions.Any(y => y.Kind == SiteImportVersionKind.FullRestore && y.FK_SourceVersionId == x.Id), token))
            throw new BackgroundTaskConflictException("這次清除之後又清除過全站資料，請先還原全站清除。");
        return clear;
    }

    private const int PurgeBatch = 5000;

    // 超過還原期限的全站清除，備份就用不到了：刪掉異動帳裡的整筆備份（瀏覽紀錄可能上百萬筆），版本紀錄保留。每天由排程執行。
    public async Task<int> PurgeExpiredBackupsAsync(CancellationToken token)
    {
        var cutoff = DateTime.Now.AddDays(-RetentionDays);
        var names = SiteDataScope.BackupTables.Select(x => x.Name).ToList();
        var versions = await db.SiteImportVersions.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.Kind == SiteImportVersionKind.FullClear && x.CreationTime < cutoff).Select(x => x.Id).ToListAsync(token);
        var total = 0;
        foreach (var versionId in versions)
            while (true)
            {
                var ids = await db.SiteImportChanges.Where(x => x.FK_VersionId == versionId && names.Contains(x.EntityName))
                    .OrderBy(x => x.Id).Select(x => x.Id).Take(PurgeBatch).ToListAsync(token);
                if (ids.Count == 0) break;
                total += await db.SiteImportChanges.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync(token);
            }
        if (total > 0) logger.LogInformation("Purged {Rows} expired full site clear backup rows", total);
        return total;
    }

    private Task<int> CountRecycledFilesAsync(long versionId, CancellationToken token) =>
        db.FileUploads.IgnoreQueryFilters().CountAsync(file => file.IsDeleted && db.SiteImportChanges.Any(x =>
            x.FK_VersionId == versionId && x.EntityName == nameof(M.FileUpload) && x.EntityId == file.Id), token);

    // 同一組（原圖與縮圖）會一起拿回，已經拿回的跳過；原路徑被新檔案佔走或已永久刪除的算拿不回來。
    private async Task<(int Restored, int Missing)> RestoreFilesAsync(long site, long versionId, CancellationToken token)
    {
        var ids = await db.SiteImportChanges.AsNoTracking()
            .Where(x => x.FK_VersionId == versionId && x.EntityName == nameof(M.FileUpload))
            .Select(x => x.EntityId).Distinct().OrderBy(x => x).ToListAsync(token);
        var restored = 0;
        var missing = 0;
        foreach (var id in ids)
        {
            if (!await db.FileUploads.IgnoreQueryFilters().AnyAsync(x => x.Id == id && x.IsDeleted, token)) continue;
            try
            {
                await fileManager.RestoreFromRecycleBinAsync(id);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or DbUpdateException)
            {
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "Could not restore file {FileId} for full site restore of site {WebsiteId}", id, site);
            }
        }
        db.ChangeTracker.Clear();
        foreach (var chunk in ids.Chunk(500))
        {
            var deleted = await db.FileUploads.IgnoreQueryFilters().CountAsync(x => chunk.Contains(x.Id) && x.IsDeleted, token);
            missing += deleted;
            restored += chunk.Length - deleted;
        }
        return (restored, missing);
    }

    private async Task<int> RestoreWebsiteFieldsAsync(long site, long versionId, IReadOnlyList<Conflict> conflicts,
        IReadOnlySet<string> selected, long userId, CancellationToken token)
    {
        var before = await ReadClearedWebsiteFieldsAsync(versionId, token);
        if (before.Count == 0) return 0;
        var current = await ReadWebsiteFieldsAsync(site, token);
        var website = await db.Websites.SingleAsync(x => x.Id == site, token);
        var entry = db.Entry(website);
        var kept = 0;
        foreach (var (field, value) in before)
        {
            if (current.TryGetValue(field, out var now) && now != value)
            {
                var id = conflicts.FirstOrDefault(x => x.Field == field)?.Id;
                if (id == null || !selected.Contains(id))
                {
                    kept++;
                    continue;
                }
            }
            entry.Property(field).CurrentValue = value;
        }
        if (entry.State == EntityState.Modified)
        {
            user.setOptionParameter(website, userId);
            await db.SaveChangesAsync(token);
        }
        db.ChangeTracker.Clear();
        return kept;
    }

    private async Task<Dictionary<string, string>> ReadClearedWebsiteFieldsAsync(long versionId, CancellationToken token)
    {
        var json = await db.SiteImportChanges.AsNoTracking()
            .Where(x => x.FK_VersionId == versionId && x.EntityName == nameof(M.Website))
            .Select(x => x.BeforeJson).FirstOrDefaultAsync(token);
        return json == null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
    }

    // Table：要處理的資料表；OldIds：清除前的資料；NewIds：現在佔著同一個名稱的資料（選擇救回舊的時刪除）。
    // Field 不為 null 的是網站 Logo、圖示、全站樣式。
    private sealed record Conflict(string Id, string Kind, string Title, string Reason, Type? Table,
        IReadOnlyList<long> OldIds, IReadOnlyList<long> NewIds, string? Field = null);

    private async Task<List<Conflict>> FindConflictsAsync(long site, long versionId, SiteDataMarker marker, CancellationToken token)
    {
        var list = new List<Conflict>();
        await AddMenuConflictsAsync(list, site, marker, token);
        await AddKeyConflictsAsync<M.Tag>(list, site, marker, x => x.Title, x => x.Title, "標籤", "現在已有同名的標籤", token);
        await AddKeyConflictsAsync<M.CustSearch>(list, site, marker, x => x.SystemTargetId?.ToString(),
            x => x.Title ?? "自訂搜尋", "自訂搜尋", "現在已有同一個系統目標的搜尋設定", token);
        await AddKeyConflictsAsync<M.CustSearch>(list, site, marker, x => x.IsDefault ? "default" : null,
            x => x.Title ?? "自訂搜尋", "自訂搜尋", "現在已有預設的搜尋設定", token);

        var setNames = await db.StoreSet.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.name, token);
        await AddKeyConflictsAsync<M.StoreSetDetail>(list, site, marker, x => x.FK_StoreSetId.ToString(),
            x => setNames.GetValueOrDefault(x.FK_StoreSetId) ?? "商店設定", "商店設定", "清除後已重新設定", token);
        var paymentNames = await db.PaymentTypes.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Title, token);
        await AddKeyConflictsAsync<M.PaymentTypesValue>(list, site, marker, x => x.FK_PaymentTypesId.ToString(),
            x => paymentNames.GetValueOrDefault(x.FK_PaymentTypesId) ?? "付款方式", "付款方式", "清除後已重新設定", token);
        var keyNames = await db.ThirdPartyKeypairs.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Title, token);
        await AddKeyConflictsAsync<M.ThirdPartyKeypairValue>(list, site, marker, x => x.FK_ThirdPartyKeypairId.ToString(),
            x => keyNames.GetValueOrDefault(x.FK_ThirdPartyKeypairId) ?? "第三方金鑰", "第三方金鑰", "清除後已重新設定", token);
        await AddMemberConflictsAsync(list, site, marker, token);
        await AddTemplateConflictAsync(list, site, marker, token);

        var current = await ReadWebsiteFieldsAsync(site, token);
        foreach (var (field, value) in await ReadClearedWebsiteFieldsAsync(versionId, token))
            if (current.TryGetValue(field, out var now) && now != value)
                list.Add(new($"{nameof(M.Website)}-{field}", "網站設定", FieldTitle(field), "清除後已重新設定", null, [], [], field));
        return list;
    }

    private async Task AddKeyConflictsAsync<T>(List<Conflict> list, long site, SiteDataMarker marker, Func<T, string?> key,
        Func<T, string> title, string kind, string reason, CancellationToken token) where T : FullAuditedEntity
    {
        var table = TableOf<T>();
        var old = await table.Marked(db, site, marker).AsNoTracking().ToListAsync(token);
        if (old.Count == 0) return;
        var live = (await table.Live(db, site).AsNoTracking().ToListAsync(token))
            .Where(x => key(x) != null).ToLookup(x => key(x)!, StringComparer.Ordinal);
        foreach (var row in old)
            if (key(row) is { } value && live.Contains(value)
                && list.All(x => x.Id != $"{typeof(T).Name}-{row.Id}"))
                list.Add(new($"{typeof(T).Name}-{row.Id}", kind, title(row), reason, typeof(T), [row.Id],
                    live[value].Select(x => x.Id).ToList()));
    }

    // 選單用完整路徑比對（上層路徑名稱／自己的路徑名稱），路徑一樣前台網址就會重複。
    private async Task AddMenuConflictsAsync(List<Conflict> list, long site, SiteDataMarker marker, CancellationToken token)
    {
        var table = TableOf<M.WebMenu>();
        var old = await table.Marked(db, site, marker).AsNoTracking()
            .Select(x => new MenuNode(x.Id, x.FK_TopNodeId, x.RouterName, x.Title)).ToListAsync(token);
        if (old.Count == 0) return;
        var live = await table.Live(db, site).AsNoTracking()
            .Select(x => new MenuNode(x.Id, x.FK_TopNodeId, x.RouterName, x.Title)).ToListAsync(token);
        var livePaths = Paths(live);
        var oldPaths = Paths(old).ToDictionary(x => x.Value, x => x.Key);
        var conflicted = old.Where(x => oldPaths.TryGetValue(x.Id, out var path) && livePaths.ContainsKey(path)).Select(x => x.Id).ToHashSet();
        // 最上層選單網址不同但名稱相同（清除後重新匯入時路徑名稱是 AI 另外取的），救回來主選單會出現兩個同名項目，一樣算衝突。
        var liveTops = live.Where(x => x.ParentId == null && !string.IsNullOrWhiteSpace(x.Title))
            .GroupBy(x => x.Title!.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First().Id, StringComparer.OrdinalIgnoreCase);
        var sameTitle = new Dictionary<long, long>();
        foreach (var menu in old.Where(x => x.ParentId == null && !conflicted.Contains(x.Id) && !string.IsNullOrWhiteSpace(x.Title)))
            if (liveTops.TryGetValue(menu.Title!.Trim(), out var liveId))
            {
                sameTitle[menu.Id] = liveId;
                conflicted.Add(menu.Id);
            }
        var byId = old.ToDictionary(x => x.Id);
        // 只問最上層的衝突：底下的頁面跟著上層走（救回舊的＝整棵換成舊的，保留現在的＝舊的整棵不救回），
        // 不然上下層選得不一樣，新舊兩邊的子頁面都會不見。
        bool UnderConflict(MenuNode menu)
        {
            var seen = new HashSet<long> { menu.Id };
            for (var node = menu.ParentId is { } id ? byId.GetValueOrDefault(id) : null; node != null && seen.Add(node.Id);
                 node = node.ParentId is { } next ? byId.GetValueOrDefault(next) : null)
                if (conflicted.Contains(node.Id)) return true;
            return false;
        }
        foreach (var menu in old)
        {
            if (!conflicted.Contains(menu.Id) || UnderConflict(menu)) continue;
            var path = oldPaths.GetValueOrDefault(menu.Id) ?? "";
            var byTitle = sameTitle.TryGetValue(menu.Id, out var titleMatch);
            var newIds = Descendants(live, byTitle ? titleMatch : livePaths[path]).ToList();
            list.Add(new($"{nameof(M.WebMenu)}-{menu.Id}", "選單與頁面", $"{menu.Title}（{path}）",
                byTitle ? "現在的主選單已有同名項目" : "現在已有同樣網址的頁面", typeof(M.WebMenu), [menu.Id], newIds));
        }
    }

    private sealed record MenuNode(long Id, long? ParentId, string? RouterName, string? Title);

    // 路徑 → 選單 Id；上層不在同一組資料裡的視為最上層。
    private static Dictionary<string, long> Paths(IReadOnlyList<MenuNode> menus)
    {
        var byId = menus.ToDictionary(x => x.Id);
        var paths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var menu in menus)
        {
            if (string.IsNullOrWhiteSpace(menu.RouterName)) continue;
            var parts = new List<string>();
            var seen = new HashSet<long>();
            for (MenuNode? node = menu; node != null && seen.Add(node.Id);
                 node = node.ParentId is { } parent ? byId.GetValueOrDefault(parent) : null)
                parts.Add(node.RouterName ?? "");
            parts.Reverse();
            paths.TryAdd("/" + string.Join("/", parts), menu.Id);
        }
        return paths;
    }

    private static IEnumerable<long> Descendants(IReadOnlyList<MenuNode> menus, long rootId)
    {
        var children = menus.Where(x => x.ParentId != null).ToLookup(x => x.ParentId!.Value);
        var queue = new Queue<long>([rootId]);
        var seen = new HashSet<long>();
        while (queue.TryDequeue(out var id))
        {
            if (!seen.Add(id)) continue;
            yield return id;
            foreach (var child in children[id]) queue.Enqueue(child.Id);
        }
    }

    // 保留現在的頁面時，舊頁面底下的子頁面與掛在這些頁面上的目錄也不救回，否則會掛在不存在的上層。
    private async Task ExpandMenuSkipAsync(long site, SiteDataMarker marker, Dictionary<Type, HashSet<long>> skip, CancellationToken token)
    {
        if (!skip.TryGetValue(typeof(M.WebMenu), out var menus) || menus.Count == 0) return;
        var old = await TableOf<M.WebMenu>().Marked(db, site, marker).AsNoTracking()
            .Select(x => new MenuNode(x.Id, x.FK_TopNodeId, x.RouterName, x.Title)).ToListAsync(token);
        foreach (var id in menus.ToList()) menus.UnionWith(Descendants(old, id));
        var directories = await TableOf<M.Directory>().Marked(db, site, marker).AsNoTracking()
            .Where(x => x.FK_Mid != null).Select(x => new { x.Id, MenuId = x.FK_Mid!.Value }).ToListAsync(token);
        var skipped = directories.Where(x => menus.Contains(x.MenuId)).Select(x => x.Id).ToList();
        if (skipped.Count == 0) return;
        if (!skip.TryGetValue(typeof(M.Directory), out var ids)) skip.Add(typeof(M.Directory), ids = []);
        ids.UnionWith(skipped);
    }

    private async Task AddMemberConflictsAsync(List<Conflict> list, long site, SiteDataMarker marker, CancellationToken token)
    {
        var table = TableOf<M.MappingFrontUserAndWebsite>();
        var old = await table.Marked(db, site, marker).AsNoTracking().Select(x => new { x.Id, x.FK_UserId }).ToListAsync(token);
        if (old.Count == 0) return;
        var live = (await table.Live(db, site).AsNoTracking().Select(x => new { x.Id, x.FK_UserId }).ToListAsync(token))
            .ToLookup(x => x.FK_UserId);
        var conflicted = old.Where(x => live.Contains(x.FK_UserId)).ToList();
        if (conflicted.Count == 0) return;
        var userIds = conflicted.Select(x => x.FK_UserId).Distinct().ToList();
        var names = await db.FrontUsers.IgnoreQueryFilters().AsNoTracking().Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => string.IsNullOrEmpty(x.Email) ? x.Name : $"{x.Name}（{x.Email}）", token);
        foreach (var row in conflicted)
            list.Add(new($"{nameof(M.MappingFrontUserAndWebsite)}-{row.Id}", "會員", names.GetValueOrDefault(row.FK_UserId) ?? $"會員 {row.FK_UserId}",
                "清除後又加入本站", typeof(M.MappingFrontUserAndWebsite), [row.Id], live[row.FK_UserId].Select(x => x.Id).ToList()));
    }

    // 版型一個站只會用一套，清除後已建立新版型時整套二選一。
    private async Task AddTemplateConflictAsync(List<Conflict> list, long site, SiteDataMarker marker, CancellationToken token)
    {
        var table = TableOf<M.Template>();
        var old = await table.Marked(db, site, marker).Select(x => x.Id).ToListAsync(token);
        if (old.Count == 0) return;
        var live = await table.Live(db, site).Select(x => x.Id).ToListAsync(token);
        if (live.Count > 0)
            list.Add(new($"{nameof(M.Template)}-all", "版型", "網站版型（版頭、頁尾、輪播）", "清除後已建立新的版型",
                typeof(M.Template), old, live));
    }

    private static SiteSoftTable<T> TableOf<T>() where T : FullAuditedEntity =>
        SiteDataScope.SoftTables.OfType<SiteSoftTable<T>>().Single();

    private static SiteSoftTable TableOf(Type type) => SiteDataScope.SoftTables.Single(x => x.EntityType == type);

    private static string FieldTitle(string field) => field switch
    {
        nameof(M.Website.Logo) => "網站 Logo",
        nameof(M.Website.Icon) => "網站圖示",
        _ => "全站樣式"
    };

    private static int Percent(int step, int steps, int from, int to) => from + (to - from) * step / Math.Max(1, steps);

    // 軟刪除用這個時間辨識是哪一次清除刪的；取到秒，不受資料庫時間欄位精度影響。
    private static DateTime TruncateToSecond(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, time.Kind);
}
