using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType.Processor;
using EtheriT.Coker.Application.Shared.Dto.Processor;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.SharedTables;

/// <summary>前台輸出時，讀取頁面引用的已發布表格。</summary>
public sealed class SharedTableReader(CokerDbContext db, StringHandler strings, IHtmlSanitizeService sanitizer)
{
    // 頁面產物會存檔共用，nonce 每次請求都不同，輸出前才換上。
    public const string StyleSlot = "<style nonce=\"coker-shared-table\">";

    public async Task<IReadOnlyDictionary<Guid, string>> GetPublishedAsync(long websiteId, IReadOnlyList<Guid> keys)
    {
        var result = new Dictionary<Guid, string>();
        if (websiteId <= 0 || keys.Count == 0) return result;
        var tables = await db.SharedTables.AsNoTracking()
            .Where(table => table.FK_WebsiteId == websiteId && !table.IsDeleted && table.PublishedTime != null && keys.Contains(table.Key))
            .Select(table => new { table.Id, table.Key, table.Html, table.Css }).ToListAsync();
        foreach (var table in tables)
        {
            var verified = await sanitizer.EnsurePublicContentAsync(new HtmlSanitizeInput
            {
                WebsiteId = websiteId,
                SourceType = HtmlSanitizeSourceType.我的表格,
                SourceId = table.Id,
                ContentKey = "Published",
                SanitizePolicy = "PublicHtml",
                Html = strings.HtmlDecode(table.Html),
                Css = ""
            });
            var css = SharedTableContent.CleanStyle(table.Css);
            var style = css.Length == 0 ? ""
                : $"{StyleSlot}[{SharedTableContent.KeyAttribute}=\"{table.Key:D}\"]>.coker-table{{{css}}}</style>";
            result[table.Key] = style + (verified.PublishedHtml ?? verified.Html);
        }
        return result;
    }
}
