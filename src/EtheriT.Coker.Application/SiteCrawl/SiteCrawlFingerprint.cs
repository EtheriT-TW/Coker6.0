using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

public static class SiteCrawlFingerprint
{
    // 清理規則變更時調整版本，讓已有對照的來源內容重新比對一次。
    // 2：表格高度、連結開啟方式、影片彈窗、表情圖。3：切換鈕、表情外層樣式、直排照片套相簿、照片名稱。4：標題圖、預設封面改用內文照片。5：沒套樣板的文章補標題列。
    // 6：影片改用 YTmodal_frame。7：拿掉舊站行高（統一 2rem）。
    // 8：一般頁面放上舊站標題圖（#titleImg）、頁尾補滿版。9：#center 裡 #cont 外的區塊一律匯入、舊版 Bootstrap class 換新。10：影片保留舊站的標題與日期。11：影片按鈕樣式、前台允許的外站圖片保留原網址。
    private const int RuleVersion = 11;
    // 3：目錄前的介紹包 container。4：移除切換鈕與載入圖。5：影片改用 YTmodal_frame。6：拿掉舊站行高。7：列表頁補標題圖、標題與 #center 其他區塊。8：影片保留舊站的標題與日期。9：影片按鈕樣式、前台允許的外站圖片保留原網址。
    private const int ListRuleVersion = 9;

    public static string ComputeSource(HtmlNode? content, string? title, DateTime? listDate = null,
        string? description = null, string? imageUrl = null)
    {
        var prepared = content == null ? null : SiteContentImporter.PrepareContent(content);
        RemoveVolatileMarkup(prepared);
        return Digest(new { RuleVersion, Html = Compact(prepared?.OuterHtml), Title = title?.Trim(),
            ListDate = listDate, Description = description?.Trim(), ImageUrl = imageUrl?.Trim() });
    }

    // 判斷不同 id 的文章內容是否相同：只看讀者看得到的文字、連結、嵌入內容（地圖、影片）與圖片張數。
    // 不比 HTML：舊站用 JS 載入的區塊每篇帶不同流水號（例 id="cockerObjmenu-85986"），圖片每次上傳也都換檔名。
    // 沒有文字的（例 純照片）回傳 null，不比對。
    public static string? ComputeContent(HtmlNode content, string title)
    {
        title = Compact(title)!;
        var text = new StringBuilder();
        var links = new List<string>();
        var images = 0;
        foreach (var node in SiteContentImporter.PrepareContent(content).DescendantsAndSelf())
        {
            if (node.NodeType == HtmlNodeType.Text && node.ParentNode?.Name is not ("script" or "style"))
                text.Append(node.InnerText);
            else if (node.Name == "img") images++;
            else if (node.Name is "a" or "iframe" or "video" or "source" or "embed" or "object")
            {
                var link = HtmlEntity.DeEntitize(node.GetAttributeValue(node.Name switch { "a" => "href", "object" => "data", _ => "src" }, "")).Trim();
                // 頁內錨點與輪播按鈕指到的也是流水號。
                if (link.Length > 0 && link[0] != '#') links.Add(link);
            }
        }
        var visible = Compact(HtmlEntity.DeEntitize(text.ToString()))!;
        var body = title.Length == 0 ? visible : visible.Replace(title, "", StringComparison.Ordinal);
        return body.Length == 0 ? null : Digest(new { Title = title, Text = visible, Links = links, Images = images });
    }

    // 一般選單頁的組頁規則變更時調整版本，不影響文章與商品。2：沒套樣板的頁面包 container。3：頁尾移到 container 外。
    private const int PageRuleVersion = 3;

    public static string ComputePageSource(HtmlNode? content, string? title) =>
        Digest(new { PageRuleVersion, Source = ComputeSource(content, title) });

    // 目錄項目由文章、商品或子選單分別更新。列表頁只搬目錄前的介紹，避免載入順序或分頁狀態影響指紋。
    public static string ComputeListSource(HtmlNode? content, string? title, string directoryKind, out HtmlNode? intro)
    {
        intro = content == null ? null : SiteImportTemplates.ExtractListIntro(content);
        var prepared = intro?.CloneNode(true);
        RemoveVolatileMarkup(prepared);
        return Digest(new { ListRuleVersion, DirectoryKind = directoryKind, Html = Compact(prepared?.InnerHtml),
            Title = title?.Trim() });
    }

    private static void RemoveVolatileMarkup(HtmlNode? node)
    {
        if (node == null) return;
        foreach (var child in node.Descendants().ToArray())
        {
            // JS 產生的搜尋 token 每次載入都不同，也不會成為新站表單的內容。
            if (child.NodeType == HtmlNodeType.Comment || child.Name == "input"
                && child.GetAttributeValue("type", "").Equals("hidden", StringComparison.OrdinalIgnoreCase)
                && child.GetAttributeValue("name", "").Equals("token", StringComparison.OrdinalIgnoreCase))
                child.Remove();
        }
    }

    public static string ComputeWritten(string? html, string? css) => Digest(new { Html = html, Css = css });

    private static string? Compact(string? value) =>
        value == null ? null : string.Concat(value.Where(character => !char.IsWhiteSpace(character)));

    private static string Digest<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value))).ToLowerInvariant();
}

internal sealed record SiteCrawlWritten(string? Hash, string? Title, SiteCrawlFields? Fields = null, string? DraftHash = null);
