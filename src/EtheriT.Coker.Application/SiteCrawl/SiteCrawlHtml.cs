using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Processor;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

public sealed class SiteCrawlHtml(SiteCrawlHttp http, FileUploadAppService files)
{
    private const string UnsafeElements = ".//script|.//form|.//link|.//style|.//source|.//video|.//audio|.//embed|.//object|.//svg|.//base";
    private const string InlineClassPrefix = "crawl-s-";
    private const string PlaceholderPath = "/holder.js/";
    private static readonly Regex CssUrl = new("""url\(\s*(?<q>['"]?)(?<url>[^'")]*)\k<q>\s*\)""", RegexOptions.IgnoreCase);
    private static readonly Regex ImagePath = new(@"\.(png|jpe?g|gif|webp|svg|bmp|ico)$", RegexOptions.IgnoreCase);
    private static readonly Regex DefaultDocument = new(@"/(index|default)\.(asp|aspx|php|html?|jsp)$", RegexOptions.IgnoreCase);
    private const string PageParameter = "page";
    private const string VideoFrameClass = "YTmodal_frame";
    private const string VideoIcon =
        "<i class=\"fa-brands fa-youtube fs-1 position-absolute start-50 text-danger top-50 translate-middle\" aria-hidden=\"true\"></i>";
    private const string DefaultVideoImage = "/images/defaultImage/video.jpg";
    private static readonly Regex YouTubeId = new(@"(?:/embed/|/shorts/|[?&]v=|youtu\.be/)(?<id>[\w-]{11})", RegexOptions.IgnoreCase);
    private static readonly Regex YouTubeHost = new(@"(^|\.)(youtube\.com|youtube-nocookie\.com|youtu\.be)$", RegexOptions.IgnoreCase);
    private static readonly Regex EmojiImage = new(
        @"^(https?:)?//([\w.-]+\.)?(facebook\.com|fbcdn\.net)/images/emoji\.php/.*/(?<code>[0-9a-f]+(_[0-9a-f]+)*)\.png", RegexOptions.IgnoreCase);
    private static readonly Regex HeightProperty = new(@"(?<![\w-])height\s*:", RegexOptions.IgnoreCase);
    private static readonly Regex HeightValue = new(@"^\d+(\.\d+)?(px)?$", RegexOptions.IgnoreCase);
    // 行高 0 是舊站藏文字的寫法（例 #logo_link{font-size:0;line-height:0}），保留。
    private static readonly Regex LineHeightDeclaration = new(
        @"(?<![\w-])line-height\s*:(?!\s*0(?:px)?\s*(?:!important\s*)?(?:;|\}|$))[^;{}]*;?", RegexOptions.IgnoreCase);

    // 回傳該段 HTML 用到的 CSS：<style> 原樣保留；style 屬性會被淨化器擋掉，改成 class＋規則。
    internal async Task<string> CleanAsync(HtmlNode node, Uri pageUrl, SiteLayoutResult result, bool allowIframes,
        Func<Task> checkpoint, CancellationToken token)
    {
        var videos = TakeVideoLinks(node, pageUrl);
        ReplaceEmojiImages(node);
        var css = CollectCss(node);
        RemoveElements(node);
        await CleanElementsAsync(node, pageUrl, result, allowIframes, checkpoint, token);
        // data-* 在清理時會全部拿掉，所以清理完才換成系統的影片元件。
        foreach (var video in videos) ReplaceWithVideoFrame(video);
        // 最後一步才拿掉舊版 Bootstrap class（新版的已在 PrepareContent 補上），前面切簡述還要用舊名稱。
        SiteLegacyBootstrap.RemoveLegacy(node);
        return await RewriteCssUrlsAsync(css, pageUrl, result, checkpoint, token);
    }

    // 換成系統的「外嵌影片放大檢視」元件（.YTmodal_frame），前台 Frame.js 會補 YouTube 縮圖並開影片彈窗，後台編輯器也認得。
    // 舊站連結裡有圖片就沿用當預覽圖；沒有（例 drhsu-biotech 個人化益生菌，縮圖由舊站 JS 畫）就用預設圖，否則連結是 0×0 看不到。
    // Frame.js 一定要找得到 <img>，沒有會出錯。
    // 只換縮圖的位置，連結裡的標題、日期照舊站留著（例 nccam 影音頁：左邊縮圖、右邊 .menu_title 與日期）；連結本身改成 div，按鈕不能放在 <a> 裡。
    internal static void ReplaceWithVideoFrame(VideoLink item)
    {
        var (link, video, imageHolder) = item;
        var document = link.OwnerDocument;
        var frame = document.CreateElement("div");
        frame.AddClass(VideoFrameClass);
        frame.SetAttributeValue("data-link", VideoEmbedUrl(video));
        var title = link.GetAttributeValue("title", "").Trim();
        if (title.Length == 0) title = HtmlEntity.DeEntitize(link.InnerText).Trim();
        if (title.Length > 0) frame.SetAttributeValue("data-yt-title", title);

        var source = link.Descendants("img").FirstOrDefault();
        var image = source?.CloneNode(true) ?? document.CreateElement("img");
        if (string.IsNullOrWhiteSpace(image.GetAttributeValue("src", ""))) image.SetAttributeValue("src", DefaultVideoImage);
        image.AddClass("img-fluid");
        var button = document.CreateElement("button");
        button.SetAttributeValue("type", "button");
        // class 與播放圖示照編輯器的影片元件，沒有的話會露出瀏覽器預設的按鈕邊框與灰底。
        button.AddClass("p-0 border-0 position-relative");
        button.AppendChild(image);
        button.AppendChild(HtmlNode.CreateNode(VideoIcon));
        frame.AppendChild(button);
        if (source != null) source.ParentNode.ReplaceChild(frame, source);
        // 縮圖抓不到時 <img> 已在清理時拿掉，放回原本的位置。
        else (imageHolder ?? link).PrependChild(frame);

        link.Name = "div";
        // 舊站 .row-fluid 是滿版寬；.mediaItem 是 inline-block，不補會縮成內容寬、每列對不齊。
        if (link.HasClass("row-fluid")) link.AddClass("w-100");
        foreach (var name in new[] { "href", "target", "rel", "title" }) link.Attributes.Remove(name);
    }

    internal sealed record VideoLink(HtmlNode Link, Uri Video, HtmlNode? ImageHolder);

    // Frame.js 會在網址後面直接接「?&autoplay=1」，舊站網址自帶參數（例 ?autohide=1）會變成兩個「?」，所以只留影片 ID。
    private static string VideoEmbedUrl(Uri video) =>
        YouTubeId.Match(video.AbsoluteUri) is { Success: true } match
            ? $"https://www.youtube.com/embed/{match.Groups["id"].Value}"
            : video.AbsoluteUri;

    // 舊站影片頁（2026-12-08 一心育幼院 影音紀錄）：<a href="#window" link="https://www.youtube.com/embed/…">，由舊站 JS 開視窗。
    // YouTube 改用新站版面內建的影片彈窗；其他影片直接連過去。
    internal static List<VideoLink> TakeVideoLinks(HtmlNode node, Uri pageUrl)
    {
        var videos = new List<VideoLink>();
        foreach (var anchor in node.DescendantsAndSelf("a").Where(x => x.Attributes["link"] != null).ToArray())
        {
            var value = HtmlEntity.DeEntitize(anchor.GetAttributeValue("link", "")).Trim();
            anchor.Attributes.Remove("link");
            if (value.Length == 0 || !Uri.TryCreate(pageUrl, value, out var video) || video.Scheme is not ("http" or "https")) continue;
            if (YouTubeHost.IsMatch(video.IdnHost)) videos.Add(new(anchor, video, anchor.Descendants("img").FirstOrDefault()?.ParentNode));
            else anchor.SetAttributeValue("href", video.AbsoluteUri);
        }
        return videos;
    }

    private static string CollectCss(HtmlNode node)
    {
        var css = new StringBuilder();
        foreach (var style in node.SelectNodes(".//style") ?? Enumerable.Empty<HtmlNode>())
            css.AppendLine(StripLineHeights(style.InnerHtml.Replace("<!--", "").Replace("-->", "").Trim()));

        var inlineRules = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in node.DescendantsAndSelf().Where(x => x.NodeType == HtmlNodeType.Element))
        {
            var declarations = StripLineHeights(
                Regex.Replace(HtmlEntity.DeEntitize(element.GetAttributeValue("style", "")), "[{}<>]", "")).Trim();
            if (element.Name is "td" or "th" or "tr") declarations = UseMinHeight(element, declarations);
            if (declarations.Length == 0) continue;
            var name = InlineClassPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(declarations)))[..10].ToLowerInvariant();
            element.AddClass(name);
            inlineRules.TryAdd(name, declarations);
        }
        foreach (var (name, declarations) in inlineRules)
            css.AppendLine($".{name}{{{declarations}}}");
        return css.ToString();
    }

    // 匯入的文字行高統一 2rem（使用者 2026-12-14 要求，規則寫在 SiteGlobalCssImporter），舊站各處自訂的行高都拿掉，不然會蓋過統一的行高。
    internal static string StripLineHeights(string css) => LineHeightDeclaration.Replace(css, "");

    // 表格的高度原意是「至少這麼高」，但前台把表格改成 flex 後會變成固定高度，文字溢出重疊（使用者 2026-12-08 決定統一改成最小高度）。
    private static string UseMinHeight(HtmlNode cell, string declarations)
    {
        declarations = HeightProperty.Replace(declarations, "min-height:");
        var height = cell.GetAttributeValue("height", "").Trim();
        cell.Attributes.Remove("height");
        if (!HeightValue.IsMatch(height) || declarations.Contains("min-height:", StringComparison.Ordinal)) return declarations;
        var pixels = height.EndsWith("px", StringComparison.OrdinalIgnoreCase) ? height : height + "px";
        return declarations.Length == 0 ? $"min-height:{pixels};" : $"{declarations.TrimEnd(';', ' ')};min-height:{pixels};";
    }

    internal async Task<string> RewriteCssUrlsAsync(string css, Uri baseUrl, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        var output = new StringBuilder();
        var last = 0;
        foreach (Match match in CssUrl.Matches(css))
        {
            output.Append(css, last, match.Index - last);
            last = match.Index + match.Length;
            var value = match.Groups["url"].Value.Trim();
            var resolved = await ResolveCssUrlAsync(value, baseUrl, result, checkpoint, token);
            output.Append(resolved == null ? match.Value : $"url('{resolved}')");
        }
        output.Append(css, last, css.Length - last);
        return output.ToString().Trim();
    }

    // 同網域的圖片搬到新站；字型等其他檔案改成舊站完整網址，至少在舊站下線前還讀得到。
    private async Task<string?> ResolveCssUrlAsync(string value, Uri baseUrl, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        if (value.Length == 0 || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith('#') || !Uri.TryCreate(baseUrl, value, out var target)
            || target.Scheme is not ("http" or "https"))
            return null;
        if (SiteCrawlHttp.IsAllowed(target, baseUrl.IdnHost) && ImagePath.IsMatch(target.AbsolutePath))
            return await ImportImageAsync(target.AbsoluteUri, baseUrl, result, checkpoint, token) ?? target.AbsoluteUri;
        return target.AbsoluteUri;
    }

    private static void RemoveElements(HtmlNode node)
    {
        foreach (var child in node.SelectNodes(UnsafeElements) ?? Enumerable.Empty<HtmlNode>())
            child.Remove();
    }

    private async Task CleanElementsAsync(HtmlNode node, Uri pageUrl, SiteLayoutResult result, bool allowIframes,
        Func<Task> checkpoint, CancellationToken token)
    {
        foreach (var child in node.DescendantsAndSelf().Where(x => x.NodeType == HtmlNodeType.Element).ToArray())
        {
            if (child.Name == "iframe" && !(allowIframes && IsHttps(child, pageUrl)))
            {
                child.Remove();
                continue;
            }
            if (child.Name == "img")
            {
                var path = await ImportImageAsync(ImageSource(child), pageUrl, result, checkpoint, token);
                if (path == null) { child.Remove(); continue; }
                child.SetAttributeValue("src", path);
            }
            foreach (var attr in child.Attributes.ToArray())
                // 頁籤切換要的 data-bs-toggle／data-bs-target 留著（SiteLegacyBootstrap.ConvertTabs 補的）。
                if (attr.Name.StartsWith("on") || attr.Name.StartsWith("data-") && attr.Name is not ("data-bs-toggle" or "data-bs-target") ||
                    attr.Name is "style" or "srcset" or "background" or "poster" or "ping" ||
                    (attr.Name == "src" && child.Name is not ("img" or "iframe")))
                    child.Attributes.Remove(attr);
            await RewriteLinkAsync(child, pageUrl, result, checkpoint, token);
        }
    }

    // 從 Facebook 貼過來的表情圖（…/images/emoji.php/v9/f2/1/16/1f60d.png）不在舊站網域、搬不過來；
    // 檔名就是表情的 Unicode 編碼（多個用 _ 連接），換成表情文字（alt 常是空的，不能用）。
    // 外層 <span> 是給 16px 圖片用的固定尺寸／行高 0，換成文字後會和旁邊的字重疊，所以一併拿掉樣式；
    // ._7oe 是 Facebook 藏起來（字級 0）的同一個表情，不留以免重複。要在樣式收成 class 之前做。
    private static void ReplaceEmojiImages(HtmlNode node)
    {
        foreach (var image in node.Descendants("img").ToArray())
        {
            if (image.ParentNode is not { } parent || EmojiText(ImageSource(image)) is not { } emoji) continue;
            foreach (var copy in parent.ChildNodes.Where(child => child.HasClass("_7oe")).ToArray()) copy.Remove();
            parent.ReplaceChild(image.OwnerDocument.CreateTextNode(emoji), image);
            for (var holder = parent; holder != node && holder.Name == "span"
                && HtmlEntity.DeEntitize(holder.InnerText).Trim() == emoji; holder = holder.ParentNode)
            {
                holder.Attributes.Remove("style");
                holder.Attributes.Remove("class");
            }
        }
    }

    private static string? EmojiText(string src)
    {
        var match = EmojiImage.Match(src);
        if (!match.Success) return null;
        var text = new StringBuilder();
        foreach (var part in match.Groups["code"].Value.Split('_'))
        {
            if (!int.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code)
                || !Rune.IsValid(code)) return null;
            text.Append(new Rune(code).ToString());
        }
        return text.ToString();
    }

    private static bool IsHttps(HtmlNode iframe, Uri pageUrl) =>
        Uri.TryCreate(pageUrl, HtmlEntity.DeEntitize(iframe.GetAttributeValue("src", "")), out var src)
        && src.Scheme == "https";

    private async Task RewriteLinkAsync(HtmlNode node, Uri pageUrl, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        if (node.Attributes["href"] is not { } link) return;
        var value = HtmlEntity.DeEntitize(link.Value).Trim();
        if (node.Name == "a" && value.StartsWith('#')) return;
        if (node.Name == "a" && Uri.TryCreate(pageUrl, value, out var href) &&
            href.Scheme is "http" or "https" or "mailto" or "tel")
        {
            var route = FindRoute(result, href);
            link.Value = route
                ?? await ImportLinkedFileAsync(href, pageUrl, result, checkpoint, token)
                ?? href.AbsoluteUri;
            SetLinkTarget(node, href, isRoute: route != null);
        }
        else
            node.Attributes.Remove(link);
    }

    // 開啟方式（使用者 2026-12-08 決定）：新站頁面同頁開啟；外站、PDF 等檔案開新分頁；點圖放大（連到圖片檔）維持舊站設定。
    private static void SetLinkTarget(HtmlNode link, Uri href, bool isRoute)
    {
        if (isRoute || href.Scheme is not ("http" or "https")) link.Attributes.Remove("target");
        else if (!ImagePath.IsMatch(href.AbsolutePath)) link.SetAttributeValue("target", "_blank");
    }

    // 內文連到舊站的檔案：圖片（例 sf2 證書縮圖點開的 /upload/iso01.jpg）、PDF、Word 等附件都搬到新站，連結改指新站，
    // 舊站下線後才不會失效（使用者 2026-11-17 要求）。搬不動時保留舊站網址並記錯誤。
    private async Task<string?> ImportLinkedFileAsync(Uri href, Uri pageUrl, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        if (href.Scheme is not ("http" or "https") || !SiteCrawlHttp.IsAllowed(href, pageUrl.IdnHost)) return null;
        if (ImagePath.IsMatch(href.AbsolutePath))
            return await ImportImageAsync(href.AbsoluteUri, pageUrl, result, checkpoint, token);
        if (!SiteListDetector.IsFileLink(href)) return null;
        await checkpoint();
        var target = new UriBuilder(href) { Fragment = "" }.Uri;
        try
        {
            var file = await files.ImportCrawlFileAsync(target, pageUrl.IdnHost, http, token);
            result.OldUrls.File(target, file.Id);
            return file.Path;
        }
        catch (Exception ex) when (!token.IsCancellationRequested &&
            ex is HttpRequestException or InvalidOperationException or OperationCanceledException or ArgumentException)
        {
            // 只寫是哪一頁的哪個檔案，不寫舊站路徑（使用者 2026-11-18 要求）；
            // 404 是舊站本身的失效連結（例 superiorlink 型錄 PDF 已被刪除），講清楚不是匯入出錯。
            var source = result.ContentSource ?? SiteLayoutResult.SourceName(null, pageUrl, "頁面");
            var name = Uri.UnescapeDataString(target.Segments.LastOrDefault() ?? target.AbsolutePath);
            result.AddWarning(ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                ? $"{source}中的「{name}」在舊站中已無資料。"
                : $"{source}中的「{name}」無法從舊站下載，連結暫時指向舊站。{ex.Message}");
            return null;
        }
    }

    // 舊站購物商品頁的 QRcode（ecvip 主機的 /api/qrcode.ashx?code=舊站網址）：別的網域、內容是舊站網址，
    // 搬到新站也沒用，直接略過不記警告（2026-12-17 妙管家每個商品一則警告）。
    internal static bool IsQrCodeImage(Uri uri) =>
        uri.AbsolutePath.EndsWith("/qrcode.ashx", StringComparison.OrdinalIgnoreCase);

    // 下載同網域圖片並綁到文章等對象（例如列表上的文章圖片），失敗只記錯誤，不中斷匯入。
    internal async Task<bool> BindImageAsync(string url, Uri pageUrl, long sid, FileBindTypeEnum type,
        SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        await checkpoint();
        var uri = new Uri(url);
        if (IsQrCodeImage(uri)) return false;
        try
        {
            var file = await files.ImportCrawlImageFileAsync(uri, pageUrl.IdnHost, http, token);
            result.OldUrls.File(uri, file.Id);
            await files.BindCrawlImageAsync(file, sid, type);
            return true;
        }
        catch (Exception ex) when (!token.IsCancellationRequested &&
            ex is HttpRequestException or InvalidOperationException or OperationCanceledException or ArgumentException)
        {
            result.AddWarningAt(pageUrl, $"圖片 {uri.AbsolutePath} 匯入失敗。{ex.Message}");
            return false;
        }
    }

    // 舊站用預設圖（NO IMAGE）當封面的文章改用 cover；已有其他圖片（編輯自己上傳、上次匯入）就沿用，只拿掉預設圖。
    internal async Task<bool> ReplaceDefaultCoverAsync(string defaultUrl, string cover, Uri pageUrl, long sid, FileBindTypeEnum type,
        SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        var source = new Uri(defaultUrl);
        if (await files.HasOtherImageAsync(source, sid, type, token))
            return await files.UnbindCrawlImageAsync(source, sid, type, token);
        if (!await BindImageAsync(cover, pageUrl, sid, type, result, checkpoint, token)) return false;
        await files.UnbindCrawlImageAsync(source, sid, type, token);
        return true;
    }

    // 舊站 Logo 下載後設成網站資料的網站Logo；失敗只記錯誤，不中斷匯入。回傳 SiteLayoutResult.LogoStatus 的值。
    internal async Task<string?> ImportWebsiteLogoAsync(Uri url, Uri pageUrl, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        await checkpoint();
        try
        {
            var file = await files.ImportCrawlImageFileAsync(url, pageUrl.IdnHost, http, token);
            result.OldUrls.File(url, file.Id);
            return await files.SetCrawlWebsiteLogoAsync(file);
        }
        catch (Exception ex) when (!token.IsCancellationRequested &&
            ex is HttpRequestException or InvalidOperationException or OperationCanceledException or ArgumentException)
        {
            result.AddWarningAt(pageUrl, $"網站 Logo {Uri.UnescapeDataString(url.AbsolutePath)} 匯入失敗。{ex.Message}");
            return null;
        }
    }

    // 舊站網址 → 新站網址：先找選單，再找已匯入的文章／商品詳細頁。
    internal static string? FindRoute(SiteLayoutResult result, Uri target) =>
        FindMenuRoute(result, target) ?? FindDetailRoute(result, target);

    // 舊站詳細頁網址只靠 id（或只有 sub_id 的頁面）識別，au_id／sub_id 不同仍是同一篇（SiteArticleDetector.ArticleKey）。
    internal static string? FindDetailRoute(SiteLayoutResult result, Uri target) =>
        target.Scheme is "http" or "https" && DetailKey(target) is { } key ? result.DetailRoutes.GetValueOrDefault(key) : null;

    // 記下匯入後的文章／商品網址：/{OrgName}/{列表選單路徑}/article|product/{id}，和前台目錄元件產生的連結相同；
    // 找不到列表選單時文章用 /{OrgName}/article/{id}、商品用 /{OrgName}/search/product/{id}（前台搜尋結果用的寫法）。
    internal static void RegisterDetail(SiteLayoutResult result, Uri articleUrl, Uri? listUrl, bool isProduct, long id)
    {
        result.ClaimedRemovalTargets.Add((isProduct ? "Product" : "Article", id));
        var list = listUrl == null ? null : MatchMenu(result, listUrl);
        result.OldUrls.Detail(articleUrl, isProduct, id, list?.Id);
        if (DetailKey(articleUrl) is not { } key) return;
        var option = isProduct ? "product" : "article";
        var listRoute = listUrl == null ? null : FindMenuRoute(result, listUrl);
        var orgName = result.OrgName?.Trim('/');
        var root = string.IsNullOrEmpty(orgName) ? "" : "/" + orgName;
        result.DetailRoutes[key] = listRoute != null && !listRoute.EndsWith('/')
            ? $"{listRoute}/{option}/{id}"
            : isProduct ? $"{root}/search/product/{id}" : $"{root}/article/{id}";
    }

    internal static string? DetailKey(Uri url)
    {
        if (SiteArticleDetector.ArticleKey(url) is not { } key) return null;
        return SiteCrawlStateStore.NormalizeHost(url.IdnHost) + "|" + key;
    }

    // 先完全比對；對不到時再去掉分頁參數比對（列表第 2 頁也是同一個選單）。
    internal static string? FindMenuRoute(SiteLayoutResult result, Uri target)
    {
        if (target.Scheme is not ("http" or "https")) return null;
        var menu = MatchMenu(result, target);
        if (menu == null) return null;
        // 前台路由是 /{OrgName}/{RouterName}，少了 OrgName 會被當成站台名稱而 404（系統內既有頁面連結也都帶 OrgName）。
        var orgName = result.OrgName?.Trim('/');
        return string.IsNullOrEmpty(orgName) ? "/" + menu.RouterName : $"/{orgName}/{menu.RouterName}";
    }

    private static ImportedSiteMenu? MatchMenu(SiteLayoutResult result, Uri target) =>
        FindMenu(result, LinkKey(target, false), false) ?? FindMenu(result, LinkKey(target, true), true);

    private static ImportedSiteMenu? FindMenu(SiteLayoutResult result, string key, bool dropPage) =>
        result.ImportedMenus.FirstOrDefault(menu => menu.SourceUrl != null
            && LinkKey(new Uri(menu.SourceUrl), dropPage) == key);

    // 連結比對用的網址識別：同一頁在舊站常有不同寫法，都要對到同一個選單（使用者 2026-11-18 要求連到已匯入頁面的連結一律改成新站）。
    // 不分 http／https、有沒有 www、路徑大小寫（舊站是 IIS）、參數名稱大小寫與順序；結尾的 index／default 預設檔名視同目錄
    // （/tw/ 與 /tw/index.asp 是同一頁）；追蹤參數由 SiteLayoutScanner.Normalize 拿掉。
    internal static string LinkPath(Uri url) =>
        DefaultDocument.Replace(Uri.UnescapeDataString(url.AbsolutePath).ToLowerInvariant(), "/");

    private static string LinkKey(Uri uri, bool dropPage)
    {
        var normalized = SiteLayoutScanner.Normalize(uri);
        var host = SiteCrawlStateStore.NormalizeHost(normalized.IdnHost);
        var path = LinkPath(normalized);
        var query = normalized.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(item =>
            {
                var parts = item.Split('=', 2);
                var name = Uri.UnescapeDataString(parts[0]).ToLowerInvariant();
                return (Name: name, Item: parts.Length == 2 ? name + "=" + parts[1] : name);
            })
            .Where(item => !dropPage || item.Name != PageParameter)
            .OrderBy(item => item.Item, StringComparer.Ordinal)
            .Select(item => item.Item);
        return host + path + "?" + string.Join("&", query);
    }

    internal static string ImageSource(HtmlNode image)
    {
        // 舊站縮圖常是 src＝真圖、data-src＝holder.js 佔位，這時要用 src。
        var src = image.GetAttributeValue("data-src", "");
        if (src.Length > 0 && !src.Contains(PlaceholderPath.TrimStart('/'), StringComparison.OrdinalIgnoreCase)) return src;
        var candidates = image.GetAttributeValue("srcset", "");
        if (candidates.Length > 0 && !candidates.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var candidate = candidates.Split(',').Last().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (candidate.Length > 0) return candidate[0];
        }
        src = image.GetAttributeValue("src", "");
        if (src.Length > 0) return src;
        var style = HtmlEntity.DeEntitize(image.GetAttributeValue("style", ""));
        return Regex.Match(style, """background-image\s*:\s*url\(\s*['"]?(?<url>[^'")]+)""",
            RegexOptions.IgnoreCase).Groups["url"].Value.Trim();
    }

    // 前台允許的外站圖片（例 Gmail 表情圖、YouTube 縮圖）不下載，保留原網址；前台是 https，http 圖片會被擋，一律改 https。
    internal static string? KeepExternalImage(Uri uri, Uri pageUrl) =>
        !SiteCrawlHttp.IsAllowed(uri, pageUrl.IdnHost) && ExternalImagePolicy.IsAllowed(uri)
            ? new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri : null;

    internal async Task<string?> ImportImageAsync(string src, Uri baseUrl, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        await checkpoint();
        src = HtmlEntity.DeEntitize(src).Trim();
        if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return await files.ImportCrawlDataImageAsync(src, token);
            }
            catch (InvalidOperationException ex)
            {
                result.AddWarning($"{baseUrl.PathAndQuery} 的內嵌圖片匯入失敗。{ex.Message}");
                return null;
            }
        }
        if (!Uri.TryCreate(baseUrl, src, out var uri) || src.Length == 0)
            return null;
        // holder.js 佔位圖（例 data-src="holder.js/160x120"）不是真的圖片，舊站沒放圖時才會出現，直接略過。
        if (uri.AbsolutePath.Contains(PlaceholderPath, StringComparison.OrdinalIgnoreCase))
            return null;
        // 內文裡的商品 QRcode 一樣略過（圖片會被拿掉），不記警告（2026-12-17 重新匯入後這條路徑仍每個商品一則）。
        if (IsQrCodeImage(uri)) return null;
        if (KeepExternalImage(uri, baseUrl) is { } external) return external;
        try
        {
            var file = await files.ImportCrawlImageFileAsync(new UriBuilder(uri) { Fragment = "" }.Uri,
                baseUrl.IdnHost, http, token);
            result.OldUrls.File(uri, file.Id);
            return file.Path;
        }
        catch (Exception ex) when (!token.IsCancellationRequested &&
            ex is HttpRequestException or InvalidOperationException or OperationCanceledException or ArgumentException)
        {
            result.AddWarning($"圖片 {uri.AbsolutePath} 匯入失敗。{ex.Message}");
            return null;
        }
    }
}
