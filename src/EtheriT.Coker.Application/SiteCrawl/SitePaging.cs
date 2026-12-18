using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

// 列表分頁的盡頭判斷（使用者 2026-12-17 決定）：舊站有些列表不管第幾頁都有「下一頁」，
// 例 晶夜 最新消息第 1 頁就是「目前無資料」，卻一路連到 Page=1000，掃描永遠停不下來。
// 這一頁是盡頭時，它的分頁連結就不再排進佇列：
// 1. 頁面顯示「目前無資料」（.nulldata、.mod_none 或整段文字就是這句）且讀不到列表項目。
// 2. 列表項目和同一個列表已掃過的某一頁完全相同（超過頁數一直回同一頁的舊站）。
// 偵測（SiteListDetector）與匯入（SiteLayoutScanner）兩個掃描器共用，一個掃描器一份實例。
internal sealed partial class SitePaging
{
    private const string PageParameter = "page";
    private const string EmptyMarker =
        "//*[contains(concat(' ',normalize-space(@class),' '),' nulldata ') or " +
        "contains(concat(' ',normalize-space(@class),' '),' mod_none ')]";
    private const string PaginationAncestor = "pagination";

    [GeneratedRegex(@"^\s*目前無資料\s*[!！。]?\s*$")]
    private static partial Regex EmptyText();

    private readonly Dictionary<string, HashSet<string>> listPages = new(StringComparer.Ordinal);

    // true＝這一頁的分頁連結不用再往下掃。
    internal bool IsDeadEnd(HtmlDocument document, Uri url, SiteArticleList? list)
    {
        if (list is not { Items.Count: > 0 }) return HasEmptyMarker(document);
        var signature = string.Join("\n", list.Items.Select(item => item.Key).Order(StringComparer.Ordinal));
        var key = SiteListDetector.ListKey(url);
        if (!listPages.TryGetValue(key, out var signatures))
        {
            signatures = new HashSet<string>(StringComparer.Ordinal);
            listPages[key] = signatures;
        }
        return !signatures.Add(signature);
    }

    // 分頁連結：網址帶 page 參數，而且是同一個列表（只差 page），或放在 .pagination 區塊裡
    // （晶夜第 1 頁網址是 au_id=22，分頁連結卻是 au_id=22&sub_id=22&Page=2，只能靠區塊判斷）。
    internal static bool IsPageLink(HtmlNode link, Uri from, Uri target)
    {
        var hasPage = target.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Any(item => Uri.UnescapeDataString(item.Split('=', 2)[0]).Equals(PageParameter, StringComparison.OrdinalIgnoreCase));
        if (!hasPage) return false;
        return SiteListDetector.ListKey(target) == SiteListDetector.ListKey(from)
            || link.Ancestors().Any(node => node.GetClasses().Contains(PaginationAncestor, StringComparer.OrdinalIgnoreCase));
    }

    private static bool HasEmptyMarker(HtmlDocument document)
    {
        var root = document.DocumentNode;
        if (root.SelectSingleNode(EmptyMarker) != null) return true;
        return root.Descendants().Any(node => node.NodeType == HtmlNodeType.Element && node.HasChildNodes
            && node.Name is not ("script" or "style")
            && node.ChildNodes.All(child => child.NodeType == HtmlNodeType.Text)
            && EmptyText().IsMatch(HtmlEntity.DeEntitize(node.InnerText)));
    }
}
