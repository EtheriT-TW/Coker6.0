using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.SiteCrawl;

// 確認畫面上的一項建議調整。Modified＝匯入後有人改過這個選單，畫面預設不勾。
public sealed record SiteMenuAdjustment(string Id, string Title, string Current, string Suggested, string? SourceUrl, bool Modified);

// 修正先前匯入放錯的選單（使用者 2026-12-09 決定：正式站不能刪 _crawl，而且有人調整過選單，所以逐項列出、勾了才動）：
// 單篇內容被建成選單 → 改成文章；子頁掛錯上層 → 移回去；左欄子頁出現在主選單 → 不顯示於主選單。
// 一般重新匯入仍不動既有選單的位置。只處理 _crawl 有對照的選單，編輯自己新增的不碰。
public sealed class SiteMenuAdjuster(CokerDbContext db, LoginUserData user, IWebsiteCacheStateAppService cache)
{
    private const char Separator = '\u001f';
    private const string ToArticle = "article";
    private const string Move = "move";
    private const string Hide = "hide";
    private const int MaxDepth = 10;
    // 匯入寫入選單後才記對照時間，差一點點不算有人改過。
    private static readonly TimeSpan ModifiedTolerance = TimeSpan.FromMinutes(1);

    private sealed record MenuRow(long Id, string? Title, long? ParentId, bool ShowToMenu, bool Removed, DateTime? ModifiedAt);

    internal async Task<List<SiteMenuAdjustment>> SuggestAsync(long websiteId, IReadOnlyList<SiteMenuLink> tree,
        SitePageExtras extras, Uri entry, SiteCrawlImportState imports, CancellationToken token)
    {
        var suggestions = new List<SiteMenuAdjustment>();
        if (!imports.HasSavedState) return suggestions;
        var menus = (await db.WebMenus.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted)
                .Select(x => new { x.Id, x.Title, x.FK_TopNodeId, x.ShowToMenu, x.RemovedFromShelves, x.LastModificationTime })
                .ToListAsync(token))
            .ToDictionary(x => x.Id, x => new MenuRow(x.Id, x.Title, x.FK_TopNodeId, x.ShowToMenu, x.RemovedFromShelves, x.LastModificationTime));
        var parents = menus.Values.Where(x => x.ParentId != null).Select(x => x.ParentId!.Value).ToHashSet();
        // 同一個選單對到多個舊站網址時無法確定是哪一頁，不建議。
        var shared = imports.Items.Where(x => x.Key.StartsWith("Menu|", StringComparison.Ordinal))
            .GroupBy(x => x.Value.NewId).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet();
        var mainPages = new HashSet<string>(StringComparer.Ordinal) { SiteLayoutScanner.PageKey(entry) };
        CollectMainPages(tree);
        var handled = new HashSet<long>();

        foreach (var (pageKey, listed) in extras.ListedArticles)
        {
            // 底下還有子選單的不列，避免子選單跟著上層一起消失。
            if (mainPages.Contains(pageKey) || Find(listed.Url) is not { } found || parents.Contains(found.Menu.Id)
                || !handled.Add(found.Menu.Id)) continue;
            var list = Find(listed.ListUrl)?.Menu.Title ?? "列表";
            var modified = IsModified(found.Item, found.Menu) || await IsContentEditedAsync(found.Item, token);
            suggestions.Add(new(string.Join(Separator, ToArticle, found.Key), found.Menu.Title ?? "", Place(found.Menu),
                $"改成「{list}」的文章（原選單下架，不刪除）", listed.Url.AbsoluteUri, modified));
        }
        Walk(tree, null);
        return suggestions;

        (string Key, SiteCrawlStateItem Item, MenuRow Menu)? Find(Uri url)
        {
            var key = imports.MenuKey(url);
            if (imports.Find(key) is not { } item || shared.Contains(item.NewId)
                || !menus.TryGetValue(item.NewId, out var menu) || menu.Removed) return null;
            return (key, item, menu);
        }

        void CollectMainPages(IReadOnlyList<SiteMenuLink> level)
        {
            foreach (var link in level)
            {
                if (link is { IsSection: false, IsCategory: false, Url: not null }) mainPages.Add(SiteLayoutScanner.PageKey(link.Url));
                CollectMainPages(link.Children);
            }
        }

        void Walk(IReadOnlyList<SiteMenuLink> level, SiteMenuLink? parent)
        {
            foreach (var link in level)
            {
                Walk(link.Children, link);
                if (!link.IsSection && !link.IsCategory || link.Url == null || parent?.Url == null
                    || mainPages.Contains(SiteLayoutScanner.PageKey(link.Url))
                    || Find(link.Url) is not { } found || Find(parent.Url) is not { } target
                    || found.Menu.Id == target.Menu.Id || IsInside(target.Menu, found.Menu.Id)) continue;
                var moving = found.Menu.ParentId != target.Menu.Id;
                if (!moving && !found.Menu.ShowToMenu || !handled.Add(found.Menu.Id)) continue;
                suggestions.Add(new(string.Join(Separator, moving ? Move : Hide, found.Key, target.Key), found.Menu.Title ?? "",
                    Place(found.Menu),
                    moving ? $"移到「{target.Menu.Title}」底下，不顯示於主選單" : "不顯示於主選單（舊站主選單沒有）",
                    link.Url.AbsoluteUri, IsModified(found.Item, found.Menu)));
            }
        }

        bool IsInside(MenuRow menu, long ancestorId)
        {
            var current = menu;
            for (var depth = 0; depth < MaxDepth && current.ParentId is { } id && menus.TryGetValue(id, out var next); depth++)
            {
                if (id == ancestorId) return true;
                current = next;
            }
            return false;
        }

        string Place(MenuRow menu) =>
            (menu.ParentId is { } id && menus.TryGetValue(id, out var parent) ? $"「{parent.Title}」底下的選單" : "第一層選單")
            + (menu.ShowToMenu ? "，顯示於主選單" : "");
    }

    // 有記當初寫入的上層時直接比對；較早匯入的沒有，用最後修改時間判斷。
    private static bool IsModified(SiteCrawlStateItem item, MenuRow menu) =>
        item.WrittenParentId is { } parentId ? parentId != (menu.ParentId ?? 0)
            : menu.ModifiedAt is { } time && time.ToUniversalTime() > item.ImportedAt.UtcDateTime + ModifiedTolerance;

    private async Task<bool> IsContentEditedAsync(SiteCrawlStateItem item, CancellationToken token)
    {
        if (item.WrittenHash == null) return false;
        var content = await db.WebMenus.AsNoTracking().Where(x => x.Id == item.NewId)
            .Select(x => new { x.Html, x.Css }).SingleOrDefaultAsync(token);
        return content != null && SiteCrawlFingerprint.ComputeWritten(content.Html, content.Css) != item.WrittenHash;
    }

    // 匯入開始前套用勾選的項目。改成文章的先從對照移開，後面的匯入才會把那頁當成文章；選單等文章建好才下架（FinishAsync）。
    internal async Task ApplyAsync(long websiteId, IReadOnlyCollection<string> selected, SiteLayoutResult result, CancellationToken token)
    {
        if (selected.Count == 0 || result.ImportState is not { } imports) return;
        var changed = false;
        foreach (var id in selected)
        {
            var parts = id.Split(Separator);
            if (parts.Length < 2 || !parts[1].StartsWith("Menu|", StringComparison.Ordinal)
                || imports.Find(parts[1]) is not { } item) continue;
            if (parts[0] == ToArticle)
                imports.RetireMenu(parts[1]);
            else if (parts[0] is Move or Hide && parts.Length == 3 && imports.Find(parts[2]) is { } target)
                changed |= await MoveAsync(websiteId, parts[1], item.NewId, target.NewId, parts[0] == Move, result, token);
        }
        if (changed) await TouchMenusAsync(websiteId);
        await result.SaveImportStateAsync();
    }

    private async Task<bool> MoveAsync(long websiteId, string key, long menuId, long parentId, bool move,
        SiteLayoutResult result, CancellationToken token)
    {
        var tree = await db.WebMenus.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted)
            .Select(x => new { x.Id, x.FK_TopNodeId, x.FK_RootNodeId }).ToListAsync(token);
        var parent = tree.FirstOrDefault(x => x.Id == parentId);
        if (parent == null || tree.All(x => x.Id != menuId)) return false;
        var family = new HashSet<long> { menuId };
        while (tree.Where(x => x.FK_TopNodeId is { } top && family.Contains(top)).Select(x => x.Id).ToList() is var children
            && children.Any(id => !family.Contains(id)))
            family.UnionWith(children);
        if (move && family.Contains(parentId)) return false;

        var rows = await db.WebMenus.Where(x => x.FK_WebsiteId == websiteId && family.Contains(x.Id)).ToListAsync(token);
        var menu = rows.Single(x => x.Id == menuId);
        menu.ShowToMenu = false;
        if (move)
        {
            menu.FK_TopNodeId = parentId;
            foreach (var row in rows) row.FK_RootNodeId = parent.FK_RootNodeId ?? parentId;
        }
        await user.SaveChanges(rows.Where(x => move || x.Id == menuId).ToList<object>());
        result.ImportState?.RecordParent(key, menuId, menu.FK_TopNodeId);
        result.MenusAdjusted++;
        return true;
    }

    // 文章建好後下架原選單，並記下舊網址 → 文章網址，讓 SiteRouteRenamer 換掉全站連結。
    // 文章沒建成（例 列表頁沒勾選）時還原對照，選單維持原樣。
    internal async Task FinishAsync(long websiteId, SiteLayoutResult result, CancellationToken token)
    {
        if (result.ImportState is not { } imports) return;
        var retired = imports.RetiredMenus().ToList();
        if (retired.Count == 0) return;
        var org = result.OrgName?.Trim('/');
        var prefix = string.IsNullOrEmpty(org) ? "/" : $"/{org}/";
        foreach (var (key, item) in retired)
        {
            var detail = Uri.TryCreate(item.SourceUrl, UriKind.Absolute, out var url) ? SiteCrawlHtml.DetailKey(url) : null;
            if (detail == null || !result.DetailRoutes.TryGetValue(detail, out var route))
            {
                imports.RestoreMenu(key);
                result.AddError($"選單「{item.SourceTitle ?? item.WrittenTitle}」沒能改成文章，選單維持原樣。");
                continue;
            }
            var menu = await db.WebMenus.SingleOrDefaultAsync(x => x.Id == item.NewId && x.FK_WebsiteId == websiteId && !x.IsDeleted, token);
            if (menu != null)
            {
                menu.RemovedFromShelves = true;
                await user.SaveChanges(menu);
                result.MenusConverted++;
                if (!string.IsNullOrEmpty(menu.RouterName) && route.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    result.RenamedRoutes.Add((menu.RouterName, route[prefix.Length..]));
            }
            imports.ForgetRetired(key);
        }
        await TouchMenusAsync(websiteId);
        await result.SaveImportStateAsync();
    }

    private async Task TouchMenusAsync(long websiteId)
    {
        await cache.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.Menu);
        await cache.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.DirectoryMenu);
    }
}
