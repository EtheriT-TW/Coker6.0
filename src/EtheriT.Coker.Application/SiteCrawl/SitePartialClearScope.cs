using System.Linq.Expressions;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

[Flags]
public enum SiteClearTargets { None = 0, Article = 1, Product = 2, File = 4, All = Article | Product | File }

// 「只清除指定類別」會動到的資料表，規則和 SiteDataScope 相同：上層排在前面，清除從後往前、還原從前往後。
// 和全站清除不同的是附屬資料一律用「文章／商品還在」判斷，網站其他資料（選單、目錄、標籤、規格庫、訂單、行銷活動）都保留。
// only 有值時只處理這些 Id（還原時換掉清除後新建的同名資料）。檔案不在這裡，由資源回收桶處理。
internal static class SitePartialClearScope
{
    private static readonly int[] ArticleBindTypes = [(int)FileBindTypeEnum.文章管理, (int)FileBindTypeEnum.文章檔案];
    private static readonly int[] ProductBindTypes = [(int)FileBindTypeEnum.產品, (int)FileBindTypeEnum.產品檔案];
    private const int StockBindType = (int)FileBindTypeEnum.產品規格圖;

    public static IReadOnlyList<SiteSoftTable> Tables(SiteClearTargets targets) =>
    [
        .. targets.HasFlag(SiteClearTargets.Article) ? ArticleTables() : [],
        .. targets.HasFlag(SiteClearTargets.Product) ? ProductTables() : []
    ];

    public static IReadOnlyList<SiteSoftTable> ArticleTables(long[]? only = null)
    {
        IQueryable<long> Live(CokerDbContext db, long s) => Limit(db.Article.Where(a => !a.IsDeleted && a.FK_WebsiteId == s).Select(a => a.Id), only);
        return
        [
            Soft<M.Article>(SiteDataScope.Content, "文章", (db, s) => only == null
                ? x => x.FK_WebsiteId == s : x => x.FK_WebsiteId == s && only.Contains(x.Id)),
            Soft<M.SiteOldUrl>(SiteDataScope.Content, null, (db, s) => OldUrlsOf(s, M.OldUrlKind.Article, Live(db, s))),
            Soft<M.Tag_Associate>(SiteDataScope.Content, null, (db, s) => TagsOf(TagAssociateTypeEnum.文章, Live(db, s))),
            Soft<M.Favorites>(SiteDataScope.Member, "會員收藏的文章", (db, s) => FavoritesOf(FavoritesTypeEnum.文章, Live(db, s))),
            ArticleBinds(only)
        ];
    }

    public static IReadOnlyList<SiteSoftTable> ProductTables(long[]? only = null)
    {
        IQueryable<long> Live(CokerDbContext db, long s) => LiveProducts(db, s, only);
        IQueryable<long> Stocks(CokerDbContext db, long s) => LiveStocks(db, s, only);
        return
        [
            Soft<M.Prod>(SiteDataScope.Product, "商品", (db, s) => only == null
                ? x => x.FK_WebsiteId == s : x => x.FK_WebsiteId == s && only.Contains(x.Id)),
            Soft<M.SiteOldUrl>(SiteDataScope.Product, null, (db, s) => OldUrlsOf(s, M.OldUrlKind.Product, Live(db, s))),
            Soft<M.Tag_Associate>(SiteDataScope.Product, null, (db, s) => TagsOf(TagAssociateTypeEnum.商品, Live(db, s))),
            Soft<M.Favorites>(SiteDataScope.Member, "會員收藏的商品", (db, s) => FavoritesOf(FavoritesTypeEnum.商品, Live(db, s))),
            Soft<M.Prod_TechCert>(SiteDataScope.Product, null, (db, s) => { var live = Live(db, s); return x => live.Contains(x.FK_PId); }),
            Soft<M.Prod_Stock>(SiteDataScope.Product, "商品規格庫存", (db, s) => { var live = Live(db, s); return x => live.Contains(x.FK_Pid); }),
            Soft<M.Prod_Price>(SiteDataScope.Product, null, (db, s) => { var stocks = Stocks(db, s); return x => stocks.Contains(x.FK_PSId); }),
            // 訂單明細也存在購物車資料表：已成立訂單的、還被訂單引用的都不能清。
            Soft<M.ShoppingCart>(SiteDataScope.Order, "未結帳的購物車項目", (db, s) =>
            {
                var stocks = Stocks(db, s);
                return x => !x.IsOrder && stocks.Contains(x.FK_PSid) && !db.Order_Details.Any(o => o.FK_SCId == x.Id && !o.IsDeleted);
            }),
            ProductBinds(only)
        ];
    }

    public static SiteSoftTable<M.FileBind> ArticleBinds(long[]? only = null) => Soft<M.FileBind>(SiteDataScope.File, null, (db, s) =>
    {
        var live = Limit(db.Article.Where(a => !a.IsDeleted && a.FK_WebsiteId == s).Select(a => a.Id), only);
        var files = SiteFiles(db, s);
        return x => ArticleBindTypes.Contains(x.type) && live.Contains(x.Sid) && files.Contains(x.FK_FileUploadId);
    });

    public static SiteSoftTable<M.FileBind> ProductBinds(long[]? only = null) => Soft<M.FileBind>(SiteDataScope.File, null, (db, s) =>
    {
        var live = LiveProducts(db, s, only);
        var stocks = LiveStocks(db, s, only);
        var files = SiteFiles(db, s);
        return x => (ProductBindTypes.Contains(x.type) && live.Contains(x.Sid) || x.type == StockBindType && stocks.Contains(x.Sid))
            && files.Contains(x.FK_FileUploadId);
    });

    public static IQueryable<long> LiveProducts(CokerDbContext db, long site, long[]? only = null) =>
        Limit(db.Prods.Where(p => !p.IsDeleted && p.FK_WebsiteId == site).Select(p => p.Id), only);

    public static IQueryable<long> LiveStocks(CokerDbContext db, long site, long[]? only = null)
    {
        var products = LiveProducts(db, site, only);
        return db.Prod_Stocks.Where(x => !x.IsDeleted && products.Contains(x.FK_Pid)).Select(x => x.Id);
    }

    // 不管檔案是否在資源回收桶：檔案可能是另一次清除移走的，綁定先救回，等那次還原後圖片就會出現。
    private static IQueryable<long?> SiteFiles(CokerDbContext db, long site) =>
        db.FileUploads.Where(f => f.FK_WebsiteId == site).Select(f => (long?)f.Id);

    private static IQueryable<long> Limit(IQueryable<long> ids, long[]? only) => only == null ? ids : ids.Where(id => only.Contains(id));

    private static Expression<Func<M.SiteOldUrl, bool>> OldUrlsOf(long site, M.OldUrlKind kind, IQueryable<long> live) =>
        x => x.FK_WebsiteId == site && x.Kind == kind && live.Contains(x.TargetId);

    private static Expression<Func<M.Tag_Associate, bool>> TagsOf(TagAssociateTypeEnum type, IQueryable<long> live) =>
        x => x.Type == type && live.Contains(x.FK_AId);

    private static Expression<Func<M.Favorites, bool>> FavoritesOf(FavoritesTypeEnum type, IQueryable<long> live)
    {
        var value = (int)type;
        return x => x.Type == value && live.Contains(x.FK_AssocId);
    }

    private static SiteSoftTable<T> Soft<T>(string group, string? label,
        Func<CokerDbContext, long, Expression<Func<T, bool>>> inSite) where T : FullAuditedEntity => new(group, label, inSite);
}
