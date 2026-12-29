using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Logistics;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebsiteCache;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application
{
    /// <summary>
    /// 產生目前前台站台的 llms.txt。資料全部取自既有設定：網站資訊、選單、品牌標籤、文章、運費方案與商店設定的退貨欄位。
    /// 全站禁止收錄時回傳 null（前台回 404）。
    /// </summary>
    public class LlmsTxt : ILlmsTxt
    {
        private const int MaxArticles = 30;

        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly IStoreSetAppService storeSetAppService;

        public LlmsTxt(CokerDbContext db, LoginUserData loginUserData, IStoreSetAppService storeSetAppService)
        {
            this.db = db;
            this.loginUserData = loginUserData;
            this.storeSetAppService = storeSetAppService;
        }

        public async Task<string?> BuildAsync()
        {
            var siteId = loginUserData.GetFrontWebsiteId();
            var settings = await storeSetAppService.getValues(new StoreSetGetValueInput
            {
                SiteId = siteId,
                keys = new List<string>
                {
                    SearchIndexRules.SiteSettingKey,
                    ProductOfferPolicyRules.ReturnDaysKey,
                    ProductOfferPolicyRules.ReturnPolicyUrlKey
                }
            });
            List<string>? Values(string key) => settings.storeSetDetails?
                .FirstOrDefault(d => string.Equals(d.key, key, StringComparison.OrdinalIgnoreCase))?.value;
            string? Setting(string key)
            {
                var values = Values(key);
                var text = values == null ? null : string.Join(",", values).Trim();
                return string.IsNullOrEmpty(text) ? null : text;
            }
            if (SearchIndexRules.SiteNoIndex(Values(SearchIndexRules.SiteSettingKey)))
                return null;

            var website = await db.Websites.AsNoTracking().FirstOrDefaultAsync(e => e.Id == siteId);
            if (website == null) return null;
            var siteUrl = (await loginUserData.GetFrontWebsiteUrl())?.TrimEnd('/') ?? string.Empty;
            string Url(string relativePath) => $"{siteUrl}/{relativePath.TrimStart('/')}";
            var org = website.OrgName;

            var content = new LlmsTxtContent
            {
                SiteName = website.Title,
                Summary = website.Description
            };
            content.Facts.Add($"網站：{siteUrl}/");
            if (!string.IsNullOrWhiteSpace(website.ContactMail)) content.Facts.Add($"聯絡信箱：{website.ContactMail.Trim()}");
            if (!string.IsNullOrWhiteSpace(website.Contact)) content.Facts.Add($"聯絡方式：{website.Contact.Trim()}");

            var hasShop = website.Level != WebsiteLevelEnum.形象;
            if (hasShop)
            {
                var plans = await db.LogisticsSettings.AsNoTracking()
                    .Where(e => !e.IsDeleted && e.FK_WebsiteId == siteId && e.FreightStatusType == FreightStatusTypeEnum.一般)
                    .ToListAsync();
                foreach (var plan in plans)
                {
                    var text = DisplayTextFormatter.Freight(plan);
                    if (!string.IsNullOrWhiteSpace(text)) content.Facts.Add($"運送方式：{text}");
                }
                var returnDays = ProductOfferPolicyRules.ParseReturnDays(Setting(ProductOfferPolicyRules.ReturnDaysKey));
                if (returnDays.HasValue)
                    content.Facts.Add($"退貨：收到商品後 {returnDays.Value} 天內可退貨（部分商品除外，以商品頁標示為準）");
            }

            // 網站頁面：依選單快取的樹狀結構，第一層有子頁時自成一段，其餘放在「網站頁面」。
            var menuStates = await db.WebMenus.AsNoTracking()
                .Where(m => m.FK_WebsiteId == siteId)
                .Select(m => new { m.Id, m.RouterName, m.Visible, m.RemovedFromShelves, m.IsDeleted, m.NoIndex })
                .ToListAsync();
            var indexable = menuStates
                .Where(m => SearchIndexRules.CanIndex(m.Visible, m.RemovedFromShelves, m.IsDeleted, m.NoIndex)
                    && SearchIndexRules.UtilityDirective(m.RouterName) == null)
                .Select(m => m.Id).ToHashSet();
            var cache = await db.JsonObjects.AsNoTracking()
                .Where(e => e.CacheKey == WebsiteCacheKeys.Menu && e.FK_WebsiteId == siteId)
                .Select(e => e.Json).FirstOrDefaultAsync();
            var tree = string.IsNullOrEmpty(cache)
                ? new List<MenuItemDto>()
                : JsonConvert.DeserializeObject<List<MenuItemDto>>(cache) ?? new List<MenuItemDto>();

            LlmsTxtLink? MenuLink(MenuItemDto item) =>
                item.hasContan && !string.IsNullOrEmpty(item.RouterName) && indexable.Contains(item.Id) &&
                !string.Equals(item.RouterName, "home", StringComparison.OrdinalIgnoreCase)
                    ? new LlmsTxtLink(item.Title ?? item.RouterName, Url(PublicUrlRules.MenuPath(org, item.RouterName)),
                        item.Description ?? item.SubTitle)
                    : null;
            void Collect(IEnumerable<MenuItemDto>? items, List<LlmsTxtLink> into)
            {
                foreach (var item in items ?? Enumerable.Empty<MenuItemDto>())
                {
                    if (!item.Visible) continue;
                    if (MenuLink(item) is { } link) into.Add(link);
                    Collect(item.Children, into);
                }
            }
            var generalPages = new List<LlmsTxtLink>();
            var menuSections = new List<LlmsTxtSection>();
            foreach (var top in tree.Where(t => t.Visible))
            {
                var links = new List<LlmsTxtLink>();
                if (MenuLink(top) is { } own) links.Add(own);
                Collect(top.Children, links);
                if (top.Children is { Count: > 0 } && links.Count > 1)
                    menuSections.Add(new LlmsTxtSection(top.Title ?? top.RouterName, links));
                else
                    generalPages.AddRange(links);
            }
            content.Sections.Add(new LlmsTxtSection("網站頁面", generalPages));
            content.Sections.AddRange(menuSections);

            if (hasShop)
            {
                var brands = await (
                    from t in db.Tags.AsNoTracking()
                    where t.FK_WebsiteId == siteId && !t.IsDeleted && t.IsBrand
                       && db.Tag_Associates.Any(a => a.FK_TId == t.Id && !a.IsDeleted && a.Type == TagAssociateTypeEnum.商品
                           && db.Prods.Any(p => p.Id == a.FK_AId && p.FK_WebsiteId == siteId && !p.IsDeleted && p.Visible && !p.RemovedFromShelves))
                    orderby t.Title
                    select new { t.Title, t.BrandName }).ToListAsync();
                content.Sections.Add(new LlmsTxtSection("品牌", brands
                    .Where(b => !string.IsNullOrWhiteSpace(b.Title))
                    .Select(b => new LlmsTxtLink(
                        string.IsNullOrWhiteSpace(b.BrandName) ? b.Title : b.BrandName!,
                        Url(ProductBrandRules.TagSearchPath(org, b.Title))))
                    .ToList()));
            }

            var now = DateTime.Now;
            var articles = await db.Article.AsNoTracking()
                .Where(a => a.FK_WebsiteId == siteId && !a.IsDeleted && a.Visible && !a.RemovedFromShelves
                    && string.IsNullOrEmpty(a.LinkUrl)
                    && (a.permanent || (a.StartTime <= now && a.EndTime >= now)))
                .OrderByDescending(a => a.NodeDate ?? a.CreationTime)
                .Take(MaxArticles)
                .Select(a => new { a.Id, a.Title, a.Description })
                .ToListAsync();
            content.Sections.Add(new LlmsTxtSection("文章", articles
                .Where(a => !string.IsNullOrWhiteSpace(a.Title))
                .Select(a => new LlmsTxtLink(a.Title!, Url(PublicUrlRules.ArticlePath(org, a.Id)), a.Description))
                .ToList()));

            var others = new List<LlmsTxtLink>();
            if (hasShop && Setting(ProductOfferPolicyRules.ReturnPolicyUrlKey) is { } returnUrl)
            {
                var link = returnUrl.StartsWith("/", StringComparison.Ordinal) && !returnUrl.StartsWith("//", StringComparison.Ordinal)
                    ? Url(returnUrl)
                    : Uri.TryCreate(returnUrl, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https" ? abs.AbsoluteUri : null;
                if (link != null) others.Add(new LlmsTxtLink("退換貨說明", link));
            }
            others.Add(new LlmsTxtLink("網站地圖（含全部商品與文章網址）", Url("sitemap.xml")));
            content.Sections.Add(new LlmsTxtSection("其他", others));

            return LlmsTxtRules.Compose(content);
        }
    }
}
