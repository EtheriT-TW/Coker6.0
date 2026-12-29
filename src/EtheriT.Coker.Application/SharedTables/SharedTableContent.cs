using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using HtmlAgilityPack;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.SharedTables;

/// <summary>「我的表格」在頁面內容裡的標記、內容檢查與純文字。</summary>
public static class SharedTableContent
{
    public const string KeyAttribute = "data-coker-table";
    private const string RootClass = "coker-table";

    // 資料庫裡的頁面內容是編碼過的，引號會是 &quot;。
    private static readonly Regex KeyPattern = new(
        KeyAttribute + @"\s*=\s*(?:&quot;|&\#39;|[""'])?([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // 變數會直接寫進前台的 <style>，只接受編輯視窗會產生的顏色、數字、單位與單字。
    private static readonly Regex StylePattern = new(@"^(--ct-[a-z0-9-]{1,20})\s*:\s*([#a-z0-9.%\s-]{1,60})$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<Guid> Keys(params string?[] contents) => contents
        .Where(content => !string.IsNullOrEmpty(content))
        .SelectMany(content => KeyPattern.Matches(content!))
        .Select(match => Guid.Parse(match.Groups[1].Value))
        .Distinct().Order().ToList();

    public static string CleanStyle(string? css) => string.Concat((css ?? "").Split(';')
        .Select(item => StylePattern.Match(item.Trim()))
        .Where(match => match.Success)
        .Select(match => $"{match.Groups[1].Value.ToLowerInvariant()}:{match.Groups[2].Value.Trim()};"));

    /// <summary>只收一個表格元件；不是表格時回傳 null。</summary>
    public static string? CleanHtml(IHtmlProcessor processor, string? html)
    {
        var document = processor.LoadHtml(html ?? "");
        var root = document.DocumentNode.Descendants("div").FirstOrDefault(node => node.HasClass(RootClass));
        if (root?.Element("table")?.Descendants("tr").Any() != true) return null;
        foreach (var name in new[] { "id", "style", KeyAttribute }) root.Attributes.Remove(name);
        // 表格裡不能再放別的共用表格，避免互相引用。
        foreach (var node in root.Descendants().Where(node => node.Attributes.Contains(KeyAttribute)).ToList()) node.Remove();
        return root.OuterHtml;
    }

    public static void Inject(HtmlDocument document, IReadOnlyDictionary<Guid, string> tables)
    {
        foreach (var node in document.DocumentNode.Descendants().Where(node => node.Attributes.Contains(KeyAttribute)).ToList())
        {
            if (Guid.TryParse(node.GetAttributeValue(KeyAttribute, ""), out var key) && tables.TryGetValue(key, out var markup))
                node.InnerHtml = markup;
            // 還沒發布、已刪除或不是這個網站的表格，前台不留空白區塊。
            else node.Remove();
        }
    }

    /// <summary>站內搜尋用的頁面文字：補上引用的表格文字。</summary>
    public static async Task<string> WithTableTextAsync(
        CokerDbContext db, IHtmlProcessor processor, long websiteId, string? pageHtml, string pageText)
    {
        var keys = Keys(pageHtml);
        if (keys.Count == 0) return pageText;
        var tables = await db.SharedTables.AsNoTracking()
            .Where(table => table.FK_WebsiteId == websiteId && !table.IsDeleted && table.PublishedTime != null && keys.Contains(table.Key))
            .OrderBy(table => table.Id).Select(table => table.Html).ToListAsync();
        return string.Join(" ", tables.Select(html => TextOf(processor, html)).Prepend(pageText)
            .Where(text => !string.IsNullOrWhiteSpace(text)));
    }

    internal static string TextOf(IHtmlProcessor processor, string? storedHtml)
    {
        var document = processor.LoadHtml(WebUtility.HtmlDecode(storedHtml ?? ""));
        foreach (var node in document.DocumentNode.Descendants()
            .Where(node => node.Name is "head" or "script" or "style" or "title" or "meta" or "link").ToList()) node.Remove();
        // 每一格之間要有空白，否則「台北」「100」會連成一個詞。
        foreach (var cell in document.DocumentNode.Descendants()
            .Where(node => node.Name is "td" or "th" or "caption").ToList())
            cell.AppendChild(document.CreateTextNode(" "));
        return WebUtility.HtmlDecode(processor.text(document.DocumentNode.OuterHtml))
            .Replace("\u200B", "").Replace("\uFEFF", "").Trim();
    }
}
