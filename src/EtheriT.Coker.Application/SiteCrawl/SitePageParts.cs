using System.Text.RegularExpressions;
using System.Web;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

internal sealed record SiteMarqueeItem(string Title, Uri? Link);

// 舊站版面上「不在內文裡」的零件，2026-11-13 對 ayawan.com.tw 實測（兩者都是 JS 載入，要用渲染後的頁面讀）：
// 跑馬燈＝#hd_marquee ul.marquee 的 li；分類子選單＝左欄 #left_main_menu 的連結（主選單沒有下拉，子頁只列在這裡）。
internal static partial class SitePageParts
{
    private const string MarqueeItems =
        "//*[@id='hd_marquee']//li | //ul[contains(concat(' ',normalize-space(@class),' '),' marquee ')]/li | //marquee";
    private const string SectionLinks = "//*[@id='left_main_menu']//a[@href]";
    // 網站 Logo（2026-11-18 superiorlink、ayawan 實測）：舊站是 h1#logo > a#logo_link > img#hd_logo；
    // 其他站退而找 id／class 為 logo 的區塊裡的圖，或版頭裡 id／class／alt／檔名含 logo 的圖。頁尾的 logo 不算。
    private const string NotInFooter = "not(ancestor::footer or ancestor::*[@id='foorerContent' or @id='foot'])";
    private const string LogoBlock =
        "@id='logo' or @id='logo_link' or contains(concat(' ',normalize-space(@class),' '),' logo ')";
    private const string LogoHint =
        "contains(translate(concat(@id,' ',@class,' ',@alt,' ',@src),'LOGO','logo'),'logo')";
    private static readonly string[] LogoImages =
    [
        "//img[@id='hd_logo']",
        $"//*[{LogoBlock}]//img[{NotInFooter}]",
        $"//header//img[{LogoHint}][{NotInFooter}]"
    ];
    private const int MaxMarqueeTitleLength = 120;
    private const int MaxMarqueeLinkLength = 255;
    private const int MaxMenuTitleLength = 100;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    // 左欄的展開按鈕沒有網址，href 是折疊區塊 id「#collapseSub{sub_id}-{層}」。
    [GeneratedRegex(@"^#collapseSub(?<id>\d+)-")]
    private static partial Regex CollapseToggle();

    [GeneratedRegex(@"^\d+$")]
    private static partial Regex Digits();

    internal static IReadOnlyList<SiteMarqueeItem> ReadMarquee(HtmlDocument document, Uri pageUrl)
    {
        var items = new List<SiteMarqueeItem>();
        foreach (var node in document.DocumentNode.SelectNodes(MarqueeItems) ?? Enumerable.Empty<HtmlNode>())
        {
            var title = Text(node);
            if (title == null || items.Any(item => item.Title == title)) continue;
            var href = node.SelectSingleNode(".//a[@href]")?.GetAttributeValue("href", "");
            var link = href != null && Uri.TryCreate(pageUrl, HtmlEntity.DeEntitize(href).Trim(), out var target)
                && target.Scheme is "http" or "https" && target.AbsoluteUri.Length <= MaxMarqueeLinkLength
                ? target : null;
            items.Add(new SiteMarqueeItem(Truncate(title, MaxMarqueeTitleLength), link));
        }
        return items;
    }

    internal static IReadOnlyList<SiteMenuLink> ReadSectionMenu(HtmlDocument document, Uri pageUrl, string host)
    {
        if (ReadOwnGroup(document, pageUrl, host) is { Count: > 0 } own) return own;
        var links = new List<SiteMenuLink>();
        foreach (var anchor in document.DocumentNode.SelectNodes(SectionLinks) ?? Enumerable.Empty<HtmlNode>())
        {
            var title = Text(anchor);
            var href = HtmlEntity.DeEntitize(anchor.GetAttributeValue("href", "")).Trim();
            if (title == null || href.StartsWith('#') || !Uri.TryCreate(pageUrl, href, out var target)
                || !SiteCrawlHttp.IsAllowed(target, host))
                continue;
            var key = SiteLayoutScanner.PageKey(target);
            if (links.Any(link => SiteLayoutScanner.PageKey(link.Url!) == key)) continue;
            links.Add(new SiteMenuLink(Truncate(title, MaxMenuTitleLength), target,
                anchor.GetAttributeValue("target", "") == "_blank", []));
        }
        return links;
    }

    // 左欄用折疊群組分開各頁的子頁（例 社團活動 #collapseSub8-1、社團參訪 #collapseSub9-1）時，只取這頁自己那一組的第一層，
    // 否則兩組子頁會全部算到第一個選單。群組裡的下一層群組（例 日常剪影 → 108年度）本身就是一頁，網址用 sub_id 組回來。
    private static List<SiteMenuLink> ReadOwnGroup(HtmlDocument document, Uri pageUrl, string host)
    {
        var links = new List<SiteMenuLink>();
        var subId = HttpUtility.ParseQueryString(pageUrl.Query)["sub_id"]?.Trim() ?? "";
        if (!Digits().IsMatch(subId)) return links;
        var group = document.DocumentNode.SelectSingleNode(
            $"//*[@id='left_main_menu']//*[starts-with(@id,'collapseSub{subId}-')]");
        foreach (var anchor in group?.SelectNodes(".//a[@href]") ?? Enumerable.Empty<HtmlNode>())
        {
            if (anchor.Ancestors().FirstOrDefault(node =>
                    node.GetAttributeValue("id", "").StartsWith("collapseSub", StringComparison.Ordinal)) != group) continue;
            var title = Text(anchor);
            if (title == null || GroupLinkUrl(anchor, pageUrl) is not { } target || !SiteCrawlHttp.IsAllowed(target, host)) continue;
            var key = SiteLayoutScanner.PageKey(target);
            if (links.Any(link => SiteLayoutScanner.PageKey(link.Url!) == key)) continue;
            links.Add(new SiteMenuLink(Truncate(title, MaxMenuTitleLength), target,
                anchor.GetAttributeValue("target", "") == "_blank", []));
        }
        return links;
    }

    private static Uri? GroupLinkUrl(HtmlNode anchor, Uri pageUrl)
    {
        var href = HtmlEntity.DeEntitize(anchor.GetAttributeValue("href", "")).Trim();
        var toggle = CollapseToggle().Match(href);
        if (toggle.Success)
        {
            var auId = HttpUtility.ParseQueryString(pageUrl.Query)["au_id"]?.Trim() ?? "";
            return Digits().IsMatch(auId)
                ? new UriBuilder(pageUrl) { Query = $"au_id={auId}&sub_id={toggle.Groups["id"].Value}", Fragment = "" }.Uri
                : null;
        }
        return !href.StartsWith('#') && Uri.TryCreate(pageUrl, href, out var target) ? target : null;
    }

    // 內文區 #cont 上方的標題圖（例 一心育幼院 行事公告的文章、徵信各年度），不在內文裡。
    internal static Uri? ReadTitleImage(HtmlDocument document, Uri pageUrl)
    {
        var image = document.DocumentNode.SelectSingleNode("//*[@id='titleImg']//img");
        var src = image == null ? "" : HtmlEntity.DeEntitize(SiteCrawlHtml.ImageSource(image)).Trim();
        return src.Length > 0 && Uri.TryCreate(pageUrl, src, out var url) && url.Scheme is "http" or "https" ? url : null;
    }

    // 頁中區 #center 裡、內文區 #cont 外面的其他區塊，一律跟著頁面匯入（使用者 2026-12-18 要求「center 區塊一律匯入」）。
    // 拿掉的只有新站自己會產生、或另外處理的：內文 #cont、標題圖與標題（PageTop 另外放）、跑馬燈、麵包屑、
    // 列印分享列（靠舊站 JS，新站有自己的分享）、輪播、noscript／腳本、無障礙定位點。
    private const string CenterSkipped = ".//*[@id='cont' or @id='titleImg' or @id='titleBlock' or @id='hd_marquee' or @id='road' " +
        "or @id='socal_bar' or @id='bannerCont' or self::noscript or self::script " +
        "or contains(concat(' ',normalize-space(@class),' '),' accesskey ')] | .//comment()";

    internal static HtmlNode? ReadCenterExtras(HtmlDocument document)
    {
        var center = document.DocumentNode.SelectSingleNode("//*[@id='center']")?.CloneNode(true);
        if (center == null) return null;
        foreach (var node in center.SelectNodes(CenterSkipped)?.ToArray() ?? []) node.Remove();
        return string.IsNullOrWhiteSpace(center.InnerText) && center.SelectSingleNode(".//img|.//iframe|.//video") == null
            ? null : center;
    }

    // 頁面上方、內文區 #cont 外面的共用區塊：標題圖 #titleImg、（列表頁才放的）標題，以及 #center 裡的其他區塊。
    // 一般頁、相簿頁、列表頁（目錄元件）、分類頁（選單目錄）、文章子頁都呼叫這裡；之後要補新區塊只改這裡，
    // 不會再發生某一種頁面漏掉（使用者 2026-12-18 決定，起因是長青列表頁改用目錄元件後少了標題圖）。
    // withTitleImage：一般文章詳細頁傳 false，它的標題圖是整個分類共用的，放進每篇會重複。
    // withSubTitle：一般頁與文章自己會加標題列，只有列表頁、分類頁要這裡補。
    internal static List<HtmlNode> PageTop(SiteLayoutScanner.LayoutPage page, string? alt,
        bool withTitleImage = true, bool withSubTitle = false)
    {
        var nodes = new List<HtmlNode>();
        if (withTitleImage && page.TitleImage != null)
            nodes.Add(HtmlNode.CreateNode(
                $"<div class=\"text-center mb-3\"><img class=\"img-fluid\" src=\"{HttpUtility.HtmlAttributeEncode(page.TitleImage.AbsoluteUri)}\" " +
                $"alt=\"{HttpUtility.HtmlAttributeEncode(alt ?? page.SubTitle ?? page.Title ?? "")}\"></div>"));
        if (withSubTitle && SiteContentImporter.PageTitleHtml(page.SubTitle) is { } title)
            nodes.Add(HtmlNode.CreateNode(title));
        if (page.CenterExtras != null)
            nodes.AddRange(page.CenterExtras.ChildNodes.Select(node => node.CloneNode(true)));
        return nodes;
    }

    internal static Uri? ReadLogo(HtmlDocument document, Uri pageUrl)
    {
        // 舊站沒設 Logo 時 img#hd_logo 的 src 是空的（988job 實測），要往下找，找不到就不匯入。
        foreach (var image in LogoImages.SelectMany(xpath =>
            document.DocumentNode.SelectNodes(xpath) ?? Enumerable.Empty<HtmlNode>()))
        {
            var src = HtmlEntity.DeEntitize(SiteCrawlHtml.ImageSource(image)).Trim();
            if (src.Length > 0 && Uri.TryCreate(pageUrl, src, out var url) && url.Scheme is "http" or "https")
                return new UriBuilder(url) { Fragment = "" }.Uri;
        }
        return null;
    }

    private static string? Text(HtmlNode node)
    {
        var text = Whitespace().Replace(HtmlEntity.DeEntitize(node.InnerText), " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
