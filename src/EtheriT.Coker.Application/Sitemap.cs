using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebsiteCache;
using EtheriT.Coker.Application.Shared.Dto.Webs;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Public.Sitemap;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application
{
    public class Sitemap : ISitemap
    {
        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly long siteId;
        private readonly string siteUrl;
        private readonly List<string> childOrgNames;
        private readonly List<WebSiteOrgNameDto> webSites;
        public Sitemap(CokerDbContext db, LoginUserData loginUserData) {
            this.db = db;
            this.loginUserData = loginUserData;
            this.siteId = loginUserData.GetFrontWebsiteId();
            this.siteUrl = loginUserData.GetFrontWebsiteUrl().Result;
            this.childOrgNames = loginUserData.GetFrontChildOrgName();
            this.webSites = db.Websites.Where(e => e.Id == siteId || childOrgNames.Contains(e.OrgName))
                .Select(e => new WebSiteOrgNameDto { Id = e.Id, OrgName = e.OrgName, Level = e.Level }).ToList();
        }
        public async Task<Urlset> GetUrlsetAsync() {
            // 全站收錄開關不改變網站地圖；僅依內容本身的公開／單頁收錄狀態篩選。
            SiteMapDto Sitemap = new SiteMapDto();
            foreach (var site in webSites) {
                var header = await db.JsonObjects.Where(e => e.CacheKey == WebsiteCacheKeys.Menu).Where(e => e.FK_WebsiteId == site.Id).FirstOrDefaultAsync();
                if (header != null && !string.IsNullOrEmpty(header.Json))
                {
                    var list = JsonConvert.DeserializeObject<List<MenuItemDto>>(header.Json);
                    if (list != null && list.Any()) Sitemap.Maps.AddRange(list);
                }
            }
            return await GetUrlsetAsync(Sitemap);
        }
        private async Task<Urlset> GetUrlsetAsync(SiteMapDto Maps) {
            Urlset urlset = new Urlset();
            // 快取提供樹狀結構及內容資訊；收錄資格讀取目前設定，避免舊快取重新列出禁止收錄頁。
            var siteIds = webSites.Select(site => site.Id).ToList();
            var menuStates = await db.WebMenus.AsNoTracking()
                .Where(menu => siteIds.Contains(menu.FK_WebsiteId))
                .Select(menu => new { menu.Id, menu.FK_WebsiteId, menu.PageType, menu.RouterName,
                    menu.Visible, menu.RemovedFromShelves, menu.IsDeleted, menu.NoIndex,
                    menu.CreationTime, menu.LastModificationTime,
                    // 與選單編輯器相同的「有內容」判斷，不載入整頁 HTML。
                    HasContent = menu.PageType != EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu.PageTypeEnum.結構頁面
                        && ((menu.PageText != null && menu.PageText != "")
                            || (menu.Html != null && (menu.Html.Contains("<img") || menu.Html.Contains("<iframe")
                                || menu.Html.Contains("<video") || menu.Html.Contains("data-coker-table")))) })
                .ToListAsync();
            var indexableMenus = menuStates.Where(menu =>
                // 跳頁只是轉址，不是內容頁，不列入。
                menu.PageType != EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu.PageTypeEnum.跳頁 &&
                SearchIndexRules.CanIndex(menu.Visible, menu.RemovedFromShelves, menu.IsDeleted, menu.NoIndex)
                && SearchIndexRules.UtilityDirective(menu.RouterName) == null).Select(menu => menu.Id).ToHashSet();
            // 限定會員的選單頁同樣不列入（未登入回 401）。
            foreach (var site in webSites)
                indexableMenus.ExceptWith(await MemberOnlyTargetIdsAsync(site.Id, PermissionDetailsTypeEnum.選單會員));
            foreach (var site in webSites)
            {
                var home = menuStates.Where(menu => menu.FK_WebsiteId == site.Id
                    && menu.PageType == EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu.PageTypeEnum.首頁
                    && menu.Visible && !menu.IsDeleted && !menu.RemovedFromShelves)
                    .OrderBy(menu => menu.Id).FirstOrDefault();
                if (home != null && !indexableMenus.Contains(home.Id)) continue;
                urlset.Urls.Add(new UrlDto
                {
                    loc = BuildHomeUrl(site)
                });
            }
            // 直接依資料庫列出可收錄的內容頁；導覽列快取只含「顯示於選單」的頁面，
            // 會漏掉不在導覽列、但由頁尾或內文連結的公開頁（例如購買須知）。
            foreach (var menu in menuStates.Where(menu => indexableMenus.Contains(menu.Id) && menu.HasContent
                && menu.PageType == EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu.PageTypeEnum.一般頁面
                && !string.IsNullOrWhiteSpace(menu.RouterName)
                && !string.Equals(menu.RouterName, "home", StringComparison.OrdinalIgnoreCase)))
            {
                var orgName = webSites.Find(site => site.Id == menu.FK_WebsiteId)?.OrgName ?? "";
                urlset.Urls.Add(new UrlDto
                {
                    loc = BuildUrl(PublicUrlRules.MenuPath(orgName, menu.RouterName!)),
                    lastmod = FormatLastModified(menu.LastModificationTime ?? menu.CreationTime)
                });
            }
            await setArticleUrl(urlset.Urls);
            await setProductUrl(urlset.Urls);
            await setTechnicalCertificateUrl(urlset.Urls);
            return NormalizeUrlset(urlset);
        }
        // 網址規則集中於 PublicUrlRules；此處只負責接上站台主網址。
        private string BuildUrl(string relativePath) => $"{siteUrl.TrimEnd('/')}/{relativePath}";
        private string BuildHomeUrl(WebSiteOrgNameDto site)
        {
            var normalizedSiteUrl = siteUrl.TrimEnd('/');
            return siteId == site.Id
                ? $"{normalizedSiteUrl}/"
                : $"{normalizedSiteUrl}/{(site.OrgName ?? string.Empty).Trim('/')}";
        }
        private void setWebMenuUrl(List<MenuItemDto> Maps, List<UrlDto> Urls, HashSet<long> indexableMenus) {
            if (Maps == null || !Maps.Any()) return;
            string orgName;
            Maps.ForEach(map =>
            {
                if (!string.IsNullOrEmpty(map.RouterName))
                {
                    if (map.hasContan &&
                        !string.Equals(map.RouterName, "home", StringComparison.OrdinalIgnoreCase) &&
                        indexableMenus.Contains(map.Id) &&
                        SearchIndexRules.UtilityDirective(map.RouterName) == null)
                    {
                        orgName = webSites.Find(e => e.Id == map.FK_WebsiteId)?.OrgName??"";
                        Urls.Add(new UrlDto
                        {
                            loc = BuildUrl(PublicUrlRules.MenuPath(orgName, map.RouterName)),
                            lastmod = FormatLastModified(map.LastModificationTime ?? map.CreationTime)
                        });
                    }
                    if (map.Children!=null && map.Children.Any()) setWebMenuUrl(map.Children, Urls, indexableMenus);
                }
            });
            return;
        }
        private async Task setArticleUrl(List<UrlDto> Urls) {
            foreach (var site in webSites) {
                // 限定會員角色的文章前台未登入會回 401，搜尋引擎看不到，不列入。
                var memberOnly = await MemberOnlyTargetIdsAsync(site.Id, PermissionDetailsTypeEnum.文章會員);
                var Arti = (await db.Article.Where(e => e.FK_WebsiteId == site.Id && !e.IsDeleted && e.Visible && !e.RemovedFromShelves
                    && string.IsNullOrEmpty(e.LinkUrl)).ToListAsync())
                    .Where(e => !memberOnly.Contains(e.Id)).ToList();
                Arti.ForEach(a => {
                    Urls.Add(new UrlDto
                    {
                        loc = BuildUrl(PublicUrlRules.ArticlePath(site.OrgName, a.Id)),
                        lastmod = FormatLastModified(a.LastModificationTime ?? a.CreationTime)
                    });
                });
            }
        }
        private async Task setProductUrl(List<UrlDto> Urls)
        {
            foreach (var site in webSites) {
                if (site.Level == WebsiteLevelEnum.形象) continue;
                var prods = await db.Prods.Where(e => e.FK_WebsiteId == site.Id && !e.IsDeleted && e.Visible && !e.RemovedFromShelves).ToListAsync();
                // 售價變動也算商品內容更新；只看價格，不看規格庫存列，避免每筆訂單扣庫存都改 lastmod。
                var prodIds = prods.Select(p => p.Id).ToList();
                var priceTimes = await (
                        from price in db.Prod_Prices.AsNoTracking()
                        join stock in db.Prod_Stocks.AsNoTracking() on price.FK_PSId equals stock.Id
                        where !price.IsDeleted && !stock.IsDeleted && prodIds.Contains(stock.FK_Pid)
                        group (price.LastModificationTime ?? price.CreationTime) by stock.FK_Pid into g
                        select new { ProdId = g.Key, Last = g.Max() })
                    .ToDictionaryAsync(x => x.ProdId, x => x.Last);
                prods.ForEach(p => {
                    var last = p.LastModificationTime ?? p.CreationTime;
                    if (priceTimes.TryGetValue(p.Id, out var priceTime) && priceTime > last) last = priceTime;
                    Urls.Add(new UrlDto
                    {
                        loc = BuildUrl(PublicUrlRules.ProductPath(site.OrgName, p.Id)),
                        lastmod = FormatLastModified(last)
                    });
                });
            }
        }
        /// <summary>有勾選前台角色限制的文章或選單（未登入看不到）。</summary>
        private async Task<HashSet<long>> MemberOnlyTargetIdsAsync(long websiteId, PermissionDetailsTypeEnum type)
        {
            var ids = await db.PermissionDetail.AsNoTracking()
                .Where(e => e.FK_WebsiteId == websiteId && e.Type == (int)type && e.IsGranted &&
                            e.FK_RoleId != null && e.FK_TargetId != null)
                .Select(e => e.FK_TargetId!.Value)
                .Distinct()
                .ToListAsync();
            return ids.ToHashSet();
        }
        private async Task setTechnicalCertificateUrl(List<UrlDto> Urls)
        {
            var now = DateTime.Now;
            foreach (var site in webSites)
            {
                var certificates = await db.TechnicalCertificates
                    .Where(e =>
                        e.FK_WebsiteId == site.Id &&
                        !e.IsDeleted &&
                        e.Disp_opt &&
                        (e.Permanent ||
                            ((!e.StartDate.HasValue || e.StartDate <= now) &&
                             (!e.EndDate.HasValue || e.EndDate >= now))))
                    .ToListAsync();
                certificates.ForEach(certificate =>
                {
                    Urls.Add(new UrlDto
                    {
                        loc = BuildUrl(PublicUrlRules.TechnicalCertificatePath(site.OrgName, certificate.Id)),
                        lastmod = FormatLastModified(
                            certificate.LastModificationTime ?? certificate.CreationTime)
                    });
                });
            }
        }

        private static Urlset NormalizeUrlset(Urlset urlset)
        {
            var normalizedUrls = new List<UrlDto>();
            var urlsByLocation = new Dictionary<string, UrlDto>(StringComparer.OrdinalIgnoreCase);
            foreach (var url in urlset.Urls)
            {
                var location = NormalizeLocation(url.loc);
                if (location == null)
                {
                    continue;
                }

                if (urlsByLocation.TryGetValue(location, out var existing))
                {
                    if (IsLaterLastModified(url.lastmod, existing.lastmod))
                    {
                        existing.lastmod = url.lastmod;
                    }
                    continue;
                }

                url.loc = location;
                urlsByLocation[location] = url;
                normalizedUrls.Add(url);
            }

            urlset.Urls = normalizedUrls;
            return urlset;
        }

        private static string? NormalizeLocation(string? location)
        {
            if (!Uri.TryCreate(location?.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            var builder = new UriBuilder(uri)
            {
                Fragment = string.Empty
            };

            if (builder.Path.Length > 1)
            {
                builder.Path = builder.Path.TrimEnd('/');
            }

            return builder.Uri.AbsoluteUri;
        }

        private static bool IsLaterLastModified(string? candidate, string? current)
        {
            if (!DateTimeOffset.TryParse(
                    candidate,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var candidateDate))
            {
                return false;
            }

            return !DateTimeOffset.TryParse(
                       current,
                       CultureInfo.InvariantCulture,
                       DateTimeStyles.None,
                       out var currentDate) ||
                   candidateDate > currentDate;
        }

        private static string FormatLastModified(DateTime value)
            => value.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    }
}
