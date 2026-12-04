using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu;
using EtheriT.Coker.Application.Shared.Dto.Product;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using EtheriT.Coker.Application.Shared.Product;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task SearchIndexing(BackofficeSandbox box)
    {
        const long main = 999000001, child = 999000002;
        var settings = box.Services.GetRequiredService<IStoreSetAppService>();
        var configuration = box.Services.GetRequiredService<IConfiguration>();
        Require(!SearchIndexRules.SiteNoIndex((await settings.getValues(new() { key = SearchIndexRules.SiteSettingKey })).detailItem?.value),
            "Existing websites must allow indexing by default.");
        var definition = await settings.getAll(new() { SearchIndexRules.SiteSettingGroupId, 1, 8 });
        Require(definition.storeGroups!.Select(group => group.Id).SequenceEqual(new long[] { SearchIndexRules.SiteSettingGroupId, 1, 8 }),
            "SEO groups must follow the requested display order.");
        Require(definition.storeGroups!.Single(group => group.Id == SearchIndexRules.SiteSettingGroupId).storeSets.Any(item =>
            item.key == SearchIndexRules.SiteSettingKey && item.storeSetItems.Any(option => option.Key == "true")),
            "The independent search-indexing group must include the checkbox option.");
        Require(!definition.storeGroups.Single(group => group.Id == 1).storeSets.Any(item => item.key == SearchIndexRules.SiteSettingKey),
            "The search-indexing setting must not belong to the Google group.");

        box.Db.Websites.Add(new Website { Id = child, Title = "子站", OrgName = "child", Locale = "zh-tw", Type = "web" });
        var menu = new WebMenu { FK_WebsiteId = main, Title = "收錄設定", RouterName = "index-check", PageType = PageTypeEnum.一般頁面,
            Visible = true, Html = "<p>公開內容</p>", Css = "" };
        var childMenu = new WebMenu { FK_WebsiteId = child, RouterName = "child-check", Visible = true, Html = "<p>子站內容</p>" };
        box.Db.WebMenus.AddRange(menu, childMenu);
        await box.Db.SaveChangesAsync();
        // Deliberately retain the pre-change menu cache throughout the test.
        box.Db.JsonObjects.Add(new JsonObject { FK_WebsiteId = main, CacheKey = WebsiteCacheKeys.Menu,
            Json = JsonConvert.SerializeObject(new[] { new MenuItemDto { Id = menu.Id, FK_WebsiteId = main,
                RouterName = menu.RouterName, hasContan = true, Visible = true } }) });
        await box.Db.SaveChangesAsync();
        configuration["WebConfig:SiteId"] = main.ToString();
        configuration["WebConfig:childSiteOrgName:0"] = "child";
        var sitemap = new EtheriT.Coker.Application.Sitemap(box.Db, box.Services.GetRequiredService<LoginUserData>());
        var urls = (await sitemap.GetUrlsetAsync()).Urls;
        Require(urls.Any(url => url.loc.EndsWith("/index-check")), "Visible menus must appear in sitemap.");

        var menus = box.Services.GetRequiredService<IWebMenuApplication>();
        var edit = await menus.GetEditorDetail(menu.Id);
        Require(edit.Success && edit.Item != null, "Menu detail must be available for editing.");
        edit.Item!.NoIndex = true;
        Success(await menus.CreateOrEdit(edit.Item));
        Require((await menus.GetEditorDetail(menu.Id)).Item?.NoIndex == true, "Menu noindex must survive saving and reopening.");
        var menuContent = await menus.GetFrontConten(new() { siteId = main, key = menu.RouterName });
        Require(menuContent.NoIndex,
            "The actual menu response must carry noindex.");
        Require(SearchIndexRules.PageDirective(false, menuContent.NoIndex, menuContent.PageView, "Index") == "noindex, follow",
            "The actual menu response must generate the public noindex directive.");
        Require(!(await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith("/index-check")),
            "A stale menu cache must not reintroduce a noindex page.");
        Require(!(await menus.GetEditorDetail(childMenu.Id)).Success, "Another site's menu must not be editable.");
        var home = new WebMenu { FK_WebsiteId = main, RouterName = "home", PageType = PageTypeEnum.首頁,
            Visible = true, NoIndex = true, Html = "<p>首頁</p>" };
        box.Db.WebMenus.Add(home);
        await box.Db.SaveChangesAsync();
        Require(!(await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc == "https://example.invalid/"),
            "A noindex homepage must not be unconditionally added to sitemap.");
        home.NoIndex = false;
        await box.Db.SaveChangesAsync();
        var sitemapBeforeSiteSwitch = (await sitemap.GetUrlsetAsync()).Urls
            .Select(url => $"{url.loc}|{url.lastmod}").OrderBy(value => value).ToArray();

        Success(await settings.CreateOrUpdate(new() { new() { key = SearchIndexRules.SiteSettingKey, value = new() { "true" } } }));
        Require(SearchIndexRules.SiteNoIndex((await settings.getValues(new() { SiteId = main, key = SearchIndexRules.SiteSettingKey })).detailItem?.value),
            "The site noindex switch must survive saving and reopening.");
        var enabledValues = (await settings.getValues(new() { SiteId = main, key = SearchIndexRules.SiteSettingKey })).detailItem?.value;
        Require(SearchIndexRules.RobotsContent(SearchIndexRules.SiteNoIndex(enabledValues), "https://example.invalid/sitemap.xml")
            == "User-agent: *\nDisallow: /\n", "Enabling the site switch must block crawling without advertising a sitemap.");
        var groupedValues = await settings.GetValuesByGroupsAsync(main, new long[] { SearchIndexRules.SiteSettingGroupId }, Array.Empty<long>());
        Require(SearchIndexRules.SiteNoIndex(groupedValues[SearchIndexRules.SiteSettingGroupId].storeSetDetails?
            .Single(item => item.key == SearchIndexRules.SiteSettingKey).value),
            "Front-end group loading must retain the saved site noindex value after regrouping.");
        urls = (await sitemap.GetUrlsetAsync()).Urls;
        Require(sitemapBeforeSiteSwitch.SequenceEqual(urls.Select(url => $"{url.loc}|{url.lastmod}").OrderBy(value => value)),
            "Enabling main-site noindex must not change sitemap URLs or modification dates.");
        Require(!SearchIndexRules.SiteNoIndex((await settings.getValues(new() { SiteId = child, key = SearchIndexRules.SiteSettingKey })).detailItem?.value),
            "Saving main-site SEO must not change child-site SEO.");
        box.Db.StoreSetDetail.Add(new StoreSetDetail { FK_WebsiteId = child, FK_StoreSetId = 41, value = "true" });
        await box.Db.SaveChangesAsync();
        Require(sitemapBeforeSiteSwitch.SequenceEqual((await sitemap.GetUrlsetAsync()).Urls
            .Select(url => $"{url.loc}|{url.lastmod}").OrderBy(value => value)),
            "Sitemap must remain unchanged even when every included website prohibits indexing.");
        Success(await settings.CreateOrUpdate(new() { new() { key = SearchIndexRules.SiteSettingKey, value = new() { "false" } } }));
        var disabledValues = (await settings.getValues(new() { SiteId = main, key = SearchIndexRules.SiteSettingKey })).detailItem?.value;
        Require(SearchIndexRules.RobotsContent(SearchIndexRules.SiteNoIndex(disabledValues), "https://example.invalid/sitemap.xml")
            == "User-agent: *\nAllow: /\n\nSitemap: https://example.invalid/sitemap.xml\n",
            "Disabling the site switch must restore crawling and the sitemap declaration.");
        Require(sitemapBeforeSiteSwitch.SequenceEqual((await sitemap.GetUrlsetAsync()).Urls
            .Select(url => $"{url.loc}|{url.lastmod}").OrderBy(value => value)),
            "Disabling site noindex must also leave sitemap unchanged.");

        foreach (var route in new[] { "search", "custsearch", "demosearch", "columnarsearch", "shoppingcar", "member", "favorites", "productdemo" })
            Require(SearchIndexRules.UtilityDirective(route)?.Contains("noindex") == true, "Utility routes must share sitemap and page rules.");
        Require(SearchIndexRules.PageDirective(true, false, "Article", "Index") == "noindex, follow"
            && SearchIndexRules.PageDirective(false, true, "Product", "Index") == "noindex, follow"
            && SearchIndexRules.PageDirective(false, false, "Article", "Index") == null,
            "Site and content noindex precedence must remain consistent.");
    }

    private static async Task ArticleIndexing(BackofficeSandbox box)
    {
        const long site = 999000001;
        var article = new Article { FK_WebsiteId = site, Title = "文章收錄", Visible = false, Html = "<p>文章內容</p>", Css = "" };
        box.Db.Article.Add(article);
        await box.Db.SaveChangesAsync();
        var service = box.Services.GetRequiredService<IArticleAppService>();
        var input = new ArticleGetFrontContenInputDto { siteId = site, articleId = article.Id };
        var hidden = await service.GetFrontConten(input);
        Require(hidden.Id == article.Id && hidden.NoIndex && !string.IsNullOrEmpty(hidden.Html), "Hidden articles must remain accessible with noindex.");
        Require(SearchIndexRules.PageDirective(false, hidden.NoIndex, "Article", "Index") == "noindex, follow",
            "A hidden article must produce noindex, follow through the public page rules.");
        var configuration = box.Services.GetRequiredService<IConfiguration>();
        configuration["WebConfig:SiteId"] = site.ToString();
        var sitemap = new EtheriT.Coker.Application.Sitemap(box.Db, box.Services.GetRequiredService<LoginUserData>());
        Require(!(await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith($"/article/{article.Id}")), "Hidden articles must not enter sitemap.");
        article.Visible = true;
        await box.Db.SaveChangesAsync();
        var visible = await service.GetFrontConten(input);
        Require(!visible.NoIndex && SearchIndexRules.PageDirective(false, visible.NoIndex, "Article", "Index") == null,
            "Restoring article visibility must remove the content noindex directive.");
        Require(SearchIndexRules.PageDirective(true, visible.NoIndex, "Article", "Index") == "noindex, follow",
            "The global switch must still prohibit indexing a visible article.");
        Require((await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith($"/article/{article.Id}")), "Visible articles must return to sitemap.");
        input.siteId = site + 1;
        Require((await service.GetFrontConten(input)).Id == 0, "Article reads must respect website isolation.");
        input.siteId = site;
        article.RemovedFromShelves = true;
        await box.Db.SaveChangesAsync();
        Require((await service.GetFrontConten(input)).Id == 0, "Removed articles must not expose content.");
        Require(!(await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith($"/article/{article.Id}")), "Removed articles must leave sitemap.");
    }

    private static async Task ProductIndexing(BackofficeSandbox box)
    {
        const long site = 999000001;
        var product = new Prod { FK_WebsiteId = site, Title = "商品收錄", Introduction = "商品介紹", Description = "商品說明",
            Visible = false, Html = "<p>商品內容</p>", Css = "" };
        box.Db.Prods.Add(product);
        await box.Db.SaveChangesAsync();
        var service = box.Services.GetRequiredService<IProductAppService>();
        var input = new ProdGetFrontContenInputDto { siteId = site, prodId = product.Id };
        var hidden = await service.GetFrontConten(input);
        Require(hidden.Id == product.Id && hidden.NoIndex && !string.IsNullOrEmpty(hidden.Html), "Hidden products must remain accessible with noindex.");
        Require(SearchIndexRules.PageDirective(false, hidden.NoIndex, "Product", "Index") == "noindex, follow",
            "A hidden product must produce noindex, follow through the public page rules.");
        (await box.Db.Websites.SingleAsync(website => website.Id == site)).Level = WebsiteLevelEnum.購物;
        await box.Db.SaveChangesAsync();
        var configuration = box.Services.GetRequiredService<IConfiguration>();
        configuration["WebConfig:SiteId"] = site.ToString();
        var sitemap = new EtheriT.Coker.Application.Sitemap(box.Db, box.Services.GetRequiredService<LoginUserData>());
        Require(!(await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith($"/product/{product.Id}")), "Hidden products must not enter sitemap.");
        product.Visible = true;
        await box.Db.SaveChangesAsync();
        var visible = await service.GetFrontConten(input);
        Require(!visible.NoIndex && SearchIndexRules.PageDirective(false, visible.NoIndex, "Product", "Index") == null,
            "Restoring product visibility must remove the content noindex directive.");
        Require(SearchIndexRules.PageDirective(true, visible.NoIndex, "Product", "Index") == "noindex, follow",
            "The global switch must still prohibit indexing a visible product.");
        Require((await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith($"/product/{product.Id}")), "Visible products must return to sitemap.");
        input.siteId = site + 1;
        Require((await service.GetFrontConten(input)).Id == 0, "Product reads must respect website isolation.");
        input.siteId = site;
        product.RemovedFromShelves = true;
        await box.Db.SaveChangesAsync();
        Require((await service.GetFrontConten(input)).Id == 0, "Removed products must not expose content.");
        Require(!(await sitemap.GetUrlsetAsync()).Urls.Any(url => url.loc.EndsWith($"/product/{product.Id}")), "Removed products must leave sitemap.");
    }
}
