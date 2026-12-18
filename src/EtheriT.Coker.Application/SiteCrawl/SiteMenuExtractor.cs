using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

// IsCategory：舊站分類頁子分類列表裡的一項（主選單沒有），建成「不顯示於主選單」但選單目錄列得出來的選單。
// RouterName：使用者在確認畫面填的路徑名稱（null＝沿用既有或自動產生）。
// SelectionKey：確認畫面上的 Key（SiteMenuSelection.Apply 填），匯入左欄子頁時用來找它們的選擇。
// IsSection：偵測時接到主選單項目底下的左欄子頁（只給確認畫面用，匯入時左欄子頁另外由 ImportSectionMenusAsync 建）；
// 商品分類選單（AttachProductMenu）也用這個標記，但偵測與匯入都直接跟著主選單建。
internal sealed record SiteMenuLink(string Title, Uri? Url, bool OpensNewTab, IReadOnlyList<SiteMenuLink> Children,
    bool IsCategory = false, string? RouterName = null, string? SelectionKey = null, bool IsSection = false);

internal static class SiteMenuExtractor
{
    // 父層讀不到名稱（純圖片按鈕又沒有 alt）但底下有子選單時，暫用這個名稱建父層，
    // 不再把子選單提到上一層（2026-12-17 妙管家首頁子選單全變主選單）。
    internal const string UnnamedTitle = "未命名選單";

    private const string Navigation = "//nav | //*[@role='navigation'] | //*[" +
        "contains(concat(' ',normalize-space(@class),' '),' aumenu ') or @id='aumenu' or " +
        "contains(concat(' ',normalize-space(@class),' '),' main-menu ') or @id='main-menu' or " +
        "contains(concat(' ',normalize-space(@class),' '),' navbar-nav ')]";

    internal static IReadOnlyList<SiteMenuLink> Extract(HtmlDocument document, Uri url)
    {
        var root = document.DocumentNode;
        var candidates = root.SelectNodes(Navigation) ?? Enumerable.Empty<HtmlNode>();
        var navigation = candidates.Where(node => !node.Ancestors().Any(IsPeripheral))
            .Select(node => ReadNavigation(node, url)).OrderByDescending(items => items.Count).FirstOrDefault();
        if (navigation is { Count: > 0 }) return navigation;
        var header = root.SelectSingleNode("//header[not(ancestor::article or ancestor::main)]");
        return header == null ? [] : ReadNavigation(header, url);
    }

    // 舊系統的商品分類選單 #pmenu（例 妙管家：品牌 → 系列）每頁左欄都有、主選單沒有，接到同單元（au_id 相同）、
    // 沒有下拉的主選單項目底下。標成 IsSection：不顯示於主選單，由左側選單目錄列出。
    internal static IReadOnlyList<SiteMenuLink> AttachProductMenu(IReadOnlyList<SiteMenuLink> links, HtmlDocument document, Uri url)
    {
        var menu = document.DocumentNode.SelectSingleNode("//*[@id='pmenu']");
        var categories = menu == null ? [] : MarkSection(ReadNavigation(menu, url));
        if (FirstUnit(categories) is not { } unit) return links;
        var attached = false;
        return Attach(links);

        List<SiteMenuLink> Attach(IReadOnlyList<SiteMenuLink> level) => level.Select(link =>
        {
            if (attached) return link;
            if (link.Children.Count > 0) return link with { Children = Attach(link.Children) };
            if (Unit(link.Url) != unit) return link;
            attached = true;
            return link with { Children = categories };
        }).ToList();

        static List<SiteMenuLink> MarkSection(IReadOnlyList<SiteMenuLink> level) =>
            level.Select(link => link with { IsSection = true, Children = MarkSection(link.Children) }).ToList();

        static string? FirstUnit(IReadOnlyList<SiteMenuLink> level) =>
            level.Select(link => Unit(link.Url) ?? FirstUnit(link.Children)).FirstOrDefault(value => value != null);

        static string? Unit(Uri? target) =>
            target == null ? null : System.Web.HttpUtility.ParseQueryString(target.Query)["au_id"];
    }

    private static bool IsPeripheral(HtmlNode node) =>
        node.Name is "aside" or "footer" || node.GetAttributeValue("role", "") == "contentinfo";

    private static IReadOnlyList<SiteMenuLink> ReadNavigation(HtmlNode navigation, Uri url)
    {
        var items = navigation.Descendants("li")
            .Where(item => !item.Ancestors().TakeWhile(parent => parent != navigation).Any(parent => parent.Name == "li"))
            .ToList();
        return items.Count > 0
            ? ReadList(items, url, 0, new int[1])
            : navigation.Descendants("a").Select(anchor => ReadAnchor(anchor, url, []))
                .OfType<SiteMenuLink>().DistinctBy(item => (item.Title, item.Url)).ToList();
    }

    // unnamed：這次讀取已用掉的「未命名選單」流水號。
    private static List<SiteMenuLink> ReadList(IEnumerable<HtmlNode> items, Uri url, int depth, int[] unnamed)
    {
        if (depth >= 12) return [];
        var result = new List<SiteMenuLink>();
        foreach (var item in items)
        {
            var children = ReadList(item.Descendants("li")
                .Where(child => child.Ancestors("li").FirstOrDefault() == item), url, depth + 1, unnamed);
            var anchor = item.Descendants().FirstOrDefault(node => node.Name is "a" or "button"
                && node.Ancestors("li").FirstOrDefault() == item);
            if (anchor != null && ReadAnchor(anchor, url, children) is { } link) result.Add(link);
            // 沒有連結的 li 只是包住子清單的外框，子項目照舊往上提；有按鈕只是讀不到名稱的才建暫用名稱的父層。
            else if (children.Count > 0 && anchor == null) result.AddRange(children);
            else if (children.Count > 0)
                result.Add(new SiteMenuLink($"{UnnamedTitle} {++unnamed[0]}", ReadTarget(anchor!, url),
                    anchor!.GetAttributeValue("target", "") == "_blank", children));
        }
        return result.DistinctBy(item => (item.Title, item.Url)).ToList();
    }

    private static SiteMenuLink? ReadAnchor(HtmlNode anchor, Uri pageUrl, IReadOnlyList<SiteMenuLink> children)
    {
        var title = ReadTitle(anchor);
        if (title.Length == 0 || title.All(character => char.IsPunctuation(character) || char.IsSymbol(character)))
            return null;
        var target = ReadTarget(anchor, pageUrl);
        return target == null && children.Count == 0
            ? null : new SiteMenuLink(title, target, anchor.GetAttributeValue("target", "") == "_blank", children);
    }

    // 名稱依序取：文字、aria-label、舊系統的 data-textReplace、圖片按鈕的 alt／title（舊站 alt 常是一個空白，要略過）。
    private static string ReadTitle(HtmlNode anchor)
    {
        var image = anchor.Descendants("img").FirstOrDefault();
        return new[]
            {
                anchor.InnerText, anchor.GetAttributeValue("aria-label", ""), anchor.GetAttributeValue("data-textReplace", ""),
                image?.GetAttributeValue("alt", "") ?? "", image?.GetAttributeValue("title", "") ?? ""
            }
            .Select(text => Regex.Replace(HtmlEntity.DeEntitize(text), @"\s+", " ").Trim())
            .FirstOrDefault(text => text.Length > 0) ?? "";
    }

    private static Uri? ReadTarget(HtmlNode anchor, Uri pageUrl)
    {
        var href = HtmlEntity.DeEntitize(anchor.GetAttributeValue("href", "")).Trim();
        return href.Length > 0 && !href.StartsWith('#') && Uri.TryCreate(pageUrl, href, out var parsed) &&
            parsed.Scheme is "https" or "http" && parsed.UserInfo.Length == 0
            ? parsed : null;
    }

    // 樹裡用了「未命名選單」暫用名稱的項目數。
    internal static int CountUnnamed(IEnumerable<SiteMenuLink> links) =>
        links.Sum(link => (link.Title.StartsWith(UnnamedTitle, StringComparison.Ordinal) ? 1 : 0) + CountUnnamed(link.Children));
}
