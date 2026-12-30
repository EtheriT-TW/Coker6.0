using System;
using System.Collections.Generic;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 選單改路由名稱後的舊網址 301 規則。
    /// 目的地一律是選單目前的名稱；舊名稱若已被其他選單使用，前台會先顯示那個頁面，不會被轉走。
    /// </summary>
    public static class MenuRouteHistoryRules
    {
        public static string Normalize(string? routerName) => (routerName ?? "").Trim();

        /// <summary>
        /// 前台當成系統頁或商品／文章網址的名稱，一般頁面不能使用（不分大小寫）。
        /// Catalog、Favorites、ProductDemo 等是給一般頁面套專用版型的功能名稱，不在此列。
        /// </summary>
        public static readonly IReadOnlyCollection<string> ReservedNames = new[]
        {
            "home", "search", "shoppingcar", "member", "demosearch", "product", "article", "techvert"
        };

        public static bool IsReserved(string? routerName)
            => ReservedNames.Contains(Normalize(routerName), StringComparer.OrdinalIgnoreCase);

        /// <summary>只在新增或真的改了名稱時檢查，舊資料只改其他欄位仍可儲存。</summary>
        public static bool NeedsNameCheck(bool isNew, string? oldRouterName, string? newRouterName)
            => Normalize(newRouterName).Length > 0 &&
               (isNew || !string.Equals(Normalize(oldRouterName), Normalize(newRouterName), StringComparison.OrdinalIgnoreCase));

        /// <summary>名稱真的改了才記錄；空白（外部連結選單）與首頁別名不記。</summary>
        public static bool ShouldRecord(string? oldRouterName, string? newRouterName)
        {
            var oldName = Normalize(oldRouterName);
            var newName = Normalize(newRouterName);
            return oldName.Length > 0 && newName.Length > 0 &&
                   !string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(oldName, "home", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 把請求路徑中的舊名稱那一段換成新名稱（保留後面的 /product/{id} 等），找不到或換完相同時回傳 null。
        /// 只換第一個相符的段落，且跳過網站代號那一段。
        /// </summary>
        public static string? ReplaceRoute(string? requestPath, string? orgName, string? oldRouterName, string? newRouterName)
        {
            var oldName = Normalize(oldRouterName);
            var newName = Normalize(newRouterName);
            if (string.IsNullOrEmpty(requestPath) || oldName.Length == 0 || newName.Length == 0 ||
                string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase)) return null;
            var segments = requestPath.Split('/').ToList();
            var org = Normalize(orgName);
            for (var i = 0; i < segments.Count; i++)
            {
                var segment = Uri.UnescapeDataString(segments[i]);
                if (segment.Length == 0) continue;
                if (i == 1 && org.Length > 0 && string.Equals(segment, org, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(segment, oldName, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(segment, oldName, StringComparison.OrdinalIgnoreCase)) continue;
                segments[i] = Uri.EscapeDataString(newName);
                return string.Join("/", segments);
            }
            return null;
        }
    }
}
