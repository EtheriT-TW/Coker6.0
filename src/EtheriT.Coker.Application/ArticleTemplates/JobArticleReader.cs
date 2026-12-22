using System.Net;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.ArticleTemplates;

// 舊站職缺文章（網站匯入，沒有欄位資料）→「職缺詳情」樣板欄位。
// 只認固定小標題的格式（職缺介紹／職務說明／工作時間／福利制度／聯絡資訊），對不上就回傳 null，文章不套用。
internal static class JobArticleReader
{
    public const string TemplateKey = "job-detail";
    private const string ContactHeading = "聯絡資訊";
    private const string CallButtonText = "按我打電話";

    private static readonly Dictionary<string, string> Headings = new(StringComparer.Ordinal)
    {
        ["職缺介紹"] = "content.overview",
        ["職務說明"] = "content.duties",
        ["工作時間"] = "content.hours",
        ["福利制度"] = "content.benefits",
        [ContactHeading] = ContactHeading
    };

    private static readonly Regex LineBreak = new(@"<br\s*/?>|</?(?:div|p|li|tr|h\d)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Tag = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Image = new(@"<img\b[^>]*?\ssrc=""(/upload/[^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MapAddress = new(@"maps\?[^""]*?\bq=([^&""<]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Phone = new(@"^0\d[\d-]{6,}", RegexOptions.Compiled);
    private static readonly Regex Address = new(
        @"^(?:(?<note>(?:上班|面試|工作|應徵)地點)[:：])?\s*(?<address>(?:\S{2}[市縣])?(?<area>[^\d\s市縣]{1,6}?區).*?)(?:[(（](?<extra>[^)）]+)[)）])?$",
        RegexOptions.Compiled);
    private static readonly Regex Pay = new(@"(?:[日時月]薪|薪資?|日領)(?:面議|\d)[^.。(（/\n]*", RegexOptions.Compiled);

    // html 是已解碼的草稿內容。
    public static Dictionary<string, List<string>>? Read(string? title, string html)
    {
        var sections = ReadSections(html);
        if (string.IsNullOrWhiteSpace(title) || Headings.Values.Any(key => !sections.ContainsKey(key))) return null;

        var fields = Headings.Values.Where(key => key != ContactHeading)
            .ToDictionary(key => key, key => new List<string> { string.Join("\n", sections[key]) }, StringComparer.Ordinal);
        fields["pageTitle"] = [title.Trim()];
        // 寫了兩種以上薪資（早晚班、全日半日）時無法挑一個當主薪資，只留在職務說明。
        var pays = Pay.Matches(fields["content.duties"][0]);
        if (pays.Count == 1) fields["hero.pay"] = [pays[0].Value.Trim()];
        if (Image.Match(html) is { Success: true } image) fields["hero.image"] = [WebUtility.HtmlDecode(image.Groups[1].Value)];
        ReadContact(sections[ContactHeading], html, fields);
        return fields;
    }

    private static Dictionary<string, List<string>> ReadSections(string html)
    {
        var sections = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (var raw in Tag.Replace(LineBreak.Replace(html, "\n"), "").Split('\n'))
        {
            var line = Spaces.Replace(WebUtility.HtmlDecode(raw), " ").Trim();
            if (Headings.TryGetValue(line, out var key))
                sections[key] = current = [];
            else if (line.Length > 0 && !line.Contains(CallButtonText, StringComparison.Ordinal))
                current?.Add(line);
        }
        return sections;
    }

    private static void ReadContact(List<string> lines, string html, Dictionary<string, List<string>> fields)
    {
        var phones = lines.Where(line => Phone.IsMatch(line)).Distinct().ToList();
        var others = lines.Where(line => !Phone.IsMatch(line)).ToList();
        fields["contact.phones"] = phones;

        // 地址固定在最後一行；舊站有些頁面標籤壞掉讀不到，改用地圖的地址。
        var match = others.Count > 0 ? Address.Match(others[^1]) : Match.Empty;
        if (match.Success)
            others.RemoveAt(others.Count - 1);
        else if (MapAddress.Match(html) is { Success: true } map)
            match = Address.Match(WebUtility.HtmlDecode(map.Groups[1].Value).Trim());
        if (match.Success)
        {
            fields["contact.address"] = [match.Groups["address"].Value.Trim()];
            fields["hero.area"] = [match.Groups["area"].Value];
            var notes = new[] { match.Groups["note"].Value, match.Groups["extra"].Value }.Where(note => note.Length > 0);
            fields["contact.addressNote"] = [string.Join("、", notes)];
        }

        // 第一行不是「意者…」就是公司或店家名稱。
        if (others.Count > 0 && !others[0].StartsWith("意者", StringComparison.Ordinal))
        {
            fields["contact.company"] = [others[0]];
            others.RemoveAt(0);
        }
        fields["contact.intro"] = [string.Join("\n", others)];
    }
}
