using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Marketing;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

// FileCount／InUseFileCount：有勾檔案才計算。OpenOrders／Campaigns：有勾商品才計算，只提醒不擋。
public sealed record SitePartialClearPreview(string SiteTitle, IReadOnlyList<SiteDataCount> Items, int FileCount, int InUseFileCount,
    int OpenOrders, int Campaigns, int RetentionDays);

// 只清除指定類別（文章、商品、檔案）與它的還原。版本、標記與檔案搬移和全站清除共用。
public sealed partial class SiteFullClearService
{
    private const int IdBatch = 500;
    private static readonly OrderStatusEnum[] ClosedOrderStates = [OrderStatusEnum.已取消, OrderStatusEnum.付款失敗, OrderStatusEnum.已完成];

    public Task<string> GetSiteTitleAsync(long site, CancellationToken token) =>
        db.Websites.AsNoTracking().Where(x => x.Id == site).Select(x => x.Title).SingleAsync(token);

    public async Task<SitePartialClearPreview> PreviewPartialClearAsync(long site, SiteClearTargets targets, CancellationToken token)
    {
        var items = new List<SiteDataCount>();
        foreach (var table in SitePartialClearScope.Tables(targets).Where(x => x.Label != null))
            items.Add(new(table.Group, table.Label!, await table.CountLiveAsync(db, site, token)));

        var (fileCount, inUse) = (0, 0);
        if (targets.HasFlag(SiteClearTargets.File))
        {
            var ids = await db.FileUploads.Where(x => x.FK_WebsiteId == site).Select(x => x.Id).ToListAsync(token);
            var referenced = await scanner.GetReferencedFileIdsAsync(site, token);
            (fileCount, inUse) = (ids.Count, ids.Count(referenced.Contains));
        }

        var (openOrders, campaigns) = (0, 0);
        if (targets.HasFlag(SiteClearTargets.Product))
        {
            var products = SitePartialClearScope.LiveProducts(db, site);
            var stocks = SitePartialClearScope.LiveStocks(db, site);
            openOrders = await db.Order_Headers.CountAsync(o => o.FK_WebsiteId == site && !o.IsTemp && !ClosedOrderStates.Contains(o.State)
                && db.Order_Details.Any(d => d.FK_OId == o.Id && db.ShoppingCarts.Any(c => c.Id == d.FK_SCId && stocks.Contains(c.FK_PSid))), token);
            campaigns = await db.MarketingCampaigns.CountAsync(c => c.FK_WebsiteId == site
                && db.MarketingRules.Any(r => r.FK_MarketingCampaignId == c.Id && db.MarketingScopeItems.Any(i => i.FK_MarketingRuleId == r.Id
                    && (i.TargetType == MarketingScopeTargetTypeEnum.Product && products.Contains(i.TargetId)
                        || i.TargetType == MarketingScopeTargetTypeEnum.ProductStock && stocks.Contains(i.TargetId)))), token);
        }
        return new(await GetSiteTitleAsync(site, token), items.Where(x => x.Count > 0).ToList(), fileCount, inUse, openOrders, campaigns, RetentionDays);
    }

    public async Task<SiteFullClearResult> ClearPartialAsync(long site, SiteClearTargets targets, long taskId,
        Func<int, string, Task> progress, CancellationToken token)
    {
        var userId = await user.GetUserId();
        var clearsFiles = targets.HasFlag(SiteClearTargets.File);
        await progress(2, "正在檢查圖片與附件的使用位置");
        // 還沒有動任何資料；這裡失敗（例如找不到 Upload 目錄）就整個不做。
        await references.RebuildWebsiteAsync(site, userId, token);
        db.ChangeTracker.Clear();
        // 只清文章或商品時，只處理它們用到的檔案；null＝全部檔案。
        var fileIds = clearsFiles ? null : await OwnedFileIdsAsync(site, targets, token);

        var version = await AddClearVersionAsync(site, taskId, SiteImportVersionKind.PartialClear, PartialNote(targets), userId, token);
        var marker = new SiteDataMarker(version.CreationTime, userId);
        var tables = SitePartialClearScope.Tables(targets);
        var step = 0;
        var rows = 0;
        foreach (var table in tables.Reverse())
        {
            await progress(Percent(++step, tables.Count, 10, 60), "正在清除" + (table.Label ?? table.Group));
            var count = await table.DeleteAsync(db, site, marker, token);
            if (table.Label != null) rows += count;
        }

        await progress(65, "正在把圖片與附件移到資源回收桶");
        var (moved, kept, failed) = await RecycleFilesAsync(site, version.Id, userId, fileIds,
            FileRecycleStorage.PartialClearReason, includeReferenced: clearsFiles, token);

        await progress(95, "正在更新網站設定");
        foreach (var key in WebsiteCacheKeys.FixedKeys) await cache.TouchByWebsiteIdAsync(site, key);
        return new(rows, moved, kept, 0, 0, failed);
    }

    private static string PartialNote(SiteClearTargets targets) => "清除" + string.Join("、", new[]
    {
        (SiteClearTargets.Article, "文章"), (SiteClearTargets.Product, "商品"), (SiteClearTargets.File, "檔案")
    }.Where(x => targets.HasFlag(x.Item1)).Select(x => x.Item2));

    // 要清除的文章、商品用到的檔案：內文裡的看引用索引（呼叫前剛重建），封面、相簿與附件看綁定。
    private async Task<HashSet<long>> OwnedFileIdsAsync(long site, SiteClearTargets targets, CancellationToken token)
    {
        var ids = new HashSet<long>();
        async Task AddAsync(string sourceType, SiteSoftTable<M.FileBind> binds)
        {
            ids.UnionWith(await db.FileReferences.Where(x => x.FK_WebsiteId == site && x.SourceType == sourceType && x.FK_FileUploadId != null)
                .Select(x => x.FK_FileUploadId!.Value).Distinct().ToListAsync(token));
            ids.UnionWith(await binds.Live(db, site).Select(x => x.FK_FileUploadId!.Value).Distinct().ToListAsync(token));
        }
        if (targets.HasFlag(SiteClearTargets.Article)) await AddAsync("Article", SitePartialClearScope.ArticleBinds());
        if (targets.HasFlag(SiteClearTargets.Product)) await AddAsync("Product", SitePartialClearScope.ProductBinds());
        return ids;
    }

    private async Task<SiteFullRestorePreview> PreviewPartialRestoreAsync(SiteImportVersion clear, CancellationToken token)
    {
        var site = clear.FK_WebsiteId;
        var marker = new SiteDataMarker(clear.CreationTime, clear.CreatorUserId);
        var items = new List<SiteDataCount>();
        foreach (var table in SitePartialClearScope.Tables(SiteClearTargets.All).Where(x => x.Label != null))
            items.Add(new(table.Group, table.Label!, await table.CountMarkedAsync(db, site, marker, token)));
        var conflicts = await FindTitleConflictsAsync(site, marker, token);
        return new(items.Where(x => x.Count > 0).ToList(), await CountRecycledFilesAsync(clear.Id, token),
            conflicts.Select(x => new SiteFullRestoreConflict(x.Id, x.Kind, x.Title, x.Reason)).ToList(),
            clear.CreationTime.AddDays(RetentionDays));
    }

    private async Task<SiteFullClearResult> RestorePartialAsync(SiteImportVersion clear, IReadOnlySet<string> selected, long taskId,
        Func<int, string, Task> progress, CancellationToken token)
    {
        var site = clear.FK_WebsiteId;
        var marker = new SiteDataMarker(clear.CreationTime, clear.CreatorUserId);
        var userId = await user.GetUserId();
        var stateBefore = await states.ReadTextAsync(await user.GetWebsiteOrgName(site), token);

        await progress(5, "正在從資源回收桶拿回圖片與附件");
        var (filesRestored, filesMissing) = await RestoreFilesAsync(site, clear.Id, token);

        await progress(40, "正在處理同名資料");
        var conflicts = await FindTitleConflictsAsync(site, marker, token);
        var (replaced, keptConflicts) = (conflicts.Where(x => selected.Contains(x.Id)).ToList(), conflicts.Where(x => !selected.Contains(x.Id)).ToList());
        await DeleteReplacedAsync(site, replaced, userId, token);
        var skip = keptConflicts.GroupBy(x => x.Table!).ToDictionary(x => x.Key, x => x.SelectMany(y => y.OldIds).ToHashSet());
        // 同一個舊網址清除後已經指到新的資料時保留新的。
        var activeUrls = db.SiteOldUrls.Where(x => x.FK_WebsiteId == site && !x.IsDeleted);
        skip[typeof(M.SiteOldUrl)] = (await db.SiteOldUrls.IgnoreQueryFilters()
            .Where(x => x.FK_WebsiteId == site && x.IsDeleted && x.DeletionTime == marker.Time && x.DeleterUserId == marker.UserId
                && activeUrls.Any(y => y.Hash == x.Hash))
            .Select(x => x.Id).ToListAsync(token)).ToHashSet();

        var tables = SitePartialClearScope.Tables(SiteClearTargets.All);
        var step = 0;
        var rows = 0;
        foreach (var table in tables)
        {
            await progress(Percent(++step, tables.Count, 45, 90), "正在還原" + (table.Label ?? table.Group));
            var count = await table.RestoreAsync(db, site, marker, skip.GetValueOrDefault(table.EntityType) ?? [], userId, token);
            if (table.Label != null) rows += count;
        }

        await progress(95, "正在更新網站設定");
        await FinishRestoreAsync(clear, "還原" + clear.Note, stateBefore, taskId, userId, token);
        return new(rows, filesRestored, 0, filesMissing, keptConflicts.Count);
    }

    // 選擇救回舊的：清除後新建的同名文章、商品連同附屬資料一起刪除（一般刪除，不算進這次清除）。
    private async Task DeleteReplacedAsync(long site, IReadOnlyList<Conflict> replaced, long userId, CancellationToken token)
    {
        var marker = new SiteDataMarker(DateTime.Now, userId);
        foreach (var group in replaced.GroupBy(x => x.Table!))
            foreach (var ids in group.SelectMany(x => x.NewIds).Distinct().Chunk(IdBatch))
            {
                var tables = group.Key == typeof(M.Article) ? SitePartialClearScope.ArticleTables(ids) : SitePartialClearScope.ProductTables(ids);
                foreach (var table in tables.Reverse()) await table.DeleteAsync(db, site, marker, token);
            }
    }

    private async Task<List<Conflict>> FindTitleConflictsAsync(long site, SiteDataMarker marker, CancellationToken token)
    {
        var list = new List<Conflict>();
        await AddTitleConflictsAsync(TableOf<M.Article>(), x => new TitleRow(x.Id, x.Title), "文章");
        await AddTitleConflictsAsync(TableOf<M.Prod>(), x => new TitleRow(x.Id, x.Title), "商品");
        return list;

        async Task AddTitleConflictsAsync<T>(SiteSoftTable<T> table, System.Linq.Expressions.Expression<Func<T, TitleRow>> select, string kind)
            where T : FullAuditedEntity
        {
            var old = await table.Marked(db, site, marker).Select(select).ToListAsync(token);
            if (old.Count == 0) return;
            var live = (await table.Live(db, site).Select(select).ToListAsync(token))
                .Where(x => !string.IsNullOrWhiteSpace(x.Title)).ToLookup(x => x.Title!.Trim(), x => x.Id, StringComparer.OrdinalIgnoreCase);
            // 清除前就有重複標題的合成一項，不然選得不一樣時，新的刪掉、舊的又沒全部救回。
            foreach (var group in old.Where(x => !string.IsNullOrWhiteSpace(x.Title)).GroupBy(x => x.Title!.Trim(), StringComparer.OrdinalIgnoreCase))
                if (live.Contains(group.Key))
                    list.Add(new($"{typeof(T).Name}-{group.Min(x => x.Id)}", kind, group.Key,
                        $"清除後已有同名的{kind}" + (group.Count() > 1 ? $"（清除前有 {group.Count()} 筆同名）" : ""), typeof(T),
                        group.Select(x => x.Id).ToList(), live[group.Key].ToList()));
        }
    }

    private sealed record TitleRow(long Id, string? Title);
}
