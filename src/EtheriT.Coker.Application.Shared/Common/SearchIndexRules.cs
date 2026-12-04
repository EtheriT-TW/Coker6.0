using System;
using System.Collections.Generic;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    public static class SearchIndexRules
    {
        public const string SiteSettingKey = "SiteNoIndex";
        public const long SiteSettingGroupId = 10;

        public static string RobotsContent(bool siteNoIndex, string? sitemapUrl = null) =>
            siteNoIndex
                ? "User-agent: *\nDisallow: /\n"
                : $"User-agent: *\nAllow: /\n\nSitemap: {sitemapUrl}\n";

        public static bool SiteNoIndex(IEnumerable<string>? values) =>
            values?.Any(value => bool.TryParse(value?.Trim(), out var enabled) && enabled) == true;

        public static bool CanIndex(bool visible, bool removed, bool deleted, bool noIndex = false) =>
            visible && !removed && !deleted && !noIndex;

        public static string? UtilityDirective(string? route)
        {
            var name = (route ?? string.Empty).Replace('\\', '/')
                .Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.ToLowerInvariant();
            return name switch
            {
                "search" or "custsearch" or "demosearch" or "columnarsearch" => "noindex, follow",
                "shoppingcar" or "member" or "favorites" or "productdemo" => "noindex, nofollow",
                _ => null
            };
        }

        public static string? PageDirective(bool siteNoIndex, bool contentNoIndex, string? pageView, string? view) =>
            UtilityDirective(pageView) ?? UtilityDirective(view) ??
            (siteNoIndex || contentNoIndex ? "noindex, follow" : null);
    }
}
