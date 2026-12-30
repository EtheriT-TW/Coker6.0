using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace EtheriT.Coker.Web.Public.Helpers;

/// <summary>
/// 編輯器裡手動輸入、沒有開頭斜線或協定的連結（例如 Medicalinfo、www.xxx.org.tw、07-3468299）。
/// 瀏覽器會把它接在目前網址後面，在文章、商品等較深的頁面就變成 404。
/// 輸出時依內容補成 /{org}/頁面、https://網域、tel:電話、mailto:信箱；資料庫內容不變。
/// </summary>
internal static class BareLinkHtml
{
    private static readonly Regex Scheme = new(@"^[a-z][a-z0-9+.\-]*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Phone = new(@"^\+?[\d\-\s()#]{6,}$", RegexOptions.CultureInvariant);
    private static readonly Regex Email = new(@"^[^@\s/]+@[^@\s/]+\.[a-z]{2,}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Domain = new(@"^(?:[a-z0-9](?:[a-z0-9\-]*[a-z0-9])?\.)+[a-z]{2,}(?::\d+)?(?:[/?#].*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Route = new(@"^[\p{L}\p{N}_\-]+(?:[/?#].*)?$", RegexOptions.CultureInvariant);

    public static void Prepare(HtmlNode root, string? orgName)
    {
        foreach (var anchor in root.Descendants("a"))
        {
            var attribute = anchor.Attributes["href"];
            if (attribute == null) continue;
            var fixedHref = Fix(System.Net.WebUtility.HtmlDecode(attribute.Value), orgName);
            if (fixedHref != null) anchor.SetAttributeValue("href", fixedHref);
        }
    }

    /// <summary>需要修正時回傳新網址，否則 null。</summary>
    public static string? Fix(string? href, string? orgName)
    {
        var value = (href ?? "").Trim();
        if (value.Length == 0 || value[0] is '/' or '#' or '?' or '.' or '{' || Scheme.IsMatch(value)) return null;
        if (Email.IsMatch(value)) return "mailto:" + value;
        if (Phone.IsMatch(value) && value.Count(char.IsDigit) >= 6)
            return "tel:" + new string(value.Where(c => char.IsDigit(c) || c == '+' || c == '#').ToArray());
        if (Domain.IsMatch(value)) return "https://" + value;
        var org = (orgName ?? "").Trim('/');
        if (org.Length > 0 && Route.IsMatch(value)) return $"/{org}/{value}";
        return null;
    }
}
