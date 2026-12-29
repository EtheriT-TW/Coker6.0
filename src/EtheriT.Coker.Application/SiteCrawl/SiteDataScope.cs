using System.Linq.Expressions;
using System.Text.Json;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

// 「清除全站資料」會動到的資料表。上層一定排在下層前面：清除從後往前刪，還原從前往後救回。
// 子表一律用「上層還在」判斷屬於哪個站，所以還原時上層沒救回（同名衝突選保留新的）的，底下的資料也不會救回。
// 不清：權限（Role、Permissions、MappingUserAndWebsite）、稽核與任務紀錄、Website 本身、子站、會員本體 FrontUser、
// 快取與系統狀態（JsonObject、WebsiteCacheState、PageTextBackfillState、HtmlSanitizeState）、
// 紅利（Bonus 系列以會員 UUID 記帳、沒有站台欄位，同一個會員在別站的紅利會一起不見）、AI 用量紀錄。
internal static class SiteDataScope
{
    public const string Content = "網站內容";
    public const string Product = "商品";
    public const string Order = "訂單與交易";
    public const string Member = "會員";
    public const string Setting = "商店設定";
    public const string Analytics = "分析統計";
    public const string File = "圖片與附件";

    public static readonly IReadOnlyList<SiteSoftTable> SoftTables =
    [
        Soft<M.SiteOldUrl>(Content, null, (db, s) => x => x.FK_WebsiteId == s &&
            (x.Kind != M.OldUrlKind.File || x.IsDeleted || !db.FileUploads.Any(f => f.FK_WebsiteId == s && f.Id == x.TargetId && !f.IsDeleted))),
        Soft<M.WebMenu>(Content, "選單與頁面", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Contact>(Content, "表單留言", (db, s) => x => db.WebMenus.Any(m => m.Id == x.FK_WebMenuId && !m.IsDeleted && m.FK_WebsiteId == s)),
        Soft<M.Article>(Content, "文章", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Html_Content>(Content, "內容區塊", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.HtmlContentPurpose>(Content, null, (db, s) => x =>
            db.Html_Contents.Any(h => h.Id == x.FK_HtmlContentId && !h.IsDeleted && h.FK_WebsiteId == s)),
        Soft<M.Marquee>(Content, "跑馬燈", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Advertise>(Content, "廣告", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Advertise_Log>(Content, null, (db, s) => x => db.Advertise.Any(a => a.Id == x.FK_Adid && !a.IsDeleted && a.FK_WebsiteId == s)),
        Soft<M.Directory>(Content, "目錄", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.DirectoryFacetRange>(Content, null, (db, s) => x =>
            db.Directory.Any(d => d.Id == x.FK_DirectoryId && !d.IsDeleted && d.FK_WebsiteId == s)),
        Soft<M.Tag>(Content, "標籤", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Tag_Group>(Content, "標籤群組", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Tag_Associate>(Content, null, (db, s) => x => db.Tags.IgnoreQueryFilters().Any(t => t.Id == x.FK_TId && !t.IsDeleted && t.FK_WebsiteId == s)),
        Soft<M.Tag_TagGroup>(Content, null, (db, s) => x => db.Tags.IgnoreQueryFilters().Any(t => t.Id == x.FK_TId && !t.IsDeleted && t.FK_WebsiteId == s)),
        Soft<M.TechnicalCertificate>(Content, "證照", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.SharedTable>(Content, "我的表格", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Template>(Content, "版型", (db, s) => x => x.FK_WebsiteID == s),
        Soft<M.TemplateSections>(Content, null, (db, s) => x => db.Templates.Any(t => t.Id == x.FK_TemplateID && !t.IsDeleted && t.FK_WebsiteID == s)),
        Soft<M.FooterTemplate>(Content, null, (db, s) => x => db.TemplateSections.Any(section => section.Id == x.FK_TemplateSectionsId
            && !section.IsDeleted && db.Templates.Any(t => t.Id == section.FK_TemplateID && !t.IsDeleted && t.FK_WebsiteID == s))),
        Soft<M.CustSearch>(Content, "自訂搜尋", (db, s) => x => x.FK_WebsiteId == s),

        Soft<M.Prod>(Product, "商品", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Prod_Stock>(Product, null, (db, s) => x => db.Prods.Any(p => p.Id == x.FK_Pid && !p.IsDeleted && p.FK_WebsiteId == s)),
        Soft<M.Prod_Price>(Product, null, (db, s) => x => db.Prod_Stocks.Any(stock => stock.Id == x.FK_PSId && !stock.IsDeleted
            && db.Prods.Any(p => p.Id == stock.FK_Pid && !p.IsDeleted && p.FK_WebsiteId == s))),
        Soft<M.Prod_Spec_Type>(Product, "商品規格", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Prod_Spec>(Product, null, (db, s) => x => db.Prod_Spec_Types.Any(t => t.Id == x.FK_Tid && !t.IsDeleted && t.FK_WebsiteId == s)),
        Soft<M.Prod_TechCert>(Product, null, (db, s) => x => db.Prods.Any(p => p.Id == x.FK_PId && !p.IsDeleted && p.FK_WebsiteId == s)),

        Soft<M.Order_Header>(Order, "訂單", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Order_Details>(Order, null, (db, s) => x => db.Order_Headers.Any(o => o.Id == x.FK_OId && !o.IsDeleted && o.FK_WebsiteId == s)),
        Soft<M.Order_Logistics>(Order, null, (db, s) => x => db.Order_Headers.Any(o => o.Id == x.FK_OhId && !o.IsDeleted && o.FK_WebsiteId == s)),
        Soft<M.ShoppingCart>(Order, "購物車", (db, s) => x => db.Prod_Stocks.Any(stock => stock.Id == x.FK_PSid && !stock.IsDeleted
            && db.Prods.Any(p => p.Id == stock.FK_Pid && !p.IsDeleted && p.FK_WebsiteId == s))),
        Soft<M.Recipient>(Order, "收件人", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.MarketingCampaign>(Order, "行銷活動", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.MarketingRule>(Order, null, (db, s) => x =>
            db.MarketingCampaigns.Any(c => c.Id == x.FK_MarketingCampaignId && !c.IsDeleted && c.FK_WebsiteId == s)),
        Soft<M.MarketingCondition>(Order, null, (db, s) => x => db.MarketingRules.Any(r => r.Id == x.FK_MarketingRuleId && !r.IsDeleted
            && db.MarketingCampaigns.Any(c => c.Id == r.FK_MarketingCampaignId && !c.IsDeleted && c.FK_WebsiteId == s))),
        Soft<M.MarketingReward>(Order, null, (db, s) => x => db.MarketingRules.Any(r => r.Id == x.FK_MarketingRuleId && !r.IsDeleted
            && db.MarketingCampaigns.Any(c => c.Id == r.FK_MarketingCampaignId && !c.IsDeleted && c.FK_WebsiteId == s))),
        Soft<M.MarketingRewardItem>(Order, null, (db, s) => x => db.MarketingRewards.Any(w => w.Id == x.FK_MarketingRewardId && !w.IsDeleted
            && db.MarketingRules.Any(r => r.Id == w.FK_MarketingRuleId && !r.IsDeleted
                && db.MarketingCampaigns.Any(c => c.Id == r.FK_MarketingCampaignId && !c.IsDeleted && c.FK_WebsiteId == s)))),
        Soft<M.MarketingScopeItem>(Order, null, (db, s) => x => db.MarketingRules.Any(r => r.Id == x.FK_MarketingRuleId && !r.IsDeleted
            && db.MarketingCampaigns.Any(c => c.Id == r.FK_MarketingCampaignId && !c.IsDeleted && c.FK_WebsiteId == s))),

        Soft<M.MappingFrontUserAndWebsite>(Member, "會員", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.UserGrouping>(Member, "會員分群", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.Favorites>(Member, "會員收藏", (db, s) => x =>
            x.Type == (int)FavoritesTypeEnum.商品 && db.Prods.Any(p => p.Id == x.FK_AssocId && !p.IsDeleted && p.FK_WebsiteId == s)
            || x.Type == (int)FavoritesTypeEnum.文章 && db.Article.Any(a => a.Id == x.FK_AssocId && !a.IsDeleted && a.FK_WebsiteId == s)),

        Soft<M.StoreSetDetail>(Setting, "商店設定", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.PaymentTypesValue>(Setting, "付款方式", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.ThirdPartyKeypairValue>(Setting, "第三方金鑰", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.LogisticsSetting>(Setting, "物流設定", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.LogisticsBox>(Setting, "物流箱型", (db, s) => x => x.FK_WebsiteId == s),
        Soft<M.LogisticsBoxFee>(Setting, null, (db, s) => x =>
            db.LogisticsSettings.Any(l => l.Id == x.FK_LogisticsSettingId && !l.IsDeleted && l.FK_WebsiteId == s)),
        Soft<M.LogisticsPaymentRestriction>(Setting, null, (db, s) => x =>
            db.LogisticsSettings.Any(l => l.Id == x.FK_LogisticsSettingId && !l.IsDeleted && l.FK_WebsiteId == s)),

        // 檔案本身由資源回收桶處理（清除時最後移入、還原時最先拿回），這裡只處理綁定。
        Soft<M.FileBind>(File, null, (db, s) => x => db.FileUploads.Any(f => f.Id == x.FK_FileUploadId && !f.IsDeleted && f.FK_WebsiteId == s)),
        Soft<M.FileBindMore>(File, null, (db, s) => x => db.FileUploads.Any(f => f.Id == x.FK_FileUploadId && !f.IsDeleted && f.FK_WebsiteId == s)),
    ];

    // 沒有 IsDeleted 的資料表：整筆存進異動帳再真的刪掉。清除時在軟刪除之前處理（上層都還在），還原時在軟刪除救回之後處理。
    public static readonly IReadOnlyList<SiteBackupTable> BackupTables =
    [
        Backup<M.Remote>("瀏覽紀錄", (db, s) => db.Remotes.Where(x => x.FK_WebsiteId == s), x => x.Id, 1000),
        Backup<M.UserActivityTags>(null, (db, s) => db.UserActivityTags.Where(x => db.Remotes.Any(r => r.Id == x.FK_RemoteId && r.FK_WebsiteId == s)),
            x => x.FK_RemoteId, 500, parent: (db, ids) => db.Remotes.Where(r => ids.Contains(r.Id)).Select(r => r.Id)),
        Backup<M.RemoteDailyStatistic>("每日統計", (db, s) => db.RemoteDailyStatistics.Where(x => x.FK_WebsiteId == s), x => x.Id, 1000),
        Backup<M.RemoteHourlyStatistic>("每小時統計", (db, s) => db.RemoteHourlyStatistics.Where(x => x.FK_WebsiteId == s), x => x.Id, 1000,
            x => x.StatisticHour.ToString("O")),
        Backup<M.SearchLog>("搜尋紀錄", (db, s) => db.SearchLogs.Where(x => x.FK_WebsiteId == s), x => x.Id, 1000),
        Backup<M.FlowSize>("流量紀錄", (db, s) => db.FlowSizes.Where(x => x.FK_WebsiteId == s), x => x.Id, 1000),
        Backup<M.UserTagStatistic>("會員標籤統計", (db, s) => db.UserTagStatistics.Where(x =>
            db.Tags.IgnoreQueryFilters().Any(t => t.Id == x.FK_TagId && !t.IsDeleted && t.FK_WebsiteId == s)), x => x.Id, 1000,
            parentKey: x => x.FK_TagId,
            parent: (db, ids) => db.Tags.IgnoreQueryFilters().Where(t => ids.Contains(t.Id) && !t.IsDeleted).Select(t => t.Id)),
        Backup<M.UserGroupingDetail>(null, (db, s) => db.UserGroupingDetails.Where(x =>
            db.UserGroupings.Any(g => g.Id == x.FK_GropingId && !g.IsDeleted && g.FK_WebsiteId == s)), x => x.FK_GropingId, 20,
            parent: (db, ids) => db.UserGroupings.Where(g => ids.Contains(g.Id) && !g.IsDeleted).Select(g => g.Id)),
        Backup<M.NotFoundImage>("找不到的圖片紀錄", (db, s) => db.NotFoundImage.Where(x => x.FK_WebsiteId == s), x => x.Id, 1000, x => x.Url),
        Backup<M.Prod_Log>("商品異動紀錄", (db, s) => db.Prod_Logs.Where(x => db.Prods.Any(p => p.Id == x.FK_Pid && !p.IsDeleted && p.FK_WebsiteId == s)),
            x => x.Id, 1000, parentKey: x => x.FK_Pid,
            parent: (db, ids) => db.Prods.Where(p => ids.Contains(p.Id) && !p.IsDeleted).Select(p => p.Id)),
        Backup<M.MappingLogisticsSettingAndProd>(null, (db, s) => db.MappingLogisticsSettingAndProd.Where(x =>
            db.LogisticsSettings.Any(l => l.Id == x.FK_LogisticsSettingId && !l.IsDeleted && l.FK_WebsiteId == s)),
            x => x.FK_LogisticsSettingId, 50,
            parent: (db, ids) => db.LogisticsSettings.Where(l => ids.Contains(l.Id) && !l.IsDeleted).Select(l => l.Id)),
    ];

    // label 為 null＝附屬資料，數量併進同組，不單獨列出。
    private static SiteSoftTable<T> Soft<T>(string group, string? label,
        Func<CokerDbContext, long, Expression<Func<T, bool>>> inSite) where T : FullAuditedEntity
        => new(group, label, inSite);

    // parentKey／parent：還原時上層要還在（沒救回的上層，底下的備份不寫回）；parentKey 沒給＝用 chunkKey。
    private static SiteBackupTable<T> Backup<T>(string? label, Func<CokerDbContext, long, IQueryable<T>> scope,
        Expression<Func<T, long>> chunkKey, int chunkKeys, Func<T, string>? uniqueKey = null, Func<T, long>? parentKey = null,
        Func<CokerDbContext, IReadOnlyCollection<long>, IQueryable<long>>? parent = null) where T : class
        => new(label, scope, chunkKey, chunkKeys, uniqueKey, parent == null ? null : (parentKey ?? chunkKey.Compile(), parent));
}

internal abstract class SiteSoftTable(string group, string? label)
{
    public string Group { get; } = group;
    public string? Label { get; } = label;
    public abstract Type EntityType { get; }

    public abstract Task<int> CountLiveAsync(CokerDbContext db, long site, CancellationToken token);
    public abstract Task<int> CountMarkedAsync(CokerDbContext db, long site, SiteDataMarker marker, CancellationToken token);
    public abstract Task<int> DeleteAsync(CokerDbContext db, long site, SiteDataMarker marker, CancellationToken token);
    public abstract Task<int> RestoreAsync(CokerDbContext db, long site, SiteDataMarker marker, IReadOnlyCollection<long> skip,
        long userId, CancellationToken token);
    // 還原時選擇「救回舊的」，把現在佔著同一個名稱的資料刪掉（一般刪除，不算進這次清除）。
    public abstract Task<int> DeleteIdsAsync(CokerDbContext db, IReadOnlyCollection<long> ids, long userId, CancellationToken token);
}

// 清除時寫進 DeletionTime／DeleterUserId 的值，還原時用來找出這次清除刪掉的資料。
internal readonly record struct SiteDataMarker(DateTime Time, long UserId);

internal sealed class SiteSoftTable<T>(string group, string? label, Func<CokerDbContext, long, Expression<Func<T, bool>>> inSite)
    : SiteSoftTable(group, label) where T : FullAuditedEntity
{
    public override Type EntityType => typeof(T);

    // 不靠全域篩選：IgnoreQueryFilters 會連子查詢的篩選一起關掉，所以範圍條件都自己寫 !IsDeleted。
    public IQueryable<T> Scope(CokerDbContext db, long site) => db.Set<T>().IgnoreQueryFilters().Where(inSite(db, site));

    public IQueryable<T> Live(CokerDbContext db, long site) => Scope(db, site).Where(x => !x.IsDeleted);

    public IQueryable<T> Marked(CokerDbContext db, long site, SiteDataMarker marker) => Scope(db, site)
        .Where(x => x.IsDeleted && x.DeletionTime == marker.Time && x.DeleterUserId == marker.UserId);

    public override Task<int> CountLiveAsync(CokerDbContext db, long site, CancellationToken token) =>
        Live(db, site).CountAsync(token);

    public override Task<int> CountMarkedAsync(CokerDbContext db, long site, SiteDataMarker marker, CancellationToken token) =>
        Marked(db, site, marker).CountAsync(token);

    // 直接下 UPDATE，不經過 LoginUserData.SaveChanges，稽核欄位自己填。
    public override Task<int> DeleteAsync(CokerDbContext db, long site, SiteDataMarker marker, CancellationToken token) =>
        Live(db, site).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.IsDeleted, true)
            .SetProperty(x => x.DeletionTime, (DateTime?)marker.Time)
            .SetProperty(x => x.DeleterUserId, (long?)marker.UserId), token);

    public override Task<int> DeleteIdsAsync(CokerDbContext db, IReadOnlyCollection<long> ids, long userId, CancellationToken token)
    {
        var now = DateTime.Now;
        return db.Set<T>().Where(x => ids.Contains(x.Id) && !x.IsDeleted).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.IsDeleted, true)
            .SetProperty(x => x.DeletionTime, (DateTime?)now)
            .SetProperty(x => x.DeleterUserId, (long?)userId), token);
    }

    public override Task<int> RestoreAsync(CokerDbContext db, long site, SiteDataMarker marker, IReadOnlyCollection<long> skip,
        long userId, CancellationToken token)
    {
        var now = DateTime.Now;
        var query = Marked(db, site, marker);
        if (skip.Count > 0) query = query.Where(x => !skip.Contains(x.Id));
        return query.ExecuteUpdateAsync(set => set
            .SetProperty(x => x.IsDeleted, false)
            .SetProperty(x => x.DeletionTime, (DateTime?)null)
            .SetProperty(x => x.DeleterUserId, (long?)null)
            .SetProperty(x => x.LastModificationTime, (DateTime?)now)
            .SetProperty(x => x.LastModifierUserId, (long?)userId), token);
    }
}

internal abstract class SiteBackupTable(string? label)
{
    public string Group => SiteDataScope.Analytics;
    public string? Label { get; } = label;
    public abstract string Name { get; }

    public abstract Task<int> CountAsync(CokerDbContext db, long site, CancellationToken token);
    public abstract Task<int> BackupAndDeleteAsync(CokerDbContext db, long site, long versionId, CancellationToken token);
    public abstract Task<int> RestoreAsync(CokerDbContext db, long site, long versionId, CancellationToken token);

    public Task<int> CountBackedUpAsync(CokerDbContext db, long versionId, CancellationToken token) =>
        db.SiteImportChanges.CountAsync(x => x.FK_VersionId == versionId && x.EntityName == Name, token);
}

internal sealed class SiteBackupTable<T>(string? label, Func<CokerDbContext, long, IQueryable<T>> scope,
    Expression<Func<T, long>> chunkKey, int chunkKeys, Func<T, string>? uniqueKey,
    (Func<T, long> Key, Func<CokerDbContext, IReadOnlyCollection<long>, IQueryable<long>> Live)? parent)
    : SiteBackupTable(label) where T : class
{
    private const int RestoreBatch = 1000;
    private readonly Func<T, long> keyOf = chunkKey.Compile();

    public override string Name => typeof(T).Name;

    public override Task<int> CountAsync(CokerDbContext db, long site, CancellationToken token) => scope(db, site).CountAsync(token);

    // 依 chunkKey 分批：同一批的備份與刪除在同一個交易，刪掉的每一筆都一定有備份。
    // 只處理開始時已經存在的範圍，清除期間前台新寫入的瀏覽紀錄不會被刪掉卻沒備份。
    public override async Task<int> BackupAndDeleteAsync(CokerDbContext db, long site, long versionId, CancellationToken token)
    {
        var max = await scope(db, site).Select(Nullable(chunkKey)).MaxAsync(token);
        if (max is not { } upper) return 0;
        var type = db.Model.FindEntityType(typeof(T))!;
        var last = long.MinValue;
        var total = 0;
        while (true)
        {
            var from = last;
            var keys = await scope(db, site).Select(chunkKey).Where(key => key > from && key <= upper)
                .Distinct().OrderBy(key => key).Take(chunkKeys).ToListAsync(token);
            if (keys.Count == 0) return total;
            var range = new KeyRange(keys[0], keys[^1]);
            total += await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, token);
                var rows = await scope(db, site).Where(Between(range)).AsNoTracking().ToListAsync(token);
                db.SiteImportChanges.AddRange(rows.Select(row => ToChange(type, row, versionId, site)));
                await db.SaveChangesAsync(token);
                await scope(db, site).Where(Between(range)).ExecuteDeleteAsync(token);
                await transaction.CommitAsync(token);
                db.ChangeTracker.Clear();
                return rows.Count;
            });
            last = range.To;
        }
    }

    // 照原本的主鍵寫回；已經存在的（還原到一半重跑）與撞到唯一欄位的（清除後又產生同一小時的統計等）略過、保留現有。
    // 上層沒救回（同名衝突選保留現在的）的也略過。存在與否直接查主鍵，不經過「上層還在」的範圍條件，重跑時才不會重複寫入。
    public override async Task<int> RestoreAsync(CokerDbContext db, long site, long versionId, CancellationToken token)
    {
        var type = db.Model.FindEntityType(typeof(T))!;
        var keyProperties = type.FindPrimaryKey()!.Properties;
        var identity = keyProperties is [{ ValueGenerated: ValueGenerated.OnAdd } single]
            && (single.ClrType == typeof(long) || single.ClrType == typeof(int));
        var taken = uniqueKey == null ? null
            : (await scope(db, site).AsNoTracking().ToListAsync(token)).Select(uniqueKey).ToHashSet(StringComparer.Ordinal);
        var lastId = 0L;
        var total = 0;
        while (true)
        {
            var from = lastId;
            var changes = await db.SiteImportChanges.AsNoTracking()
                .Where(x => x.FK_VersionId == versionId && x.EntityName == Name && x.Id > from)
                .OrderBy(x => x.Id).Take(RestoreBatch).Select(x => new { x.Id, x.BeforeJson }).ToListAsync(token);
            if (changes.Count == 0) return total;
            lastId = changes[^1].Id;
            var rows = changes.Where(x => x.BeforeJson != null).Select(x => FromJson(type, x.BeforeJson!)).ToList();
            if (rows.Count == 0) continue;
            var range = new KeyRange(rows.Min(keyOf), rows.Max(keyOf));
            var existing = (await db.Set<T>().Where(Between(range)).AsNoTracking().ToListAsync(token))
                .Select(row => KeyText(keyProperties, row)).ToHashSet(StringComparer.Ordinal);
            HashSet<long>? liveParents = null;
            if (parent is { } owner)
            {
                var parentIds = rows.Select(owner.Key).Distinct().ToList();
                liveParents = [];
                foreach (var ids in parentIds.Chunk(RestoreBatch))
                    liveParents.UnionWith(await owner.Live(db, ids).ToListAsync(token));
            }
            var inserts = rows.Where(row => (liveParents == null || liveParents.Contains(parent!.Value.Key(row)))
                && existing.Add(KeyText(keyProperties, row)) && (taken == null || taken.Add(uniqueKey!(row)))).ToList();
            if (inserts.Count == 0) continue;
            total += await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                var table = Quote(type);
#pragma warning disable EF1003 // 資料表名稱來自 EF 模型並已加上分隔符號，不是使用者輸入；IDENTITY_INSERT 不能用參數。
                if (identity) await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " ON", token);
                db.Set<T>().AddRange(inserts);
                await db.SaveChangesAsync(token);
                if (identity) await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " OFF", token);
#pragma warning restore EF1003
                await transaction.CommitAsync(token);
                db.ChangeTracker.Clear();
                return inserts.Count;
            });
        }
    }

    private static SiteImportChange ToChange(IEntityType type, T row, long versionId, long site)
    {
        var key = type.FindPrimaryKey()!.Properties;
        var id = key is [{ } single] ? single.PropertyInfo!.GetValue(row) : null;
        return new SiteImportChange
        {
            FK_VersionId = versionId,
            FK_WebsiteId = site,
            EntityName = typeof(T).Name,
            EntityId = id is long number ? number : 0,
            EntityGuid = id is Guid guid ? guid : null,
            IsCreated = false,
            BeforeJson = JsonSerializer.Serialize(type.GetProperties().Where(x => x.PropertyInfo != null)
                .ToDictionary(x => x.Name, x => x.PropertyInfo!.GetValue(row))),
            AfterJson = "{}"
        };
    }

    private static T FromJson(IEntityType type, string json)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [];
        var row = Activator.CreateInstance<T>();
        foreach (var property in type.GetProperties().Where(x => x.PropertyInfo != null))
            if (values.TryGetValue(property.Name, out var value))
                property.PropertyInfo!.SetValue(row, value.Deserialize(property.ClrType));
        return row;
    }

    private static string KeyText(IReadOnlyList<IProperty> key, T row) =>
        string.Join("|", key.Select(x => Convert.ToString(x.PropertyInfo!.GetValue(row), System.Globalization.CultureInfo.InvariantCulture)));

    // 資料表名稱來自 EF 的模型設定，不是使用者輸入。
    private static string Quote(IEntityType type)
    {
        var schema = type.GetSchema();
        var table = "[" + type.GetTableName()!.Replace("]", "]]") + "]";
        return schema == null ? table : "[" + schema.Replace("]", "]]") + "]." + table;
    }

    // 範圍用物件屬性帶進查詢，EF 會轉成參數。
    private sealed class KeyRange(long from, long to)
    {
        public long From { get; } = from;
        public long To { get; } = to;
    }

    private Expression<Func<T, bool>> Between(KeyRange range)
    {
        var holder = Expression.Constant(range);
        var body = Expression.AndAlso(
            Expression.GreaterThanOrEqual(chunkKey.Body, Expression.Property(holder, nameof(KeyRange.From))),
            Expression.LessThanOrEqual(chunkKey.Body, Expression.Property(holder, nameof(KeyRange.To))));
        return Expression.Lambda<Func<T, bool>>(body, chunkKey.Parameters);
    }

    private static Expression<Func<T, long?>> Nullable(Expression<Func<T, long>> key) =>
        Expression.Lambda<Func<T, long?>>(Expression.Convert(key.Body, typeof(long?)), key.Parameters);
}
