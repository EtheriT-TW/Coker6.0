using System;
using System.Collections.Generic;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 分類頁的 ItemList 結構化資料：列出伺服器端已產生的第一頁商品／文章網址，
    /// 讓搜尋引擎與 AI 知道這頁是清單、清單裡有哪些項目。只放網址、名稱與順序（Google 摘要式清單格式）。
    /// </summary>
    public static class ItemListRules
    {
        public const int MaximumItems = 30;

        public sealed record Entry(string Url, string Name);

        public static Dictionary<string, object?>? Build(string pageUrl, string? pageName, IEnumerable<(string Href, string Title)> items, Uri root)
        {
            var entries = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (href, title) in items)
            {
                if (string.IsNullOrWhiteSpace(href) || string.IsNullOrWhiteSpace(title)) continue;
                if (!Uri.TryCreate(root, href.Trim(), out var absolute)) continue;
                if (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps) continue;
                var url = absolute.AbsoluteUri;
                if (!seen.Add(url)) continue;
                entries.Add(new Entry(url, title.Trim()));
                if (entries.Count >= MaximumItems) break;
            }
            // 只有一項不算清單頁，不輸出。
            if (entries.Count < 2) return null;

            return new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "ItemList",
                ["@id"] = pageUrl + "#itemlist",
                ["name"] = string.IsNullOrWhiteSpace(pageName) ? null : pageName.Trim(),
                ["url"] = pageUrl,
                ["numberOfItems"] = entries.Count,
                ["itemListElement"] = entries.Select((entry, index) => new Dictionary<string, object?>
                {
                    ["@type"] = "ListItem",
                    ["position"] = index + 1,
                    ["url"] = entry.Url,
                    ["name"] = entry.Name
                }).ToList()
            };
        }
    }
}
