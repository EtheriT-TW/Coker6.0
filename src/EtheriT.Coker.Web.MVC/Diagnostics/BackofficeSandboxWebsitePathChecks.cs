using EtheriT.Coker.Application;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task WebsiteCodeRedirect(BackofficeSandbox box)
    {
        const long main = 999000001;
        const long child = 999000002;
        const long foreign = 999000003;
        (await box.Db.Websites.SingleAsync(site => site.Id == main)).OrgName = "MAIN";
        box.Db.Websites.AddRange(
            new Website { Id = child, OrgName = "child", Title = "子網站", Locale = "zh-tw", Type = "web" },
            new Website { Id = foreign, OrgName = "foreign", Title = "其他網站", Locale = "zh-tw", Type = "web" });
        box.Db.MappingWebsiteRelationship.Add(new MappingWebsiteRelationship { FatherId = main, WebsiteId = child });
        box.Db.WebMenus.AddRange(
            new WebMenu { FK_WebsiteId = main, RouterName = "RZ_OIL_Products_1", Visible = true },
            new WebMenu { FK_WebsiteId = main, RouterName = "Dr Beasley", Visible = true },
            new WebMenu { FK_WebsiteId = main, RouterName = "child", Visible = true },
            new WebMenu { FK_WebsiteId = main, RouterName = "api", Visible = true },
            new WebMenu { FK_WebsiteId = main, RouterName = "hidden", Visible = false },
            new WebMenu { FK_WebsiteId = main, RouterName = "removed", Visible = true, RemovedFromShelves = true },
            new WebMenu { FK_WebsiteId = main, RouterName = "deleted", Visible = true, IsDeleted = true },
            new WebMenu { FK_WebsiteId = child, RouterName = "child-only", Visible = true },
            new WebMenu { FK_WebsiteId = foreign, RouterName = "foreign-only", Visible = true });
        await box.Db.SaveChangesAsync();
        box.Db.ChangeTracker.Clear();

        var service = box.Services.GetRequiredService<IWebsiteApplication>();
        var count = await box.Db.WebMenus.IgnoreQueryFilters().CountAsync();
        Require(await service.ResolveMainWebsitePathAsync(main, "/RZ_OIL_Products_1") == "/MAIN/RZ_OIL_Products_1",
            "An existing main-site alias must receive the main website code.");
        Require(await service.ResolveMainWebsitePathAsync(main, "/rz_oil_products_1/product/123/") == "/MAIN/rz_oil_products_1/product/123/",
            "Alias lookup must be case-insensitive and preserve the suffix and trailing slash.");
        Require(await service.ResolveMainWebsitePathAsync(main, "/Dr%20Beasley") == "/MAIN/Dr%20Beasley",
            "An encoded alias must not be double-encoded.");
        foreach (var path in new[] { "/", "/MAIN/RZ_OIL_Products_1", "/child", "/child/page",
            "/child-only", "/foreign-only", "/hidden", "/removed", "/deleted", "/unknown",
            "/MAINRZ_OIL_Products_1", "/api", "/robots.txt", "/sitemap.xml", "/embed/posts/1",
            "/upload/image.jpg", "//example.invalid", "/RZ_OIL_Products_1/../x",
            "/RZ_OIL_Products_1/%0d%0aLocation:x", "/RZ_OIL_Products_1/%252f" })
            Require(await service.ResolveMainWebsitePathAsync(main, path) == null,
                "Infrastructure, website codes, unavailable content and malformed paths must not redirect: " + path);

        Require(await service.ResolveMainWebsitePathAsync(999999999, "/RZ_OIL_Products_1") == null,
            "An unknown main website must not resolve another site's alias.");
        Require(await box.Db.WebMenus.IgnoreQueryFilters().CountAsync() == count &&
            !box.Db.ChangeTracker.Entries().Any(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted),
            "Resolving aliases must not change fixture data.");
    }
}
