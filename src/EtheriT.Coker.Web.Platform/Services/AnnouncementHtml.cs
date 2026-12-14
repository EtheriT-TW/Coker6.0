using System.Net;
using System.Text.RegularExpressions;
using Ganss.Xss;

namespace EtheriT.Coker.Web.Platform.Services;

/// <summary>
/// 公告富文字存檔前的清理。後台會直接把內容當 HTML 顯示，
/// 所以 script、onXXX 事件、javascript: 連結一律在這裡拿掉，資料庫只存乾淨內容。
/// </summary>
public static partial class AnnouncementHtml
{
    // 文件沒有保證實例可多執行緒共用，每次存檔建一個（成本很低）
    public static string Sanitize(string? html) =>
        string.IsNullOrWhiteSpace(html) ? string.Empty : CreateSanitizer().Sanitize(html).Trim();

    /// <summary>編輯器清空後仍會留下 &lt;p&gt;&lt;br&gt;&lt;/p&gt;，要拿掉標籤再判斷有沒有字。</summary>
    public static bool HasVisibleContent(string html)
    {
        var text = WebUtility.HtmlDecode(TagPattern().Replace(html, string.Empty));
        return !string.IsNullOrWhiteSpace(text);
    }

    private static HtmlSanitizer CreateSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        // 不開放圖片；貼上的 base64 圖會讓資料過大，一律拿掉
        sanitizer.AllowedTags.Remove("img");
        // 公告改成直接寫 HTML，允許 class 套用後台既有的 Bootstrap 樣式。
        // <style> 會影響整個後台頁面，HtmlSanitizer 預設就不允許，這裡維持不開放
        sanitizer.AllowedAttributes.Add("class");
        return sanitizer;
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();
}
