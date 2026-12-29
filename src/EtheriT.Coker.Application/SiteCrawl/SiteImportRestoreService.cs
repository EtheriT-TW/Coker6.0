using System.Globalization;
using System.Text.Json;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

public sealed record SiteImportAskItem(string Id, string Kind, string Title, string Action, string Reason);
public sealed record SiteImportKeepItem(string Kind, string Title, string Reason);
// FileRecycleCount：匯入的圖片與附件，沒在使用的會移入資源回收桶；FileRestoreCount：要從資源回收桶拿回的檔案。
public sealed record SiteImportPreview(int DeleteCount, int RestoreCount, int FileRecycleCount, int FileRestoreCount,
    IReadOnlyList<SiteImportAskItem> Ask, IReadOnlyList<SiteImportKeepItem> Kept);
// FilesMissing：已不在資源回收桶（超過保留天數或被永久刪除）而無法還原的檔案。
public sealed record SiteImportRestoreResult(int Deleted, int Restored, int Kept, int FilesRecycled, int FilesRestored,
    int FilesMissing);

// 清除所有匯入資料、還原到指定版本。fromVersionId 為 null＝清除；有值＝復原這個版本（含）之後的所有異動。
public sealed class SiteImportRestoreService(CokerDbContext db, LoginUserData user, BackgroundTaskService tasks,
    SiteCrawlStateStore states, SiteCrawlPendingStore pending, SiteImportHistory history, SiteImportRecorder recorder,
    SiteImportLegacyCleaner legacy, IWebsiteCacheStateAppService cache, IFileManagementAppService fileManager,
    FileReferenceIndexingService references, ILogger<SiteImportRestoreService> logger)
{
    private const int LoadSize = 500;
    private const string EditedReason = "匯入後有人修改過";
    private const string RecycleReason = "由網站匯入清除或還原移入";

    // 系統會自動更新、或只是調整順序的欄位，不算人工修改。
    private static readonly HashSet<string> NotManual = new(StringComparer.Ordinal)
        { "SerNO", "Ser_No", "ser_no", "SerNo", "PageText", "Status", "oStatus", "Stock" };

    public async Task<SiteImportPreview> PreviewAsync(long websiteId, long? fromVersionId, CancellationToken token)
    {
        if (await tasks.HasActiveSiteCrawlAsync(websiteId, token))
            throw new BackgroundTaskConflictException("網站匯入任務處理中，請等任務完成後再試。");
        var orgName = await user.GetWebsiteOrgName(websiteId);
        var (plan, _, files) = await BuildAsync(websiteId, orgName, fromVersionId, token);
        await plan.ResolveAsync(db, websiteId, null, token);
        var shown = plan.Targets.Values.Where(x => x.Kind != null).ToList();
        var sure = shown.Where(x => x.AskReason == null && x.KeepReason == null).ToList();
        return new SiteImportPreview(
            sure.Count(x => x.Deleting), sure.Count(x => !x.Delete && x.Values.Count > 0), files.Recycle.Count, files.Restore.Count,
            shown.Where(x => x.AskReason != null && x.KeepReason == null)
                .Select(x => new SiteImportAskItem(x.Key, x.Kind!, x.Title, x.Delete ? "刪除" : "還原", x.AskReason!))
                .OrderBy(x => x.Kind).ThenBy(x => x.Title).ToList(),
            shown.Where(x => x.KeepReason != null).Select(x => new SiteImportKeepItem(x.Kind!, x.Title, x.KeepReason!))
                .OrderBy(x => x.Kind).ThenBy(x => x.Title).ToList());
    }

    // 沒勾選的都保留，所以預覽後才被改過的項目也不會被誤刪。
    public async Task<SiteImportRestoreResult> ApplyAsync(long websiteId, long? fromVersionId, IReadOnlySet<string> selected,
        CancellationToken token)
    {
        var orgName = await user.GetWebsiteOrgName(websiteId);
        var userId = await user.GetUserId();
        using var connection = JobStorage.Current.GetConnection();
        using var operationLock = SiteCrawlConflictService.AcquireLock(connection, websiteId);
        if (await tasks.HasActiveSiteCrawlAsync(websiteId, token))
            throw new BackgroundTaskConflictException("網站匯入任務處理中，請等任務完成後再試。");
        var note = fromVersionId is { } id ? await DescribeAsync(websiteId, id, token) : "清除所有匯入資料";

        // 開始寫入後不因使用者關閉畫面而中斷；整批在同一個交易，失敗就全部不變。
        SiteImportPlan? applied = null;
        FileTargets? appliedFiles = null;
        string? stateJson = null;
        long versionId = 0;
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var (plan, targetState, files) = await BuildAsync(websiteId, orgName, fromVersionId, CancellationToken.None);
            await plan.ResolveAsync(db, websiteId, selected, CancellationToken.None);
            try
            {
                versionId = (await history.BeginAsync(fromVersionId == null ? SiteImportVersionKind.Clear : SiteImportVersionKind.Restore,
                    websiteId, orgName, null, null, note)).Id;
                await ResolveOldUrlsAsync(plan, websiteId);
                plan.ApplyDeletes(db, user, userId);
                await db.SaveChangesAsync();
                plan.ApplyValues(db, user, userId);
                await db.SaveChangesAsync();
            }
            finally
            {
                recorder.Stop();
            }
            await transaction.CommitAsync();
            applied = plan;
            appliedFiles = files;
            stateJson = targetState;
        });

        var shown = applied!.Targets.Values.Where(x => x.Kind != null).ToList();
        var kept = shown.Count(x => x.Skipped || x.KeepReason != null);
        pending.Clear(orgName);
        await states.ReplaceAsync(orgName, stateJson, kept > 0);
        foreach (var key in WebsiteCacheKeys.FixedKeys) await cache.TouchByWebsiteIdAsync(websiteId, key);
        var fileResult = await ApplyFilesAsync(websiteId, versionId, userId, appliedFiles!);
        return new(shown.Count(x => x.Deleting), shown.Count(x => !x.Skipped && !x.Delete && x.Values.Count > 0), kept,
            fileResult.Recycled, fileResult.Restored, fileResult.Missing);
    }

    private async Task ResolveOldUrlsAsync(SiteImportPlan plan, long site)
    {
        var active = db.SiteOldUrls.Where(x => x.FK_WebsiteId == site && !x.IsDeleted);
        var restoring = new HashSet<string>();
        foreach (var target in plan.Of<M.SiteOldUrl>())
        {
            var row = (M.SiteOldUrl)target.Entity;
            var owner = row.Kind switch
            {
                M.OldUrlKind.Menu => plan.Find<M.WebMenu>(row.TargetId),
                M.OldUrlKind.Article => plan.Find<M.Article>(row.TargetId),
                M.OldUrlKind.Product => plan.Find<M.Prod>(row.TargetId),
                _ => null
            };
            if (target.Delete)
                target.Skipped = owner?.Deleting != true;
            else if (owner?.Skipped == true || owner?.KeepReason != null)
                target.Skipped = true;
            if (target.Undeleting && !restoring.Add(row.Hash)) target.Skipped = true;
        }
        foreach (var hashes in restoring.Chunk(LoadSize))
        {
            var taken = (await active.Where(x => hashes.Contains(x.Hash)).Select(x => new { x.Id, x.Hash }).ToListAsync())
                .Where(x => plan.Find<M.SiteOldUrl>(x.Id)?.Deleting != true).Select(x => x.Hash).ToHashSet();
            foreach (var target in plan.Of<M.SiteOldUrl>().Where(x => x.Undeleting && taken.Contains(((M.SiteOldUrl)x.Entity).Hash)))
                target.Skipped = true;
        }
    }

    // 資料已經清除或還原完成後才處理檔案：這一步失敗只會留下多餘的檔案或少還原幾張圖，不會讓資料不一致。
    // 搬動記到這次的版本，之後退回時才知道要從資源回收桶拿回哪些檔案。
    private async Task<(int Recycled, int Restored, int Missing)> ApplyFilesAsync(long websiteId, long versionId, long userId,
        FileTargets files)
    {
        if (files.Recycle.Count == 0 && files.Restore.Count == 0) return default;
        db.ChangeTracker.Clear();
        recorder.Start(versionId, websiteId);
        try
        {
            foreach (var id in files.Restore.Order())
            {
                // 同一組（原圖與縮圖）會一起還原，已經還原的跳過。
                if (!await db.FileUploads.IgnoreQueryFilters().AnyAsync(x => x.Id == id && x.IsDeleted)) continue;
                try
                {
                    await fileManager.RestoreFromRecycleBinAsync(id);
                }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or DbUpdateException)
                {
                    db.ChangeTracker.Clear();
                    logger.LogWarning(ex, "Could not restore file {FileId} for site import restore of site {WebsiteId}", id, websiteId);
                }
            }
            if (files.Recycle.Count > 0)
            {
                // 引用檢查看的是引用索引，資料剛清除或還原過，要先重建。
                await references.RebuildWebsiteAsync(websiteId, userId);
                await fileManager.MoveFilesToRecycleBinAsync(files.Recycle, RecycleReason);
            }
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            logger.LogError(ex, "Site import restore could not move files for site {WebsiteId}", websiteId);
        }
        finally
        {
            try
            {
                // 被保留頁面引用的檔案不會移入回收桶，只移除實際回收的對照。
                db.ChangeTracker.Clear();
                foreach (var ids in files.Recycle.Chunk(LoadSize))
                {
                    var deleted = db.FileUploads.IgnoreQueryFilters().Where(x => x.FK_WebsiteId == websiteId && x.IsDeleted);
                    var rows = await db.SiteOldUrls.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
                        && x.Kind == M.OldUrlKind.File && ids.Contains(x.TargetId) && deleted.Any(f => f.Id == x.TargetId)).ToListAsync();
                    foreach (var row in rows)
                    {
                        row.IsDeleted = true;
                        // 跟著檔案回收，不是人工刪除；檔案還原後重新匯入要能再建立。
                        row.IsManual = false;
                        db.Entry(row).DetectChanges();
                        user.setOptionParameter(row, userId);
                    }
                    if (rows.Count > 0) await db.SaveChangesAsync();
                }
            }
            finally { recorder.Stop(); }
        }
        var restored = await CountAsync(files.Restore, deleted: false);
        return (await CountAsync(files.Recycle, deleted: true), restored, files.Restore.Count - restored);
    }

    private async Task<int> CountAsync(IEnumerable<long> ids, bool deleted)
    {
        var count = 0;
        foreach (var chunk in ids.Chunk(LoadSize))
            count += await db.FileUploads.IgnoreQueryFilters().CountAsync(x => chunk.Contains(x.Id) && x.IsDeleted == deleted);
        return count;
    }

    private async Task<string> DescribeAsync(long websiteId, long fromVersionId, CancellationToken token)
    {
        var id = fromVersionId.ToString(CultureInfo.InvariantCulture);
        var row = (await history.ListAsync(websiteId, token)).FirstOrDefault(x => x.RestoreId == id);
        return SiteImportHistory.RestoreNote(row?.Label ?? "先前版本");
    }

    private async Task<(SiteImportPlan Plan, string? StateJson, FileTargets Files)> BuildAsync(long websiteId, string orgName, long? fromVersionId,
        CancellationToken token)
    {
        var isClear = fromVersionId == null;
        string? stateJson = null;
        string? legacyState = null;
        var versions = db.SiteImportVersions.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId);
        if (isClear)
        {
            var current = await states.ReadTextAsync(orgName, token)
                ?? throw new BackgroundTaskConflictException("這個網站沒有匯入資料可以清除。");
            // 上次「從沒有匯入資料開始」的匯入就是起點；找不到表示功能更新前就匯入過，更早的部分用對照推測。
            fromVersionId = await versions.Where(x => x.Kind == SiteImportVersionKind.Import && x.StateJson == null)
                .OrderByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefaultAsync(token);
            if (fromVersionId == null)
            {
                var first = await versions.OrderBy(x => x.Id).Select(x => new { x.Id, x.StateJson }).FirstOrDefaultAsync(token);
                fromVersionId = first?.Id;
                legacyState = first == null ? current : first.StateJson;
            }
        }
        else
        {
            if (await versions.AnyAsync(x => SiteImportHistory.ClearKinds.Contains(x.Kind) && x.Id >= fromVersionId, token))
                throw new BackgroundTaskConflictException("清除站台資料之前的版本不能用匯入紀錄還原，請先還原那次清除。");
            var target = await versions.Where(x => x.Id == fromVersionId).Select(x => new { x.StateJson }).SingleOrDefaultAsync(token)
                ?? throw new BackgroundTaskConflictException("找不到要還原的版本，請重新載入匯入紀錄。");
            stateJson = target.StateJson;
        }

        var plan = new SiteImportPlan();
        var files = new FileTargets();
        if (fromVersionId is { } from) await AddChangesAsync(plan, files, websiteId, from, isClear, token);
        if (isClear)
        {
            if (legacyState != null) await legacy.AddAsync(plan, websiteId, legacyState, token);
            // 開始記錄檔案前匯入的圖片與附件沒有紀錄，清除時一律依匯入任務的時間與建立者推測（還在使用的不會移走）。
            files.Recycle.UnionWith(await legacy.ImportedFileIdsAsync(websiteId, token));
            await AddWebsiteImagesAsync(plan, websiteId, orgName, files.Recycle, token);
            await AddOrphanBindsAsync(plan, files.Recycle, token);
            await RemoveImportedCssAsync(plan, websiteId, token);
        }
        await AddOwnedBindsAsync(plan, token);
        return (plan, stateJson, files);
    }

    private sealed class FileTargets
    {
        public HashSet<long> Recycle { get; } = [];
        public HashSet<long> Restore { get; } = [];
    }

    private sealed class NetChange
    {
        public bool Created { get; init; }
        public Dictionary<string, JsonElement> Before { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, JsonElement> After { get; } = new(StringComparer.Ordinal);
    }

    // 多個版本合併成一次：最早的「改之前」是要還原的值，最後的「改之後」用來判斷之後有沒有人改過。
    private async Task AddChangesAsync(SiteImportPlan plan, FileTargets files, long websiteId, long from, bool isClear,
        CancellationToken token)
    {
        var changes = new Dictionary<(string Name, long Id, Guid? Guid), NetChange>();
        // 全站清除與還原的備份不是匯入的異動，由 SiteFullClearService 自己處理。
        var fullVersions = db.SiteImportVersions.Where(x => x.FK_WebsiteId == websiteId && SiteImportHistory.FullKinds.Contains(x.Kind))
            .Select(x => x.Id);
        await foreach (var row in db.SiteImportChanges.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && x.FK_VersionId >= from && !fullVersions.Contains(x.FK_VersionId))
            .OrderBy(x => x.Id).AsAsyncEnumerable().WithCancellation(token))
        {
            // 修正前的帳沒記圖片綁定的 Guid，分不出是哪一筆，略過（文章、商品的綁定改由 AddOwnedBindsAsync 處理）。
            if (row.EntityName == nameof(M.FileBind) && row.EntityGuid == null) continue;
            var key = (row.EntityName, row.EntityId, row.EntityGuid);
            if (!changes.TryGetValue(key, out var net))
                changes.Add(key, net = new NetChange { Created = row.IsCreated });
            foreach (var (name, value) in Read(row.BeforeJson)) net.Before.TryAdd(name, value);
            foreach (var (name, value) in Read(row.AfterJson)) net.After[name] = value;
        }

        foreach (var group in changes.GroupBy(x => x.Key.Name))
        {
            if (group.Key == nameof(M.SiteOldUrl))
            {
                foreach (var ids in group.Select(x => x.Key.Id).Chunk(LoadSize))
                    foreach (var row in await db.SiteOldUrls.IgnoreQueryFilters()
                        .Where(x => x.FK_WebsiteId == websiteId && ids.Contains(x.Id)).ToListAsync(token))
                        AddChange(plan, row, changes[(group.Key, row.Id, null)], isClear);
                continue;
            }
            if (group.Key == nameof(M.FileUpload))
            {
                await AddFilesAsync(files, websiteId, group.ToDictionary(x => x.Key.Id, x => x.Value), token);
                continue;
            }
            if (group.Key == nameof(M.FileBind))
            {
                foreach (var bind in await LoadBindsAsync(group.Select(x => x.Key.Guid!.Value), token))
                    AddChange(plan, bind, changes[(group.Key, bind.Id, bind.Guid)], isClear);
                continue;
            }
            if (SiteImportRecorder.Recorded.FirstOrDefault(x => x.Name == group.Key) is not { } type) continue;
            foreach (var entity in await LoadAsync(type, group.Select(x => x.Key.Id), token))
                AddChange(plan, entity, changes[(group.Key, entity.Id, null)], isClear);
        }
        // 價格、規格被改過，等於商品被改過。
        foreach (var stock in plan.Of<M.Prod_Stock>().Where(x => x.AskReason != null))
            if (plan.Find<M.Prod>(((M.Prod_Stock)stock.Entity).FK_Pid) is { } product) product.AskReason ??= EditedReason;
        // 附屬資料不單獨詢問，跟著主資料走。
        foreach (var target in plan.Targets.Values.Where(x => x.Kind == null)) target.AskReason = null;
    }

    // 匯入新增的檔案要移走；清除或還原時移走的，退回時從資源回收桶拿回來。比對的是現在狀態和目標狀態。
    private async Task AddFilesAsync(FileTargets files, long websiteId, Dictionary<long, NetChange> changes, CancellationToken token)
    {
        foreach (var chunk in changes.Keys.Chunk(LoadSize))
            foreach (var file in await db.FileUploads.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.FK_WebsiteId == websiteId && chunk.Contains(x.Id)).Select(x => new { x.Id, x.IsDeleted }).ToListAsync(token))
            {
                var change = changes[file.Id];
                bool? deleted = change.Created ? true
                    : change.Before.TryGetValue(nameof(FullAuditedEntity.IsDeleted), out var value)
                        && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
                if (deleted == true && !file.IsDeleted) files.Recycle.Add(file.Id);
                else if (deleted == false && file.IsDeleted) files.Restore.Add(file.Id);
            }
    }

    private void AddChange(SiteImportPlan plan, FullAuditedEntity entity, NetChange change, bool isClear)
    {
        var entry = db.Entry(entity);
        // 使用者自己刪掉的不再處理；還原「清除」時要救回來的，紀錄裡會有 IsDeleted。
        var restoresDeleted = change.Before.TryGetValue(nameof(FullAuditedEntity.IsDeleted), out var deleted)
            && deleted.ValueKind == JsonValueKind.False;
        if (entity.IsDeleted && (change.Created || !restoresDeleted)) return;

        // 清除時全站樣式改用標記移除，使用者自己加的樣式才不會被蓋掉。
        bool Skip(string name) => isClear && entity is M.Website && name == nameof(M.Website.Css);
        bool Differs(string name, JsonElement value, out Type type)
        {
            type = entry.Metadata.FindProperty(name)?.ClrType ?? typeof(object);
            return entry.Metadata.FindProperty(name) != null && !Skip(name)
                && SiteImportPlan.ToJson(entry.Property(name).CurrentValue, type) != value.GetRawText();
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (!change.Created)
        {
            foreach (var (name, value) in change.Before)
                if (Differs(name, value, out var type)) values[name] = value.Deserialize(type);
            if (values.Count == 0) return;
        }

        var target = plan.Add(entity);
        target.Delete = change.Created;
        foreach (var (name, value) in values) target.Values[name] = value;
        if (change.After.Any(x => !NotManual.Contains(x.Key) && Differs(x.Key, x.Value, out _))) target.AskReason = EditedReason;
    }

    private async Task RemoveImportedCssAsync(SiteImportPlan plan, long websiteId, CancellationToken token)
    {
        var website = await db.Websites.SingleAsync(x => x.Id == websiteId, token);
        var css = SiteGlobalCssImporter.RemoveBlock(website.Css);
        if (css != website.Css) plan.Add(website).Values[nameof(M.Website.Css)] = css;
    }

    // 圖片綁定的主鍵是 Guid、Id 一律是 0，不能用 Id 載入（會載到所有網站的綁定）。
    private async Task<List<M.FileBind>> LoadBindsAsync(IEnumerable<Guid> guids, CancellationToken token)
    {
        var loaded = new List<M.FileBind>();
        foreach (var chunk in guids.Chunk(LoadSize))
            loaded.AddRange(await db.FileBinds.IgnoreQueryFilters().Where(x => chunk.Contains(x.Guid)).ToListAsync(token));
        return loaded;
    }

    // 要刪的文章、商品底下的圖片與附件綁定一起刪；保留的文章、商品由 SiteImportPlan 保留綁定。
    private async Task AddOwnedBindsAsync(SiteImportPlan plan, CancellationToken token)
    {
        var articleIds = plan.Of<M.Article>().Where(x => x.Delete).Select(x => x.Entity.Id).ToList();
        var productIds = plan.Of<M.Prod>().Where(x => x.Delete).Select(x => x.Entity.Id).ToList();
        foreach (var ids in articleIds.Chunk(LoadSize))
            foreach (var bind in await db.FileBinds
                .Where(x => ids.Contains(x.Sid) && SiteImportPlan.ArticleFiles.Contains(x.type)).ToListAsync(token))
                plan.Add(bind).Delete = true;
        foreach (var ids in productIds.Chunk(LoadSize))
            foreach (var bind in await db.FileBinds
                .Where(x => ids.Contains(x.Sid) && SiteImportPlan.ProductFiles.Contains(x.type)).ToListAsync(token))
                plan.Add(bind).Delete = true;
    }

    // 網站圖示、Logo、分享預設圖用的是匯入的檔案時，綁定與網站欄位一起清掉，檔案才會移到資源回收桶。
    // 異動帳已經要把 Logo 還原成匯入前的值時不蓋掉。
    private async Task AddWebsiteImagesAsync(SiteImportPlan plan, long websiteId, string orgName, IReadOnlySet<long> importedFiles,
        CancellationToken token)
    {
        if (importedFiles.Count == 0) return;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ids in importedFiles.Chunk(LoadSize))
            paths.UnionWith(await db.FileUploads.Where(x => ids.Contains(x.Id) && x.DownloadFileName != null)
                .Select(x => x.DownloadFileName!).ToListAsync(token));
        // 網站欄位可能存成後台網址（/upload/{orgName}/...），比對前換成 /upload/...
        var orgPath = $"/upload/{orgName}/";
        string? Normalize(string? path) => path != null && path.StartsWith(orgPath, StringComparison.OrdinalIgnoreCase)
            ? "/upload/" + path[orgPath.Length..] : path;
        var website = await db.Websites.SingleAsync(x => x.Id == websiteId, token);
        if (Normalize(website.Logo) is { } logo && paths.Contains(logo))
            plan.Add(website).Values.TryAdd(nameof(M.Website.Logo), null);
        if (Normalize(website.Icon) is { } icon && paths.Contains(icon))
            plan.Add(website).Values.TryAdd(nameof(M.Website.Icon), null);

        int[] types = [(int)FileBindTypeEnum.網站圖示, (int)FileBindTypeEnum.網站Logo, (int)FileBindTypeEnum.分享圖示];
        foreach (var bind in await db.FileBinds.Where(x => x.Sid == websiteId && types.Contains(x.type)).ToListAsync(token))
            if (bind.FK_FileUploadId is { } fileId && importedFiles.Contains(fileId))
                plan.Add(bind).Delete = true;
    }

    // 以前清除時文章、商品已經刪了，圖片綁定卻沒刪（修正前的問題），檔案會一直被當成還在使用。
    // 綁的是匯入的檔案、而且文章或商品已經刪除的綁定，清除時一起刪；這次會被救回來的文章、商品除外。
    private async Task AddOrphanBindsAsync(SiteImportPlan plan, IReadOnlySet<long> importedFiles, CancellationToken token)
    {
        foreach (var ids in importedFiles.Chunk(LoadSize))
        {
            var binds = await db.FileBinds
                .Where(x => x.FK_FileUploadId != null && ids.Contains(x.FK_FileUploadId.Value)).ToListAsync(token);
            var articleIds = binds.Where(x => SiteImportPlan.ArticleFiles.Contains(x.type)).Select(x => x.Sid).Distinct().ToList();
            var productIds = binds.Where(x => SiteImportPlan.ProductFiles.Contains(x.type)).Select(x => x.Sid).Distinct().ToList();
            var deletedArticles = (await db.Article.IgnoreQueryFilters()
                .Where(x => articleIds.Contains(x.Id) && x.IsDeleted).Select(x => x.Id).ToListAsync(token)).ToHashSet();
            var deletedProducts = (await db.Prods.IgnoreQueryFilters()
                .Where(x => productIds.Contains(x.Id) && x.IsDeleted).Select(x => x.Id).ToListAsync(token)).ToHashSet();
            foreach (var bind in binds)
            {
                var orphan = SiteImportPlan.ArticleFiles.Contains(bind.type)
                    ? deletedArticles.Contains(bind.Sid) && plan.Find<M.Article>(bind.Sid) is not { Undeleting: true }
                    : SiteImportPlan.ProductFiles.Contains(bind.type)
                        && deletedProducts.Contains(bind.Sid) && plan.Find<M.Prod>(bind.Sid) is not { Undeleting: true };
                if (orphan) plan.Add(bind).Delete = true;
            }
        }
    }

    private static Dictionary<string, JsonElement> Read(string? json) =>
        json == null ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [];

    private async Task<List<FullAuditedEntity>> LoadAsync(Type type, IEnumerable<long> ids, CancellationToken token)
    {
        var loaded = new List<FullAuditedEntity>();
        foreach (var chunk in ids.Chunk(LoadSize))
            loaded.AddRange(await (type.Name switch
            {
                nameof(M.WebMenu) => LoadAsync<M.WebMenu>(chunk, token),
                nameof(M.Article) => LoadAsync<M.Article>(chunk, token),
                nameof(M.Prod) => LoadAsync<M.Prod>(chunk, token),
                nameof(M.Prod_Stock) => LoadAsync<M.Prod_Stock>(chunk, token),
                nameof(M.Marquee) => LoadAsync<M.Marquee>(chunk, token),
                nameof(M.Tag) => LoadAsync<M.Tag>(chunk, token),
                nameof(M.Tag_Associate) => LoadAsync<M.Tag_Associate>(chunk, token),
                nameof(M.Directory) => LoadAsync<M.Directory>(chunk, token),
                nameof(M.Website) => LoadAsync<M.Website>(chunk, token),
                nameof(M.Template) => LoadAsync<M.Template>(chunk, token),
                nameof(M.TemplateSections) => LoadAsync<M.TemplateSections>(chunk, token),
                nameof(M.FooterTemplate) => LoadAsync<M.FooterTemplate>(chunk, token),
                nameof(M.Advertise) => LoadAsync<M.Advertise>(chunk, token),
                nameof(M.Html_Content) => LoadAsync<M.Html_Content>(chunk, token),
                nameof(M.TechnicalCertificate) => LoadAsync<M.TechnicalCertificate>(chunk, token),
                nameof(M.SharedTable) => LoadAsync<M.SharedTable>(chunk, token),
                nameof(M.StoreSetDetail) => LoadAsync<M.StoreSetDetail>(chunk, token),
                _ => throw new InvalidOperationException("不支援還原的資料類型：" + type.Name)
            }));
        return loaded;
    }

    // 全域篩選會濾掉已刪除的資料，還原「清除」時要拿得到。
    private async Task<List<FullAuditedEntity>> LoadAsync<T>(long[] ids, CancellationToken token) where T : FullAuditedEntity =>
        (await db.Set<T>().IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync(token)).ToList<FullAuditedEntity>();
}
