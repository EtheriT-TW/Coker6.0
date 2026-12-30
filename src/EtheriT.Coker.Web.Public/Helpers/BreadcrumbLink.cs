using System;

namespace EtheriT.Coker.Web.Public.Helpers
{
    /// <summary>
    /// 麵包屑中沒有獨立頁面的那一層（選單連結設為 javascript:void(0) 等）仍輸出 &lt;a&gt; 以共用樣式，
    /// 但不帶 href，滑鼠不會出現 javascript:，螢幕閱讀器也不會當成可點的連結。
    /// </summary>
    public static class BreadcrumbLink
    {
        public static bool IsInert(string? link)
            => string.IsNullOrWhiteSpace(link) ||
               link.TrimStart().StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
               link.Trim() == "#";

        /// <summary>Razor 屬性值為 null 時整個屬性不輸出。</summary>
        public static string? Href(string? link) => IsInert(link) ? null : link;

        public static string? Disabled(string? link) => IsInert(link) ? "true" : null;

        /// <summary>沒有頁面的層級不輸出「連結至…」提示，與實際行為一致。</summary>
        public static string? Title(string? link, string? title) => IsInert(link) ? null : title;
    }
}
