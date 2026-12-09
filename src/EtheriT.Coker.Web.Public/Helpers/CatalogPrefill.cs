using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Application.Shared.Processor;
using HtmlAgilityPack;
using System.Globalization;
using System.Net;
using System.Text;

namespace EtheriT.Coker.Web.Public.Helpers
{
    /// <summary>
    /// 分類頁商品／文章目錄的第一頁由伺服器先輸出，讓不執行 JS 的爬蟲與 AI 讀得到清單。
    /// 同一份資料以 JSON 交給前端 boot.js 直接渲染，首次載入不再呼叫 GetReleInfo。
    /// 排序、篩選、換頁、切換檢視仍由 JS 照原流程向 API 取資料。
    /// </summary>
    public sealed class CatalogPrefillItem
    {
        public string FrameId { get; set; } = string.Empty;
        public DirectoryReleInfoInputDto Option { get; set; } = new();
        public DirectoryReleInfoGetDto Result { get; set; } = new();
        public List<CatalogPrefillCard> Cards { get; set; } = new();
    }

    public sealed class CatalogPrefillCard
    {
        public string Href { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Image { get; set; }
        public string? PriceText { get; set; }
    }

    internal static class CatalogPrefill
    {
        private const int MaximumFrames = 2;
        private const int DefaultShowNum = 12;

        // 這些查詢參數代表使用者已選排序／篩選／分頁，交回 JS 依條件查詢。
        private static readonly string[] BlockingQueryKeys =
            { "sort", "name", "filter", "facet", "directoryType" };

        // 目錄上預設帶這些屬性時，前端查詢條件與預設第一頁不同，不預先輸出。
        private static readonly string[] BlockingAttributes =
        {
            "data-type", "data-facet", "data-search-sort-by", "data-search-text",
            "data-filtered", "data-product-name-filter", "data-directory-type-checked"
        };

        public static bool CanPrefill(IQueryCollection query)
        {
            if (query.TryGetValue("Page", out var page) &&
                !string.IsNullOrWhiteSpace(page) &&
                page.ToString().Trim() != "1")
            {
                return false;
            }

            return !BlockingQueryKeys.Any(query.ContainsKey);
        }

        public static List<(string FrameId, DirectoryReleInfoInputDto Option)> FindFrames(
            IHtmlProcessor htmlProcessor,
            long siteId,
            params string?[] htmlSources)
        {
            var output = new List<(string FrameId, DirectoryReleInfoInputDto Option)>();
            foreach (var html in htmlSources)
            {
                if (string.IsNullOrWhiteSpace(html) ||
                    html.IndexOf("catalog_frame", StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                var document = htmlProcessor.LoadHtml(html);
                var frames = document.DocumentNode.SelectNodes(
                    "//*[contains(concat(' ', normalize-space(@class), ' '), ' catalog_frame ')][@data-dirid][@id]");
                if (frames == null)
                {
                    continue;
                }

                foreach (var frame in frames)
                {
                    if (output.Count >= MaximumFrames)
                    {
                        return output;
                    }

                    var option = BuildOption(frame, siteId);
                    var frameId = frame.GetAttributeValue("id", string.Empty).Trim();
                    if (option == null ||
                        frameId.Length == 0 ||
                        output.Any(item => item.FrameId == frameId))
                    {
                        continue;
                    }

                    output.Add((frameId, option));
                }
            }

            return output;
        }

        private static DirectoryReleInfoInputDto? BuildOption(HtmlNode frame, long siteId)
        {
            var className = " " + frame.GetAttributeValue("class", string.Empty) + " ";
            if (className.Contains(" getlatlng ", StringComparison.Ordinal))
            {
                return null;
            }

            var source = frame.GetAttributeValue("data-content-source", string.Empty).Trim().ToLowerInvariant();
            if (source.Length > 0 && source != "directory")
            {
                return null;
            }

            if (BlockingAttributes.Any(name =>
                    !string.IsNullOrWhiteSpace(frame.GetAttributeValue(name, string.Empty)) &&
                    !(name == "data-search-sort-by" &&
                      frame.GetAttributeValue(name, string.Empty).Trim().Equals("default", StringComparison.OrdinalIgnoreCase))))
            {
                return null;
            }

            // 與 boot.js getDirIds 相同：逗號分隔，排除空值與 0。
            var ids = frame.GetAttributeValue("data-dirid", string.Empty)
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(value => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0)
                .Where(id => id > 0)
                .ToList();
            if (ids.Count == 0)
            {
                return null;
            }

            return new DirectoryReleInfoInputDto
            {
                Ids = ids,
                SiteId = siteId,
                Page = 1,
                ShowNum = ReadInt(frame, "data-shownum", DefaultShowNum),
                MaxLen = ReadInt(frame, "data-maxlen", 0),
                ContentSource = "directory"
            };
        }

        private static int ReadInt(HtmlNode frame, string name, int fallback)
        {
            var value = frame.GetAttributeValue(name, string.Empty).Trim();
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                ? number
                : fallback;
        }

        public static List<CatalogPrefillCard> BuildCards(DirectoryReleInfoGetDto result, string? fallbackOrgName)
        {
            var kind = result.ContentType == DirectoryTypeEnum.文章
                ? PublicUrlKind.Article
                : PublicUrlKind.Product;
            return (result.ReleInfos ?? new List<DirectoryReleInfoDto>())
                .Where(item => item.Id > 0 && !string.IsNullOrWhiteSpace(item.Title))
                .Select(item => new CatalogPrefillCard
                {
                    Href = "/" + PublicUrlRules.DetailPath(
                        string.IsNullOrWhiteSpace(item.OrgName) ? fallbackOrgName : item.OrgName,
                        kind,
                        item.Id),
                    Title = item.Title!.Trim(),
                    Image = string.IsNullOrWhiteSpace(item.MainImage) ||
                            item.MainImage.Contains("youtu", StringComparison.OrdinalIgnoreCase)
                        ? null
                        : item.MainImage,
                    // 只顯示後端已格式化的價格文字；會員價、時價等規則仍由 JS 渲染時處理。
                    PriceText = string.IsNullOrWhiteSpace(item.PriceDisplayText) ? null : item.PriceDisplayText.Trim()
                })
                .ToList();
        }

        /// <summary>
        /// 在已清洗、已驗證的輸出 HTML 中，把清單插入對應目錄的 .catalog 內（作為 .templatecontent 的兄弟節點，
        /// boot.js 初始化時會依原邏輯清掉），並標記 data-prefill-key。以字串插入，不重新序列化整頁。
        /// </summary>
        public static string Inject(string html, IReadOnlyCollection<CatalogPrefillItem>? items)
        {
            if (string.IsNullOrEmpty(html) || items == null || items.Count == 0)
            {
                return html;
            }

            var document = new HtmlDocument();
            document.LoadHtml(html);
            var inserts = new List<(int Index, string Text)>();
            foreach (var item in items)
            {
                var frame = document.DocumentNode
                    .SelectNodes($"//*[@id='{item.FrameId.Replace("'", string.Empty)}']")?
                    .FirstOrDefault(node => (" " + node.GetAttributeValue("class", string.Empty) + " ")
                        .Contains(" catalog_frame ", StringComparison.Ordinal));
                var catalog = frame?.SelectSingleNode(
                    ".//*[contains(concat(' ', normalize-space(@class), ' '), ' catalog ')]");
                if (frame == null || catalog == null || catalog.InnerStartIndex <= 0)
                {
                    continue;
                }

                // "<div" 之後插入屬性。
                inserts.Add((frame.OuterStartIndex + 1 + frame.OriginalName.Length,
                    $" data-prefill-key=\"{WebUtility.HtmlEncode(item.FrameId)}\""));
                inserts.Add((catalog.InnerStartIndex, BuildCardsHtml(item.Cards)));
            }

            if (inserts.Count == 0)
            {
                return html;
            }

            var builder = new StringBuilder(html);
            foreach (var insert in inserts.OrderByDescending(entry => entry.Index))
            {
                builder.Insert(insert.Index, insert.Text);
            }

            return builder.ToString();
        }

        private static string BuildCardsHtml(IEnumerable<CatalogPrefillCard> cards)
        {
            var builder = new StringBuilder();
            foreach (var card in cards)
            {
                var title = WebUtility.HtmlEncode(card.Title);
                builder.Append("<div class=\"col p-2 coker-catalog-prefill-item\"><a href=\"")
                    .Append(WebUtility.HtmlEncode(card.Href))
                    .Append("\" title=\"").Append(title).Append("\" class=\"text-black d-block\">");
                if (!string.IsNullOrWhiteSpace(card.Image))
                {
                    builder.Append("<img src=\"").Append(WebUtility.HtmlEncode(card.Image))
                        .Append("\" alt=\"").Append(title)
                        .Append("\" loading=\"lazy\" class=\"img-fluid\">");
                }

                builder.Append("<span class=\"d-block title\">").Append(title).Append("</span></a>");
                if (!string.IsNullOrWhiteSpace(card.PriceText))
                {
                    builder.Append("<span class=\"d-block sale-price\">")
                        .Append(WebUtility.HtmlEncode(card.PriceText)).Append("</span>");
                }

                builder.Append("</div>");
            }

            return builder.ToString();
        }
    }
}
