using System.Web;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Product;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using HtmlAgilityPack;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Application.SiteCrawl;

// 文章匯入流程（使用者指定）：建標籤 → 建目錄並綁標籤 → 建文章並綁標籤 → 列表頁改用內建目錄版面（SiteBuiltInTemplates）顯示該目錄。
// 確認畫面標成商品的列表走同一個流程（使用者 2026-11-17 指定），只是建在商品管理的商品列表、目錄類型是商品、
// 列表頁改用「商品匯入目錄」元件（商品專屬的部分在 SiteArticleImporter.Products.cs）。
public sealed partial class SiteArticleImporter(SiteCrawlHtml html, SiteLayoutScanner scanner, SiteGalleryBuilder gallery, IArticleAppService articles,
    IProductAppService products, IWebMenuApplication webMenu, IHtmlSanitizer sanitizer, IWebsiteCacheStateAppService cacheState,
    CokerDbContext db, LoginUserData user, SiteCrawlMenuContent menuContent, IOptions<SiteCrawlOptions> options,
    ILogger<SiteArticleImporter> logger)
{
    internal const string PurposeCode = "article-import-directory";
    private const string CatalogFrameMarker = "//*[contains(concat(' ',normalize-space(@class),' '),' catalog_frame ')]";
    private const string TitleMarker = "//*[@data-edit-key='pageTitle'] | //*[@data-import-role='page-title']";
    private const string MenuDirectoryMarker =
        "//*[@data-import-role='menu-directory' or contains(concat(' ',normalize-space(@class),' '),' menu_directory ')]";
    private const int MaxTagLength = 50;
    private const int MaxDirectoryTitleLength = 60;
    private const int MaxLinkUrlLength = 2048;
    // 舊站列表的順序接在後台預設排序值後面：前台依排序值由小到大，日後新增的文章（500）會排在最前面。
    private const int DefaultArticleSerNo = 500;
    private static readonly TimeSpan FetchDelay = TimeSpan.FromMilliseconds(300);

    // 文章與商品的差別：目錄類型、列表頁用的元件用途與目錄區塊標記。
    private sealed record ImportKind(string Name, DirectoryTypeEnum DirectoryType, string PurposeCode, string PurposeName,
        string DirectoryMarker, string FallbackMarker);

    private static readonly ImportKind ArticleKind = new("文章", DirectoryTypeEnum.文章, PurposeCode, "文章匯入目錄",
        "//*[@data-import-role='article-directory']", "//*[@data-import-role='product-directory'] | " + CatalogFrameMarker);

    private sealed record ListPage(SiteLayoutScanner.LayoutPage Page, ImportedSiteMenu? Menu, string TagName, bool IsProduct);
    internal sealed record Membership(HashSet<long> TagIds, DateTime? Date, string? ImageUrl, string? Description, Uri ListUrl,
        Uri ArticleUrl, string? Title = null, int Order = 0, HashSet<long>? MergedTagIds = null);

    // 回傳已改用目錄元件的選單，內容匯入就不再把這些列表頁存成快照。
    internal async Task<HashSet<long>> ImportAsync(SiteLayoutSelection layout, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        var handledMenus = new HashSet<long>();
        var menus = result.ImportedMenus.Where(SiteLayoutScanner.CanHoldContent)
            .GroupBy(menu => SiteLayoutScanner.PageKey(new Uri(menu.SourceUrl!)))
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var websiteId = await user.GetWebsiteId();
        // 分類頁（列的是子分類，子分類都建成選單）沒有文章或商品可放，改用選單目錄列出子分類。
        // 分類介紹裡可能連到文章／商品，所以等文章、商品都建好（記下新站網址）後才寫，見下方兩個出口。
        var articleKeys = layout.Pages
            .Where(page => page.Article != null && page.Content != null && !menus.ContainsKey(SiteLayoutScanner.PageKey(page.Url)))
            .Select(page => SiteLayoutScanner.PageKey(page.Url)).ToHashSet(StringComparer.Ordinal);
        var categoryPages = layout.Pages.Where(page => SiteCategoryLists.IsCategoryPage(page, articleKeys)).ToList();
        // 使用者取消勾選的頁面上的列表不匯入（同一列表的分頁用 ListKey 對回）。
        var lists = layout.Pages.Where(page => (page.List != null || IsEmptyList(page, menus, result))
                && !SiteCategoryLists.IsCategoryPage(page, articleKeys)
                && !ListsOnlyMenus(page, menus)
                && !result.ExcludedPageKeys.Contains(SiteListDetector.ListKey(page.Url)))
            .Select(page =>
            {
                var menu = menus.GetValueOrDefault(SiteLayoutScanner.PageKey(page.Url));
                return new ListPage(page, menu, Truncate(menu?.SourceTitle.Trim() ?? page.List!.Name, MaxTagLength),
                    IsProductList(page, result));
            }).ToList();
        lists = SeparateSameNames(lists, result);
        if (lists.Count == 0)
        {
            await BindCategoryPagesAsync(categoryPages, menus, websiteId, handledMenus, result, checkpoint, token);
            if (result.DirectoriesCreated > 0)
                await cacheState.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.DirectoryContent);
            return handledMenus;
        }
        var detailPages = layout.Pages
            .Where(page => page.Article != null && page.Content != null && !menus.ContainsKey(SiteLayoutScanner.PageKey(page.Url)))
            .GroupBy(page => page.Article!.Key)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var host = layout.Pages[0].Url.IdnHost;
        // 商品先匯入：商品列表裡的詳細頁不再當文章。
        // 先把商品、文章都建好（記下新站網址），再寫內文：商品內文連到文章、文章連到商品時才改寫得到。
        var productKeys = new HashSet<string>(StringComparer.Ordinal);
        var productLists = lists.Where(list => list.IsProduct).ToList();
        PreparedLists? products = null;
        Dictionary<string, SiteLayoutScanner.LayoutPage> productPages = [];
        Dictionary<string, DetailTarget> productIds = [];
        if (productLists.Count > 0)
        {
            products = await PrepareAsync(ProductKind, productLists, menus, [], websiteId, result, token);
            productKeys.UnionWith(products.Members.Keys);
            productPages = detailPages.Where(x => productKeys.Contains(x.Key))
                .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
            await FetchListedAsync(ProductKind, productPages, products.Members, host, result, checkpoint, token);
            productIds = await CreateProductsAsync(productPages, products.Members, websiteId, result, checkpoint, token);
        }
        var articleLists = lists.Where(list => !list.IsProduct).ToList();
        PreparedLists? articles = null;
        Dictionary<string, SiteLayoutScanner.LayoutPage> articlePages = [];
        Dictionary<string, DetailTarget> articleIds = [];
        if (articleLists.Count > 0)
        {
            articles = await PrepareAsync(ArticleKind, articleLists, menus, productKeys, websiteId, result, token);
            articlePages = detailPages.Where(x => !productKeys.Contains(x.Key))
                .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
            await FetchListedAsync(ArticleKind, articlePages, articles.Members, host, result, checkpoint, token);
            var groups = MergeDuplicates(articlePages, articles.Members);
            articleIds = await CreateArticlesAsync(articlePages, articles.Members, groups, websiteId, result, checkpoint, token);
        }
        if (products != null)
        {
            await FillProductsAsync(productPages, productIds, products.Members, websiteId, result, checkpoint, token);
            await BindListPagesAsync(ProductKind, productLists, products.Directories, websiteId, handledMenus, result, checkpoint, token);
            await HidePricesWhenUnpricedAsync(productLists.Select(list => list.Page.Content)
                .Concat(productPages.Values.Select(page => page.Content)), websiteId, result, token);
        }
        if (articles != null)
        {
            await FillArticlesAsync(articlePages, articleIds, articles.Members, result, websiteId, checkpoint, token);
            await BindListPagesAsync(ArticleKind, articleLists, articles.Directories, websiteId, handledMenus, result, checkpoint, token);
        }
        await BindCategoryPagesAsync(categoryPages, menus, websiteId, handledMenus, result, checkpoint, token);
        if (result.ArticlesCreated + result.ArticlesUpdated + result.ProductsCreated + result.ProductsUpdated
            + result.TagsCreated + result.DirectoriesCreated > 0 || result.DirectoryBindingsChanged)
            await cacheState.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.DirectoryContent);
        return handledMenus;
    }

    // 不同品牌底下的同名商品分類（例 妙管家、超能 都有「洗衣粉系列」）加上上層名稱，否則會共用標籤與目錄，商品混在一起。
    private static List<ListPage> SeparateSameNames(List<ListPage> lists, SiteLayoutResult result)
    {
        var names = lists.Where(list => list is { IsProduct: true, Menu: not null })
            .GroupBy(list => list.TagName, StringComparer.Ordinal)
            .Where(group => group.Select(list => list.Menu!.Id).Distinct().Count() > 1)
            .SelectMany(group => group)
            .Select(list => (Key: SiteListDetector.ListKey(list.Page.Url), list.TagName,
                Parent: result.ImportedMenus.FirstOrDefault(menu => menu.Id == list.Menu!.ParentId)?.Title))
            .Where(item => item.Parent != null)
            .DistinctBy(item => item.Key)
            .ToDictionary(item => item.Key, item => Truncate($"{item.Parent} {item.TagName}", MaxTagLength), StringComparer.Ordinal);
        // 用 ListKey 對回，同一個分類的其他分頁也跟著改名。
        return lists.Select(list => names.TryGetValue(SiteListDetector.ListKey(list.Page.Url), out var name)
            ? list with { TagName = name } : list).ToList();
    }

    // 舊站麵包屑的大類網址（例 index.asp?au_id=1）會列出該類所有頁面；這些頁面都已是選單，不必再建空目錄。
    private static bool ListsOnlyMenus(SiteLayoutScanner.LayoutPage page, Dictionary<string, ImportedSiteMenu> menus) =>
        page.List != null && !menus.ContainsKey(SiteLayoutScanner.PageKey(page.Url))
        && page.List.Items.All(item => SiteArticleDetector.IsSubPageKey(item.Key)
            && menus.ContainsKey(SiteLayoutScanner.PageKey(item.Url)));

    private static bool IsProductList(SiteLayoutScanner.LayoutPage page, SiteLayoutResult result) =>
        result.ProductListKeys.Contains(SiteListDetector.ListKey(page.Url));

    // 舊站空列表輸出的「目前無資料！」區塊。
    private const string EmptyListMarker = ".//*[contains(concat(' ',normalize-space(@class),' '),' nulldata ')]";

    internal static bool HasEmptyList(HtmlNode? content) => content?.SelectSingleNode(EmptyListMarker) != null;

    // 舊站當下一筆資料都沒有的列表（例 dingyu9989 嚴選養生產品顯示「目前無資料！」）：
    // 讀不到項目連結所以掃描時 List 是空的，原本會存成「目前無資料」的快照；改成照樣建目錄並套目錄版面，
    // 之後在新站上架、貼上這個標籤的商品或文章才會列出來。要有對應選單，標籤和目錄名稱用選單名稱。
    // 確認畫面勾成商品的直接算列表；文章沒有清單可查，用舊站的空列表區塊判斷。
    // 列在分類頁上的空列表（例 產品介紹 au_id=38 列出 sub_id=46），ResolveSubPages 會因為它不是列表而標成 sub: 文章，
    // 這種只因列在分類頁才有的標記不算單篇內容頁（2026-12-04 實測）；舊站真正的詳細頁是 menu_id 標記，不受影響。
    private static bool IsEmptyList(SiteLayoutScanner.LayoutPage page, Dictionary<string, ImportedSiteMenu> menus,
        SiteLayoutResult result) =>
        page.List == null
        && (page.Article == null || SiteArticleDetector.IsSubPageKey(page.Article.Key))
        && (IsProductList(page, result) || HasEmptyList(page.Content))
        && menus.ContainsKey(SiteLayoutScanner.PageKey(page.Url));

    private sealed record PreparedLists(Dictionary<string, Membership> Members,
        Dictionary<string, Core.Models.Directory> Directories);

    // 建標籤 → 建目錄並綁標籤，再整理每個項目屬於哪些列表（標籤）。excluded：已當成另一種類型匯入的項目。
    private async Task<PreparedLists> PrepareAsync(ImportKind kind, List<ListPage> lists,
        Dictionary<string, ImportedSiteMenu> menus, HashSet<string> excluded, long websiteId,
        SiteLayoutResult result, CancellationToken token)
    {
        var tags = await EnsureTagsAsync(lists.Select(list => list.TagName), websiteId, result, token);
        var directories = await EnsureDirectoriesAsync(kind, tags, websiteId, result, token);
        var membership = BuildMembership(lists, tags);
        // 只有 sub_id 的頁面已經是選單（主選單、左欄子選單）時保留選單，不再另建一篇。
        foreach (var key in membership.Where(x => excluded.Contains(x.Key) || SiteArticleDetector.IsSubPageKey(x.Key)
                     && menus.ContainsKey(SiteLayoutScanner.PageKey(x.Value.ArticleUrl))).Select(x => x.Key).ToList())
            membership.Remove(key);
        return new PreparedLists(membership, directories);
    }

    private async Task<Dictionary<string, Core.Models.Tag>> EnsureTagsAsync(IEnumerable<string> names, long websiteId,
        SiteLayoutResult result, CancellationToken token)
    {
        var wanted = names.Distinct(StringComparer.Ordinal).ToList();
        var tags = (await db.Tags.Where(tag => tag.FK_WebsiteId == websiteId && !tag.IsDeleted && wanted.Contains(tag.Title))
                .ToListAsync(token))
            .GroupBy(tag => tag.Title, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var name in wanted.Where(name => !tags.ContainsKey(name)))
        {
            var tag = new Core.Models.Tag { FK_WebsiteId = websiteId, Title = name };
            db.Tags.Add(tag);
            await user.SaveChanges(tag);
            tags[name] = tag;
            result.TagsCreated++;
        }
        return tags;
    }

    private async Task<Dictionary<string, Core.Models.Directory>> EnsureDirectoriesAsync(ImportKind kind,
        Dictionary<string, Core.Models.Tag> tags, long websiteId, SiteLayoutResult result, CancellationToken token)
    {
        var directories = new Dictionary<string, Core.Models.Directory>(StringComparer.Ordinal);
        foreach (var (name, tag) in tags)
        {
            var title = Truncate(name, MaxDirectoryTitleLength);
            var directory = await db.Directory.FirstOrDefaultAsync(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
                && x.Type == (int)kind.DirectoryType && x.Title == title, token);
            if (directory == null)
            {
                directory = new Core.Models.Directory
                {
                    FK_WebsiteId = websiteId,
                    Title = title,
                    Type = (int)kind.DirectoryType,
                    Visible = true
                };
                db.Directory.Add(directory);
                await user.SaveChanges(directory);
                result.DirectoriesCreated++;
            }
            if (!await db.Tag_Associates.AnyAsync(x => !x.IsDeleted && x.Type == TagAssociateTypeEnum.目錄
                    && x.FK_AId == directory.Id && x.FK_TId == tag.Id, token))
            {
                var binding = new Tag_Associate { FK_TId = tag.Id, FK_AId = directory.Id, Type = TagAssociateTypeEnum.目錄 };
                db.Tag_Associates.Add(binding);
                await user.SaveChanges(binding);
                result.DirectoryBindingsChanged = true;
            }
            directories[name] = directory;
        }
        return directories;
    }

    private static Dictionary<string, Membership> BuildMembership(IEnumerable<ListPage> lists, Dictionary<string, Core.Models.Tag> tags)
    {
        var membership = new Dictionary<string, Membership>(StringComparer.Ordinal);
        // 同一個列表的分頁共用標籤，順序接著往下編。
        var orders = new Dictionary<long, int>();
        foreach (var list in lists)
        {
            var tagId = tags[list.TagName].Id;
            foreach (var item in list.Page.List?.Items ?? [])
            {
                var current = membership.GetValueOrDefault(item.Key) ?? new Membership([], null, null, null, list.Page.Url, item.Url,
                    Order: orders.GetValueOrDefault(tagId));
                orders[tagId] = orders.GetValueOrDefault(tagId) + 1;
                current.TagIds.Add(tagId);
                membership[item.Key] = current with
                {
                    Date = current.Date ?? item.Date,
                    ImageUrl = current.ImageUrl ?? item.ImageUrl,
                    Description = current.Description ?? item.Description,
                    Title = current.Title ?? item.Title
                };
            }
        }
        return membership;
    }

    // 列表上有、但掃描時沒抓到詳細頁的項目（掃描刻意跳過，或碰到頁數上限），在這裡逐篇補抓，讓目錄內容和舊站列表一致。
    // 舊站型錄商品的詳細頁和文章詳細頁結構相同（#cont@menu_id＋#list_ctrl），同樣用文章詳細頁的判斷。
    private async Task FetchListedAsync(ImportKind kind, Dictionary<string, SiteLayoutScanner.LayoutPage> pages,
        Dictionary<string, Membership> membership, string host, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        // 文章、商品各自計數（pages 是單一種類的）；沒另設 MaxArticles 時沿用 MaxPages，三類各抓同樣篇數。
        var limit = options.Value.MaxArticles > 0 ? options.Value.MaxArticles : options.Value.MaxPages;
        await using var renderer = scanner.OpenRenderer(host, result);
        foreach (var (key, member) in membership.Where(x => !pages.ContainsKey(x.Key)).ToList())
        {
            if (limit > 0 && pages.Count >= limit)
            {
                result.ArticleLimitReached = true;
                return;
            }
            await checkpoint();
            try
            {
                result.Logs.EnterPage(member.ArticleUrl);
                var page = await scanner.FetchArticleAsync(member.ArticleUrl, key, host, renderer, result, token);
                if (page == null)
                {
                    // 只有 sub_id 的項目是子分類列表時本來就不當文章，不算錯誤。
                    if (!SiteArticleDetector.IsSubPageKey(key))
                        result.AddError($"{member.ArticleUrl.PathAndQuery} 不是{kind.Name}詳細頁，沒有匯入。");
                    continue;
                }
                pages[key] = page with { Article = SiteArticleDetector.PreferListTitle(page.Article!, member.Title) };
                result.ArticlesFetched++;
            }
            // 文章轉到外站（例 Google Drive、新聞網站）：沒有內文可抓，用列表上的標題建成外部連結文章。
            catch (SiteCrawlExternalRedirectException ex) when (kind == ArticleKind && member.Title != null
                && ex.Target.AbsoluteUri.Length <= MaxLinkUrlLength)
            {
                pages[key] = new SiteLayoutScanner.LayoutPage(SiteLayoutScanner.Normalize(member.ArticleUrl), null, null,
                    Article: new SiteArticleInfo(key, member.Title), Title: member.Title, ExternalUrl: ex.Target);
                result.ArticlesFetched++;
            }
            catch (Exception ex) when (!token.IsCancellationRequested &&
                ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
            {
                if (SiteCrawlHttp.IsTimeout(ex)) result.TimedOutSources.Add(member.ArticleUrl);
                result.AddError($"無法抓取{kind.Name} {member.ArticleUrl.PathAndQuery}。{ex.Message}");
            }
            await Task.Delay(FetchDelay, token);
        }
    }

    // 第一輪只建文章（取得新站 Id），並記下新站網址：第二輪寫內文時，連到其他文章／商品的連結才改寫得到
    // （之前邊建邊寫，連到還沒建的文章會留在舊站）。
    private sealed record DetailTarget(long Id, string? StateKey, string SourceHash, SiteCrawlStateItem? Previous, bool Created);

    private async Task<Dictionary<string, DetailTarget>> CreateArticlesAsync(Dictionary<string, SiteLayoutScanner.LayoutPage> pages,
        Dictionary<string, Membership> membership, ArticleGroups groups, long websiteId, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        var existing = await db.Article.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted)
            .Select(x => new { x.Id, x.Title }).OrderBy(x => x.Id).ToListAsync(token);
        var existingIds = existing.Select(x => x.Id).ToHashSet();
        var byTitle = existing.Where(x => x.Title != null).ToLookup(x => x.Title!, x => x.Id, StringComparer.Ordinal);
        if (result.ImportState is { } state) ReuseImported(pages, groups, existingIds, state);
        var claimed = ReservedDetailIds(result, pages.Values.Concat(groups.Duplicates.Values.SelectMany(x => x)), existingIds, isProduct: false);
        var ids = new Dictionary<string, DetailTarget>(StringComparer.Ordinal);
        foreach (var (key, page) in pages)
        {
            await checkpoint();
            try
            {
                var member = membership.GetValueOrDefault(key);
                result.Logs.EnterPage(page.Url, page.Article!.Title);
                var target = await ResolveArticleAsync(page, member, byTitle, existingIds, claimed, websiteId, result);
                ids[key] = target;
                SiteCrawlHtml.RegisterDetail(result, page.Url, member?.ListUrl, isProduct: false, target.Id);
                if (target.StateKey != null && groups.Hashes.TryGetValue(key, out var contentHash))
                    result.ImportState?.RecordContent(target.StateKey, target.Id, contentHash);
                if (groups.Duplicates.TryGetValue(key, out var duplicates))
                    RegisterDuplicates(page, target.Id, duplicates, membership, existingIds, result);
                if (member != null) await UpdateOrderAsync(target, member, websiteId, result, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !token.IsCancellationRequested)
            {
                logger.LogError(ex, "Site crawl article save failed for {Url}", page.Url);
                result.AddError($"文章「{page.Article!.Title}」匯入失敗，請查看匯入紀錄。", ex);
            }
        }
        return ids;
    }

    // 文章順序依舊站。有人調過的不動：有記當初寫入的排序值就比對它；較早匯入的沒有記，當時一律是預設的 500。
    private async Task UpdateOrderAsync(DetailTarget target, Membership member, long websiteId, SiteLayoutResult result,
        CancellationToken token)
    {
        if (target.StateKey is not { } key || !target.Created && target.Previous == null) return;
        var order = DefaultArticleSerNo + member.Order;
        var article = await db.Article.SingleOrDefaultAsync(x => x.Id == target.Id && x.FK_WebsiteId == websiteId && !x.IsDeleted, token);
        if (article == null) return;
        if (article.SerNO != order)
        {
            if (article.SerNO != (target.Previous?.WrittenSerNo ?? DefaultArticleSerNo)) return;
            article.SerNO = order;
            await user.SaveChanges(article);
            result.DirectoryBindingsChanged = true;
        }
        result.ImportState?.RecordSerNo(key, target.Id, order);
    }

    private async Task FillArticlesAsync(Dictionary<string, SiteLayoutScanner.LayoutPage> pages, Dictionary<string, DetailTarget> ids,
        Dictionary<string, Membership> membership, SiteLayoutResult result, long websiteId,
        Func<Task> checkpoint, CancellationToken token)
    {
        var tagIds = membership.Values.SelectMany(x => x.TagIds).Distinct().ToList();
        var bound = (await db.Tag_Associates.Where(x => !x.IsDeleted && x.Type == TagAssociateTypeEnum.文章 && tagIds.Contains(x.FK_TId))
                .Select(x => new { x.FK_AId, x.FK_TId }).ToListAsync(token))
            .Select(x => (x.FK_AId, x.FK_TId)).ToHashSet();

        async Task BindTagsAsync(long articleId, IEnumerable<long>? tags)
        {
            foreach (var tagId in tags ?? [])
                if (bound.Add((articleId, tagId)))
                {
                    var binding = new Tag_Associate { FK_TId = tagId, FK_AId = articleId, Type = TagAssociateTypeEnum.文章 };
                    db.Tag_Associates.Add(binding);
                    await user.SaveChanges(binding);
                    result.DirectoryBindingsChanged = true;
                }
        }

        foreach (var (key, page) in pages)
        {
            if (!ids.TryGetValue(key, out var target)) continue;
            var id = target.Id;
            await checkpoint();
            try
            {
                var member = membership.GetValueOrDefault(key);
                result.Logs.EnterPage(page.Url, page.Article!.Title);
                var query = db.Article.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && x.Id == id);
                var content = query.AsNoTracking().Select(x => new SiteCrawlContentSnapshot(x.Html, x.Css, x.SaveHtml, x.SaveCss));
                var current = await content.SingleOrDefaultAsync(token);
                if (current == null) continue;
                var decision = SiteCrawlImportDecision.Write;
                if (page.ExternalUrl != null)
                {
                    // 外部連結文章沒有內文要寫，不走內文衝突；新站已有自己編輯的內文時不轉走。
                    if (target.Previous?.SourceHash == target.SourceHash)
                    {
                        result.CountUnchanged();
                        continue;
                    }
                    if (!current.IsEmpty && target.Previous?.WrittenHash != SiteCrawlFingerprint.ComputeWritten(current.Html, current.Css))
                    {
                        result.AddError($"文章「{page.Article!.Title}」在新站已有內容，沒有填入外部連結 {page.ExternalUrl.AbsoluteUri}。");
                        continue;
                    }
                }
                else decision = result.DecideImport(target.Previous, target.SourceHash, current, $"文章「{page.Article!.Title}」");
                // 併入的重複文章在其他目錄時，內文沒重寫也要補上標籤，否則那個目錄會少這篇。
                await BindTagsAsync(id, member?.MergedTagIds);
                if (decision == SiteCrawlImportDecision.Unchanged)
                {
                    result.OldUrls.ReuseFiles(page.Content, page.Url, member?.ImageUrl);
                    continue;
                }
                // 封面不是內文，內文有衝突（有人改過）時一樣要換掉 NO IMAGE。
                var cover = member?.ImageUrl == null ? null : CoverImage(page, member.ImageUrl);
                var replaceCover = cover != null && cover != member!.ImageUrl;
                if (replaceCover && await html.ReplaceDefaultCoverAsync(member!.ImageUrl!, cover!, member.ListUrl, id,
                        FileBindTypeEnum.文章管理, result, checkpoint, token))
                    result.DirectoryBindingsChanged = true;
                if (decision == SiteCrawlImportDecision.Conflict)
                {
                    await ImportArticleContentAsync(target, page, member, websiteId, query, content, current, decision, result, checkpoint, token, false);
                    continue;
                }
                await BindTagsAsync(id, member?.TagIds);
                if (cover != null && !replaceCover)
                    await html.BindImageAsync(cover, member!.ListUrl, id, FileBindTypeEnum.文章管理, result, checkpoint, token);
                var useEmpty = target.Previous != null || current.IsEmpty;
                if (page.ExternalUrl == null
                    && !await ImportArticleContentAsync(target, page, member, websiteId, query, content, current, decision, result, checkpoint, token, useEmpty))
                    continue;
                await CompleteArticleAsync(page, member, target, query, result);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !token.IsCancellationRequested)
            {
                logger.LogError(ex, "Site crawl article import failed for {Url}", page.Url);
                result.AddError($"文章「{page.Article!.Title}」匯入失敗，請查看匯入紀錄。", ex);
            }
        }
    }

    private async Task<DetailTarget> ResolveArticleAsync(SiteLayoutScanner.LayoutPage page, Membership? member,
        ILookup<string, long> byTitle, HashSet<long> existingIds, HashSet<long> claimed, long websiteId, SiteLayoutResult result)
    {
        var info = page.Article!;
        var target = ResolveDetail(page, member, info.Title, byTitle, existingIds, claimed, result, isProduct: false);
        if (target.Id > 0) return target;
        var article = new Core.Models.Article
        {
            FK_WebsiteId = websiteId,
            Title = info.Title,
            NodeDate = member?.Date,
            SerNO = DefaultArticleSerNo + (member?.Order ?? 0),
            Description = member?.Description,
            LinkUrl = page.ExternalUrl?.AbsoluteUri,
            Visible = true,
            permanent = true,
            RemovedFromShelves = false
        };
        db.Article.Add(article);
        await user.SaveChanges(article);
        if (target.StateKey is { } key)
            await result.RecordImportTargetAsync(key, article.Id, page.Url, info.Title, true, article.Title,
                new SiteCrawlFields(article.NodeDate, article.Description, LinkUrl: article.LinkUrl));
        result.ArticlesCreated++;
        return target with { Id = article.Id, Created = true };
    }

    private async Task<bool> ImportArticleContentAsync(DetailTarget target, SiteLayoutScanner.LayoutPage page, Membership? member,
        long websiteId, IQueryable<Core.Models.Article> query,
        IQueryable<SiteCrawlContentSnapshot> contentQuery, SiteCrawlContentSnapshot current, SiteCrawlImportDecision decision, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token, bool useEmpty)
    {
        var content = SiteContentImporter.PrepareContent(page.Content!);
        // 只有 sub_id 的文章才放標題圖；一般詳細頁的標題圖是整個分類共用的，放進去每篇都會重複。
        var top = SitePageParts.PageTop(page, page.Article!.Title, SiteArticleDetector.IsSubPageKey(page.Article.Key));
        for (var i = top.Count - 1; i >= 0; i--) content.PrependChild(top[i]);
        result.ContentSource = SiteLayoutResult.SourceName(page.Article?.Title ?? page.Title, page.Url, "文章");
        var built = await gallery.BuildAsync(content, page.Url, websiteId, isArticle: true, page.SubTitle, result, checkpoint, token,
            photoArticleTitle: page.Article!.Title);
        // 沒套相簿樣板的文章補上同樣式的標題列（使用者 2026-12-09 同意）：舊站標題在內文區外面，前台文章頁也不顯示標題。
        if (built is { UsedTemplate: false })
            built = built with
            {
                Html = $"<div class=\"import-article-title mb-3\"><span class=\"d-inline-block fw-bold p-2\">{HttpUtility.HtmlEncode(page.Article.Title)}</span></div>{built.Html}",
                Css = SiteBuiltInTemplates.ArticleTitleCss + "\n" + built.Css
            };
        var latest = await contentQuery.SingleOrDefaultAsync(token);
        var title = page.Article!.Title;
        if (decision == SiteCrawlImportDecision.Conflict || !result.CheckContentUnchanged(current, latest, $"文章「{title}」"))
        {
            if (latest != null && target.StateKey is { } key)
            {
                await CompleteArticleAsync(page, member, target, query, result, contentWritten: false);
                await result.StageConflictAsync(SiteCrawlConflictKind.Article, target.Id, key, page.Url,
                    target.SourceHash, title, latest, target.Previous, built?.Html ?? "", built?.Css ?? "", title);
            }
            return false;
        }
        if (built == null) return useEmpty;

        var response = await articles.ImportConten(new ArticleSaveContenDto
        {
            Id = checked((int)target.Id),
            SaveHtml = built.Html,
            SaveCss = built.Css
        }, manualEdit: false);
        if (built.UsedTemplate && response.Success) result.ArticleTemplatesApplied++;
        if (!response.Success)
        {
            logger.LogWarning("Site crawl article content save failed for {ArticleId}: {Reason}", target.Id, response.Error);
            result.AddError($"文章「{page.Article!.Title}」的內容儲存失敗，請查看匯入紀錄。", response.Error);
        }
        return response.Success;
    }

    private async Task CompleteArticleAsync(SiteLayoutScanner.LayoutPage page, Membership? member, DetailTarget target,
        IQueryable<Core.Models.Article> query, SiteLayoutResult result, bool contentWritten = true)
    {
        if (!contentWritten && (target.Previous == null || member == null)) return;
        var saved = await query.AsNoTracking()
            .Select(x => new { x.Html, x.Css, x.SaveHtml, x.SaveCss, x.Title, x.NodeDate, x.Description, x.LinkUrl }).SingleOrDefaultAsync();
        if (saved == null) return;
        var previous = target.Previous;
        var sourceTitle = page.Article!.Title;
        var title = contentWritten && previous != null && SiteCrawlReimport.ShouldUpdate(sourceTitle, previous.SourceTitle, saved.Title, previous.WrittenTitle)
            ? sourceTitle : saved.Title;
        var newDate = member?.Date;
        var newDescription = member?.Description;
        var updateDate = member != null && ShouldWriteField(newDate, saved.NodeDate, previous, x => x.NodeDate);
        var updateDescription = member != null && ShouldWriteField(newDescription, saved.Description, previous, x => x.Description);
        // 內文這次沒寫入（衝突）時連結也不動，等內文處理完再一起更新。
        var newLink = page.ExternalUrl?.AbsoluteUri;
        var updateLink = contentWritten && member != null && ShouldWriteField(newLink, saved.LinkUrl, previous, x => x.LinkUrl);
        if (title != saved.Title || updateDate || updateDescription || updateLink)
        {
            var entity = await query.SingleAsync();
            if (title != saved.Title) entity.Title = title;
            if (updateDate) entity.NodeDate = newDate;
            if (updateDescription) entity.Description = newDescription;
            if (updateLink) entity.LinkUrl = newLink;
            await user.SaveChanges(entity);
        }
        if (!target.Created && (contentWritten || updateDate || updateDescription)) result.ArticlesUpdated++;
        if (target.StateKey is not { } key) return;
        var writtenTitle = previous == null || title != saved.Title ? title : previous.WrittenTitle;
        var written = new SiteCrawlFields(
            updateDate ? newDate : previous == null ? saved.NodeDate : previous.WrittenFields?.NodeDate,
            updateDescription ? newDescription : previous == null ? saved.Description : previous.WrittenFields?.Description,
            LinkUrl: updateLink ? newLink : previous == null ? saved.LinkUrl : previous.WrittenFields?.LinkUrl);
        var sourceFields = member == null ? previous?.SourceFields
            : new SiteCrawlFields(newDate, newDescription, LinkUrl: contentWritten ? newLink : previous?.SourceFields?.LinkUrl);
        if (!contentWritten)
        {
            if (previous?.WrittenFields != null)
                result.ImportState?.RecordFields(key, target.Id, written, sourceFields, member?.ListUrl);
            return;
        }
        result.ImportState?.RecordWritten(key, target.Id, page.Url, sourceTitle, target.SourceHash,
            new(SiteCrawlFingerprint.ComputeWritten(saved.Html, saved.Css), writtenTitle, written,
                SiteCrawlFingerprint.ComputeWritten(saved.SaveHtml, saved.SaveCss)), sourceFields, sourceListUrl: member?.ListUrl.AbsoluteUri);
    }

    private static bool ShouldWriteField<T>(T source, T saved, SiteCrawlStateItem? previous, Func<SiteCrawlFields, T> field)
    {
        if (EqualityComparer<T>.Default.Equals(source, saved)) return false;
        if (previous == null) return source is not null;
        return previous.WrittenFields != null && SiteCrawlReimport.ShouldUpdate(source,
            previous.SourceFields == null ? default! : field(previous.SourceFields), saved, field(previous.WrittenFields));
    }

    private static string? DetailStateKey(Uri url, bool isProduct) =>
        SiteCrawlHtml.DetailKey(url) is { } key ? (isProduct ? "Product|" : "Article|") + key : null;

    private static HashSet<long> ReservedDetailIds(SiteLayoutResult result, IEnumerable<SiteLayoutScanner.LayoutPage> pages,
        HashSet<long> existingIds, bool isProduct) =>
        pages.Select(page => DetailStateKey(page.Url, isProduct) is { } key ? result.ImportState?.Find(key)?.NewId : null)
            .OfType<long>().Where(existingIds.Contains).ToHashSet();

    private static DetailTarget ResolveDetail(SiteLayoutScanner.LayoutPage page, Membership? member, string title,
        ILookup<string, long> byTitle, HashSet<long> existingIds, HashSet<long> claimed, SiteLayoutResult result, bool isProduct)
    {
        var key = DetailStateKey(page.Url, isProduct);
        var previous = key == null ? null : result.ImportState?.Find(key);
        var id = previous != null ? existingIds.Contains(previous.NewId) ? previous.NewId : 0
            : byTitle[title].FirstOrDefault(claimed.Add);
        if (id > 0 && key != null && member != null)
            result.ImportState?.RememberList(key, id, member.ListUrl);
        return new(id, key, DetailSourceHash(page, member), id > 0 ? previous : null, false);
    }

    private static string DetailSourceHash(SiteLayoutScanner.LayoutPage page, Membership? member)
    {
        var imageUrl = member?.ImageUrl;
        if (member != null && imageUrl != null && Uri.TryCreate(member.ListUrl, imageUrl, out var image))
            imageUrl = image.AbsoluteUri;
        var hash = SiteCrawlFingerprint.ComputeSource(page.Content, page.Article!.Title, member?.Date, member?.Description, imageUrl);
        // 只有外部連結文章才加上連結，一般文章的指紋維持原樣，不會因改版全部重新比對。
        return page.ExternalUrl == null ? hash : SiteCrawlFingerprint.ComputeWritten(hash, page.ExternalUrl.AbsoluteUri);
    }

    private async Task BindListPagesAsync(ImportKind kind, List<ListPage> lists, Dictionary<string, Core.Models.Directory> directories,
        long websiteId, HashSet<long> handledMenus, SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        var menuLists = lists.Where(list => list.Menu != null && !result.HandledMenuIds.Contains(list.Menu.Id)).GroupBy(list => list.Menu!.Id).Select(group => group.First()).ToList();
        if (menuLists.Count == 0) return;
        result.Logs.LeavePage();
        var directoryTemplate = await FindDirectoryTemplateAsync(kind, websiteId, result, token);
        if (directoryTemplate is not { } found) return;
        var (templateHtml, templateCss) = found;

        foreach (var list in menuLists)
        {
            await checkpoint();
            var menu = list.Menu!;
            result.Logs.EnterPage(list.Page.Url, menu.Title);
            handledMenus.Add(menu.Id);
            // 同一頁同時列出子分類和文章（例 社團參訪：112年度…＋單篇文章）：目錄元件不能混排，子分類用選單目錄放在文章目錄上方。
            var hasCategories = kind == ArticleKind && list.Page.SubCategories is { Count: > 0 }
                && result.ImportedMenus.Any(x => x.ParentId == menu.Id);
            var sourceHash = SiteCrawlFingerprint.ComputeListSource(list.Page.Content, menu.SourceTitle,
                hasCategories ? kind.PurposeCode + "+menu-directory" : kind.PurposeCode, out var intro);
            if (await menuContent.PrepareAsync(websiteId, menu, list.Page, result, token, sourceHash) is not { } write) continue;
            var (introHtml, introCss) = await BuildListIntroAsync(list.Page, intro, result, checkpoint, token);
            var menuDirectory = HasMenuDirectory(templateHtml)
                ? await EnsureRootMenuDirectoryAsync(menu, websiteId, result, token) : null;
            var categoryHtml = "";
            if (hasCategories)
            {
                var categories = await SiteCategoryLists.EnsureMenuDirectoryAsync(db, user, websiteId, menu.Id, menu.Title, result, token);
                categoryHtml = SiteImportTemplates.BuildMenuDirectory(categories.Id, categories.Title ?? menu.Title);
            }
            var markup = introHtml + categoryHtml + BuildListPageHtml(kind, templateHtml, directories[list.TagName], menuDirectory, menu.Title);
            var css = introCss + templateCss;
            if (!await menuContent.CanWriteAsync(websiteId, menu, write, markup, css, result, token)) continue;
            var response = await webMenu.importConten(new MenuSaveContenDto
            {
                Id = checked((int)menu.Id),
                SaveHtml = markup,
                SaveCss = css
            });
            if (!response.Success)
            {
                logger.LogWarning("Site crawl list page bind failed for menu {MenuId}: {Reason}", menu.Id, response.Error);
                result.AddError($"選單「{menu.Title}」改用目錄元件失敗，請查看匯入紀錄。", response.Error);
                handledMenus.Remove(menu.Id);
                continue;
            }
            await menuContent.CompleteAsync(websiteId, menu, write, result);
            result.ListPagesBound++;
        }
    }

    // 分類頁：上方的分類介紹（例 乙太網路光電轉換器 的橫幅圖與標題）＋選單目錄。
    private async Task BindCategoryPagesAsync(List<SiteLayoutScanner.LayoutPage> pages, Dictionary<string, ImportedSiteMenu> menus,
        long websiteId, HashSet<long> handledMenus, SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        var bound = pages
            .Select(page => (Page: page, Menu: menus.GetValueOrDefault(SiteLayoutScanner.PageKey(page.Url))))
            .Where(x => x.Menu != null && !result.HandledMenuIds.Contains(x.Menu.Id) && !handledMenus.Contains(x.Menu.Id))
            .DistinctBy(x => x.Menu!.Id);
        foreach (var (page, found) in bound)
        {
            await checkpoint();
            var menu = found!;
            result.Logs.EnterPage(page.Url, menu.Title);
            handledMenus.Add(menu.Id);
            var sourceHash = SiteCrawlFingerprint.ComputeListSource(page.Content, menu.SourceTitle, "menu-directory", out var intro);
            if (await menuContent.PrepareAsync(websiteId, menu, page, result, token, sourceHash) is not { } write) continue;
            var directory = await SiteCategoryLists.EnsureMenuDirectoryAsync(db, user, websiteId, menu.Id, menu.Title, result, token);
            var (introHtml, introCss) = await BuildListIntroAsync(page, intro, result, checkpoint, token);
            var markup = introHtml + SiteImportTemplates.BuildMenuDirectory(directory.Id, directory.Title ?? menu.Title);
            if (!await menuContent.CanWriteAsync(websiteId, menu, write, markup, introCss, result, token)) continue;
            var response = await webMenu.importConten(new MenuSaveContenDto
            {
                Id = checked((int)menu.Id),
                SaveHtml = markup,
                SaveCss = introCss
            });
            if (!response.Success)
            {
                logger.LogWarning("Site crawl category page bind failed for menu {MenuId}: {Reason}", menu.Id, response.Error);
                result.AddError($"選單「{menu.Title}」改用選單目錄失敗，請查看匯入紀錄。", response.Error);
                handledMenus.Remove(menu.Id);
                continue;
            }
            result.HandledMenuIds.Add(menu.Id);
            await menuContent.CompleteAsync(websiteId, menu, write, result);
        }
    }

    // 列表上方的分類共用內容（例 房型價格表）放在目錄前面，跟舊站順序一致。
    private async Task<(string Html, string Css)> BuildListIntroAsync(SiteLayoutScanner.LayoutPage page,
        HtmlNode? intro, SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        // 舊站列表頁 #cont 上方的標題圖（例 長青 家庭用油），和一般頁面走同一個方法。
        var top = SitePageParts.PageTop(page, null, withSubTitle: true);
        if (intro == null && top.Count == 0) return ("", "");
        result.ContentSource = SiteLayoutResult.SourceName(page.SubTitle ?? page.Title, page.Url, "列表頁");
        var wrapper = HtmlNode.CreateNode("<div></div>");
        foreach (var node in top) wrapper.AppendChild(node);
        foreach (var child in intro?.ChildNodes.ToArray() ?? []) wrapper.AppendChild(child.CloneNode(true));
        var css = await html.CleanAsync(wrapper, page.Url, result, allowIframes: true, checkpoint, token);
        if (!SiteContentImporter.HasContent(wrapper)) return ("", "");
        var cleanCss = SiteContentImporter.WithTitleCss(SiteContentImporter.PageTitleHtml(page.SubTitle), sanitizer.SanitizePublicCss(css));
        // 目錄樣板自己有 container，介紹也要包，左右才會對齊。
        return ($"<div class=\"container\">{sanitizer.SanitizePublicHtml(wrapper.InnerHtml)}</div>", cleanCss.Length == 0 ? "" : cleanCss + "\n");
    }

    // 文章列表用程式內建的目錄版面（使用者 2026-12-01 決定，不再找「文章匯入目錄」元件）；
    // 商品列表仍用勾選「商品匯入目錄」的元件（Excel 商品匯入也在用這個用途）。
    private async Task<(string Html, string Css)?> FindDirectoryTemplateAsync(ImportKind kind, long websiteId,
        SiteLayoutResult result, CancellationToken token)
    {
        if (kind == ArticleKind)
            return (WithoutSvgPlaceholders(SiteBuiltInTemplates.ArticleDirectoryHtml), SiteBuiltInTemplates.ArticleDirectoryCss);
        var template = await gallery.FindTemplateAsync(websiteId, kind.PurposeCode, token);
        if (template == null)
        {
            result.AddError($"沒有勾選「{kind.PurposeName}」用途的元件，{kind.Name}列表頁改存成匯入當下的快照。");
            return null;
        }
        var templateHtml = WithoutSvgPlaceholders(SiteImportTemplates.DecodeComponentHtml(template.Html));
        if (!HasDirectoryMarker(kind, templateHtml))
        {
            result.AddError($"「{kind.PurposeName}」元件裡找不到目錄區塊（data-import-role 目錄標記或 catalog_frame），{kind.Name}列表頁改存成快照。");
            return null;
        }
        return (templateHtml, template.Css ?? "");
    }

    // 目錄卡片樣板（.templatecontent.d-none，前台複製後填入圖片）裡 GrapesJS 的 SVG 佔位圖 src="data:image/svg+xml…"：
    // 選單存檔會檢查內嵌圖片只收 PNG／JPEG／GIF／WebP／BMP，整頁存檔失敗（2026-12-17 妙管家「產品介紹」「常見問題類別」）。
    // 佔位圖不會顯示，src 清空即可。
    private static string WithoutSvgPlaceholders(string html) =>
        System.Text.RegularExpressions.Regex.Replace(html, "src\\s*=\\s*([\"'])data:image/svg\\+xml[^\"']*\\1", "src=\"\"",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static bool HasDirectoryMarker(ImportKind kind, string templateHtml)
    {
        var document = new HtmlDocument();
        document.LoadHtml(templateHtml);
        return FindDirectoryNode(kind, document) != null;
    }

    private static HtmlNode? FindDirectoryNode(ImportKind kind, HtmlDocument document) =>
        document.DocumentNode.SelectSingleNode(kind.DirectoryMarker) ?? document.DocumentNode.SelectSingleNode(kind.FallbackMarker);

    private static bool HasMenuDirectory(string templateHtml)
    {
        var document = new HtmlDocument();
        document.LoadHtml(templateHtml);
        return document.DocumentNode.SelectSingleNode(MenuDirectoryMarker) != null;
    }

    // 樣板側邊的選單目錄列最上層選單底下的頁面（例 產品介紹），和後台商品匯入的做法一致。
    private Task<Core.Models.Directory> EnsureRootMenuDirectoryAsync(ImportedSiteMenu menu, long websiteId,
        SiteLayoutResult result, CancellationToken token)
    {
        var rootId = SiteMenuImporter.RootOf(menu, result) ?? menu.Id;
        var title = result.ImportedMenus.FirstOrDefault(x => x.Id == rootId)?.Title ?? menu.Title;
        return SiteCategoryLists.EnsureMenuDirectoryAsync(db, user, websiteId, rootId, title, result, token);
    }

    private static string BuildListPageHtml(ImportKind kind, string templateHtml, Core.Models.Directory directory,
        Core.Models.Directory? menuDirectory, string pageTitle)
    {
        var document = new HtmlDocument();
        document.LoadHtml(templateHtml);
        var node = FindDirectoryNode(kind, document)!;
        SetDirectory(node, directory);
        // 樣板可能留著製作時綁的目錄編號，不換掉前台會查不到選單。
        if (menuDirectory != null && document.DocumentNode.SelectSingleNode(MenuDirectoryMarker) is { } menuNode)
            SetDirectory(menuNode, menuDirectory);
        if (document.DocumentNode.SelectSingleNode(TitleMarker) is { } title)
            (title.SelectSingleNode(".//span") ?? title).InnerHtml = HttpUtility.HtmlEncode(pageTitle);
        return SiteImportTemplates.BodyHtml(document);
    }

    private static void SetDirectory(HtmlNode node, Core.Models.Directory directory)
    {
        node.SetAttributeValue("data-dirid", directory.Id.ToString());
        node.SetAttributeValue("data-diridname", directory.Title ?? "");
    }

    // 舊站沒設封面的文章會用預設圖（/upload/default/defaultImg.png，畫面是 NO IMAGE），改用標題圖或內文第一張照片；
    // 照片都在 /upload/ 底下，/images/ 的檔案圖示不算。都沒有時維持預設圖。
    private static string CoverImage(SiteLayoutScanner.LayoutPage page, string listImage)
    {
        const string defaultFolder = "/upload/default/";
        if (!listImage.Contains(defaultFolder, StringComparison.OrdinalIgnoreCase)) return listImage;
        if (page.TitleImage != null && SiteArticleDetector.IsSubPageKey(page.Article!.Key)) return page.TitleImage.AbsoluteUri;
        foreach (var image in page.Content?.SelectNodes(".//img") ?? Enumerable.Empty<HtmlNode>())
        {
            var src = HttpUtility.HtmlDecode(SiteCrawlHtml.ImageSource(image)).Trim();
            if (src.Length > 0 && Uri.TryCreate(page.Url, src, out var url) && SiteCrawlHttp.IsAllowed(url, page.Url.IdnHost)
                && url.AbsolutePath.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase)
                && !url.AbsolutePath.StartsWith(defaultFolder, StringComparison.OrdinalIgnoreCase))
                return url.AbsoluteUri;
        }
        return listImage;
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
