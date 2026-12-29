using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using Ganss.Xss;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.Shared.Announcement;

/// <summary>清理後的公告內容；ImageErrors 有值時不可存檔，內容是給使用者看的說明。</summary>
public sealed record AnnouncementHtmlResult(string Content, IReadOnlyList<string> ImageErrors);

/// <summary>
/// 公告富文字存檔前的清理：script、onXXX 事件、javascript: 連結一律在這裡拿掉，資料庫只存乾淨內容。
/// 允許 &lt;style&gt; 的前提是後台用 iframe 顯示公告（Web.MVC Views/Announcement/Detail.cshtml），
/// CSS 才不會影響後台畫面；不可把內容直接輸出在頁面上。
/// </summary>
public static partial class AnnouncementHtml
{
    private const double RootFontSize = 16;
    private const int MaxImageErrors = 5;

    private static readonly CssRuleType[] ExtraAtRules =
    [
        CssRuleType.Media, CssRuleType.Supports, CssRuleType.Keyframes, CssRuleType.Keyframe
    ];

    // HtmlSanitizer 預設清單沒有、但排版常用的屬性
    private static readonly string[] ExtraCssProperties =
    [
        "inset", "aspect-ratio", "place-items", "place-content", "place-self", "justify-items", "justify-self",
        "margin-inline", "margin-inline-start", "margin-inline-end", "margin-block", "margin-block-start", "margin-block-end",
        "padding-inline", "padding-inline-start", "padding-inline-end", "padding-block", "padding-block-start", "padding-block-end",
        "backdrop-filter", "text-wrap", "accent-color"
    ];

    // 這些屬性是連結，不是圖片
    private static readonly string[] LinkAttributes = ["href", "action", "cite", "longdesc"];

    public static AnnouncementHtmlResult Sanitize(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return new AnnouncementHtmlResult(string.Empty, []);

        // 從 Platform 或後台畫面複製的圖片會帶網域，換回相對網址
        var source = AbsoluteImagePattern().Replace(html, "${path}");

        var errors = new List<string>();
        // 文件沒有保證實例可多執行緒共用，每次存檔建一個（成本很低）
        var content = CreateSanitizer(errors).Sanitize(source).Trim();
        content = MarkupPattern().Replace(content, match => ConvertFontSizes(match.Value));
        return new AnnouncementHtmlResult(content, errors.Distinct().Take(MaxImageErrors).ToList());
    }

    /// <summary>編輯器清空後仍會留下 &lt;p&gt;&lt;br&gt;&lt;/p&gt;，要拿掉標籤再判斷有沒有字或圖片；style 裡的 CSS 不算。</summary>
    public static bool HasVisibleContent(string html)
    {
        if (html.Contains("<img", StringComparison.OrdinalIgnoreCase)) return true;
        var text = WebUtility.HtmlDecode(TagPattern().Replace(StylePattern().Replace(html, string.Empty), string.Empty));
        return !string.IsNullOrWhiteSpace(text);
    }

    private static HtmlSanitizer CreateSanitizer(List<string> errors)
    {
        var sanitizer = new HtmlSanitizer();
        // class、id 與 <style> 供公告自訂排版；@import、@font-face 不在允許清單，不會載入外部樣式
        sanitizer.AllowedAttributes.Add("class");
        sanitizer.AllowedAttributes.Add("id");
        sanitizer.AllowedTags.Add("style");
        sanitizer.AllowCssCustomProperties = true;
        foreach (var rule in ExtraAtRules)
            sanitizer.AllowedAtRules.Add(rule);
        foreach (var property in ExtraCssProperties)
            sanitizer.AllowedCssProperties.Add(property);

        // 圖片白名單：只接受已上傳的公告圖片，其他來源不默默移除，要告訴使用者怎麼改
        sanitizer.FilterUrl += (_, args) =>
        {
            if (LinkAttributes.Any(name => args.Tag.GetAttribute(name) == args.OriginalUrl)) return;
            if (ImagePathPattern().IsMatch(args.OriginalUrl)) return;

            errors.Add(DescribeImage(args.Tag, args.OriginalUrl));
            args.SanitizedUrl = null;
        };
        return sanitizer;
    }

    private static string DescribeImage(IElement element, string url)
    {
        var position = element.LocalName == "img"
            ? $"第 {(element.Owner?.QuerySelectorAll("img").Index(element) ?? 0) + 1} 張圖片"
            : "CSS 裡的圖片";
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return $"{position}是不支援的內嵌格式，請改用 JPG、PNG、GIF、WebP 或 AVIF。";

        var shortUrl = url.Length > 80 ? url[..80] + "…" : url;
        return $"{position}不是上傳的圖片（{shortUrl}），請用工具列的圖片按鈕上傳。";
    }

    /// <summary>文字大小統一用 rem，畫面大小不變（1rem = 16px）。</summary>
    private static string ConvertFontSizes(string markup) =>
        FontSizePattern().Replace(markup, match =>
        {
            var size = double.Parse(match.Groups["size"].Value, CultureInfo.InvariantCulture);
            var pixels = match.Groups["unit"].Value.Equals("pt", StringComparison.OrdinalIgnoreCase) ? size * 4 / 3 : size;
            return match.Groups["name"].Value
                + Math.Round(pixels / RootFontSize, 4).ToString(CultureInfo.InvariantCulture) + "rem";
        });

    [GeneratedRegex(@"https?://[^/\s""'()<>]+(?<path>" + AnnouncementFiles.RequestPath + "/)", RegexOptions.IgnoreCase)]
    private static partial Regex AbsoluteImagePattern();

    [GeneratedRegex("^" + AnnouncementFiles.RequestPath + @"/[0-9a-f]{32}\.(jpg|png|gif|webp|avif)$")]
    private static partial Regex ImagePathPattern();

    [GeneratedRegex("<style[^>]*>.*?</style>|<[^>]+>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex MarkupPattern();

    [GeneratedRegex(@"(?<name>font-size\s*:\s*)(?<size>\d*\.?\d+)(?<unit>px|pt)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FontSizePattern();

    [GeneratedRegex("<style[^>]*>.*?</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex StylePattern();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();
}
