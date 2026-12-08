using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    public enum PublicUrlKind
    {
        Home,
        Menu,
        Product,
        Article,
        TechnicalCertificate
    }

    /// <summary>
    /// 前台網址解析結果。OrgName 為網址中的站台代碼；Menu 時 RouterName 為頁面路由名稱；
    /// 明細頁時 Id 為商品／文章／技術證照 ID，RouterName 為所在的頁面路由（標準網址為 search）。
    /// </summary>
    public sealed record PublicUrlTarget(PublicUrlKind Kind, string? OrgName, string? RouterName, long? Id);

    /// <summary>
    /// 前台網址規則的唯一來源，產生與解析共用。
    /// 對應 Web.Public Program.cs 的 Page／default 路由，以及 PageController 的明細頁分支：
    /// /{站台}/{路由名稱}、/{站台}/{路由名稱}/{product|article|techcert}/{ID}；標準明細網址的路由名稱固定為 search。
    /// 產生的路徑不含開頭斜線、不另做 URL 編碼（與既有 canonical／Sitemap 輸出一致），
    /// 請以 new Uri(root, path) 組成完整網址，由 Uri 處理空白與非 ASCII 字元的編碼。
    /// </summary>
    public static class PublicUrlRules
    {
        public const string DetailRouterName = "search";
        public const string ProductOption = "product";
        public const string ArticleOption = "article";
        public const string TechnicalCertificateOption = "techcert";

        // 與 Web.Public Program.cs 路由條件相同：這些開頭不是頁面路由。
        private static readonly HashSet<string> ReservedFirstSegments =
            new(StringComparer.OrdinalIgnoreCase) { "upload", "css", "js", "images", "Shared", "lib", "api", "embed", ".well-known", "robots.txt", "sitemap.xml", "Sitemap" };

        public static string ProductPath(string? orgName, long id) => DetailPath(orgName, PublicUrlKind.Product, id);
        public static string ArticlePath(string? orgName, long id) => DetailPath(orgName, PublicUrlKind.Article, id);
        public static string TechnicalCertificatePath(string? orgName, long id) => DetailPath(orgName, PublicUrlKind.TechnicalCertificate, id);

        public static string DetailPath(string? orgName, PublicUrlKind kind, long id) =>
            DetailPrefix(orgName, kind) + id.ToString(CultureInfo.InvariantCulture);

        /// <summary>明細頁網址前綴（含結尾斜線），例如 C8SHOP/search/product/。</summary>
        public static string DetailPrefix(string? orgName, PublicUrlKind kind) =>
            Join(orgName, DetailRouterName, DetailOption(kind)) + "/";

        public static string MenuPath(string? orgName, string routerName) =>
            Join(orgName, (routerName ?? string.Empty).Trim('/'));

        public static string DetailOption(PublicUrlKind kind) => kind switch
        {
            PublicUrlKind.Product => ProductOption,
            PublicUrlKind.Article => ArticleOption,
            PublicUrlKind.TechnicalCertificate => TechnicalCertificateOption,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only detail pages have an option segment.")
        };

        /// <summary>
        /// 解析完整網址或路徑（可含查詢字串）。只依路由規則判斷類型，不查資料庫；
        /// 站台代碼是否屬於目前站台、資料是否存在由呼叫端確認。
        /// </summary>
        public static bool TryParse(string? url, out PublicUrlTarget target)
        {
            target = new PublicUrlTarget(PublicUrlKind.Home, null, null, null);
            var value = url?.Trim();
            if (string.IsNullOrEmpty(value)) return false;

            string path;
            if (Uri.TryCreate(value, UriKind.Absolute, out var absolute))
            {
                if (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps) return false;
                path = absolute.AbsolutePath;
            }
            else
            {
                if (!value.StartsWith("/", StringComparison.Ordinal)) return false;
                path = value.Split('?', '#')[0];
            }

            string[] segments;
            try
            {
                segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Select(Uri.UnescapeDataString)
                    .ToArray();
            }
            catch (UriFormatException) { return false; }

            if (segments.Length == 0) { target = new(PublicUrlKind.Home, null, null, null); return true; }
            if (ReservedFirstSegments.Contains(segments[0]) || segments.Length > 5) return false;

            // 單一段落：PageController 將其視為該站台的首頁。
            if (segments.Length == 1) { target = new(PublicUrlKind.Home, segments[0], null, null); return true; }

            var orgName = segments[0];
            var routerName = segments[1];
            if (string.Equals(routerName, "home", StringComparison.OrdinalIgnoreCase) && segments.Length == 2)
            {
                target = new(PublicUrlKind.Home, orgName, null, null);
                return true;
            }

            if (segments.Length >= 4 &&
                long.TryParse(segments[3], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
            {
                PublicUrlKind? kind = segments[2].ToLowerInvariant() switch
                {
                    ProductOption => PublicUrlKind.Product,
                    ArticleOption => PublicUrlKind.Article,
                    TechnicalCertificateOption => PublicUrlKind.TechnicalCertificate,
                    _ => null
                };
                if (kind.HasValue)
                {
                    target = new(kind.Value, orgName, routerName, id);
                    return true;
                }
            }

            if (segments.Length == 2)
            {
                target = new(PublicUrlKind.Menu, orgName, routerName, null);
                return true;
            }
            return false;
        }

        private static string Join(params string?[] segments) =>
            string.Join("/", segments
                .Where(segment => !string.IsNullOrWhiteSpace(segment))
                .Select(segment => segment!.Trim().Trim('/')));
    }
}
