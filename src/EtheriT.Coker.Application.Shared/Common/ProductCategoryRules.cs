using System;
using System.Collections.Generic;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 商品頁麵包屑的分類層。商品網址統一為 /{org}/search/product/{id}，網址本身不帶分類，
    /// 這裡從「哪些分類頁的商品目錄會列出這個商品」挑一個當主分類。
    /// 目錄的規則與前台列表相同：商品有任一目錄標籤即列入，有任一排除標籤則不列。
    /// </summary>
    public static class ProductCategoryRules
    {
        /// <summary>候選分類頁：承載商品目錄的選單頁。</summary>
        public sealed record Candidate(long MenuId, int DirectoryTagCount, int Depth, int SerNo);

        /// <summary>目錄沒有標籤時會列出全部商品，不算分類，不採用。</summary>
        public static bool Matches(IEnumerable<long>? productTagIds, IReadOnlyCollection<long>? directoryTagIds,
            IReadOnlyCollection<long>? rejectTagIds)
        {
            if (directoryTagIds == null || directoryTagIds.Count == 0) return false;
            var tags = (productTagIds ?? Enumerable.Empty<long>()).ToHashSet();
            if (rejectTagIds != null && rejectTagIds.Any(tags.Contains)) return false;
            return directoryTagIds.Any(tags.Contains);
        }

        /// <summary>
        /// 多個分類都列出這個商品時（交叉貼標籤），選最精準的：目錄標籤最少，其次層級最深，
        /// 再依選單排序與 Id，結果固定不會每次不同。
        /// </summary>
        public static Candidate? Pick(IEnumerable<Candidate>? candidates)
            => (candidates ?? Enumerable.Empty<Candidate>())
                .OrderBy(c => c.DirectoryTagCount)
                .ThenByDescending(c => c.Depth)
                .ThenBy(c => c.SerNo)
                .ThenBy(c => c.MenuId)
                .FirstOrDefault();

        /// <summary>
        /// 只有網址沒有帶分類時才補：從搜尋或通用商品路徑進來，或選單麵包屑只剩首頁。
        /// 從分類頁點進來（/{org}/{分類}/product/{id}）保留原本的分類。
        /// </summary>
        public static bool NeedsCategory(string? routeKey, int menuBreadCount)
            => menuBreadCount <= 1 ||
               string.Equals(routeKey, "search", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(routeKey, "product", StringComparison.OrdinalIgnoreCase);
    }
}
