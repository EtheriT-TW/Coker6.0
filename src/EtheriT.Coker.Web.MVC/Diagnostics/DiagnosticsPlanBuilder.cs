using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.MVC.Startup;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using System.Collections.Concurrent;
using System.Xml;
using System.Xml.Linq;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public sealed class DiagnosticsPlanBuilder(NavigationProvider navigation, CokerDbContext db,
    IActionDescriptorCollectionProvider actionDescriptors)
{
    public async Task<BackofficeTestListModel> BackofficeAsync()
    {
        var scope = await navigation.BuildDiagnosticsScopeAsync();
        return BackofficeTestCatalog.Build(actionDescriptors, scope.Jobs, true);
    }

    private static HashSet<string> PublicFeatures(IEnumerable<JobMenu> jobs)
    {
        var features = new HashSet<string>(StringComparer.Ordinal);
        foreach (var job in jobs.Where(job => job.Enable))
        {
            features.Add(job.PageName);
            if (job.jobItemModels != null) features.UnionWith(PublicFeatures(job.jobItemModels));
        }
        return features;
    }

    // Resource scans walk the site's own /sitemap.xml. The URL list is cached per site so the
    // scope stamp stays stable while a long background run rebuilds the plan for every page;
    // it is refreshed only when a new run is started.
    private sealed record SitemapSnapshot(string Root, List<string> Urls, string? Error);
    private static readonly ConcurrentDictionary<long, SitemapSnapshot> Sitemaps = new();
    public const int SitemapPageLimit = 20000; // Safety ceiling only; large sites run in batches.

    private static async Task<SitemapSnapshot> SitemapAsync(long websiteId, Uri root, bool refresh, CancellationToken token)
    {
        if (!refresh && Sitemaps.TryGetValue(websiteId, out var cached) && cached.Root == root.AbsoluteUri) return cached;
        var urls = new List<string>();
        string? error = null;
        try
        {
            using var client = new PublicProbeClient();
            var response = await client.GetAsync(new Uri(root, "/sitemap.xml"), 8 * 1024 * 1024, token);
            if (response.Code is < 200 or >= 300) error = $"網站地圖回應 HTTP {response.Code}，本次改用抽樣頁面。";
            else
            {
                using var stream = new MemoryStream(response.Body);
                using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var document = XDocument.Load(reader);
                urls = document.Descendants().Where(element => element.Name.LocalName == "loc")
                    .Select(element => element.Value.Trim())
                    .Where(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && PublicProbeClient.IsHttp(uri)
                        && PublicPageChecks.SameOrigin(root, uri) && uri.Query.Length == 0 && uri.Fragment.Length == 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (urls.Count == 0) error = "網站地圖沒有可檢測的本站網址，本次改用抽樣頁面。";
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or XmlException
            || exception is OperationCanceledException && !token.IsCancellationRequested)
        { error = "無法讀取網站地圖，本次改用抽樣頁面。"; }
        var snapshot = new SitemapSnapshot(root.AbsoluteUri, urls, error);
        Sitemaps[websiteId] = snapshot;
        return snapshot;
    }

    public async Task<PublicPlan> PublicAsync(long websiteId, CancellationToken token = default, bool functionScan = false,
        bool refreshSitemap = false)
    {
        using var guard = new DiagnosticsReadOnlySession(token);
        var scope = await navigation.BuildDiagnosticsScopeAsync();
        var features = PublicFeatures(scope.Jobs);
        var site = await db.Websites.AsNoTracking().SingleAsync(site => site.Id == websiteId, token);
        var targets = new List<PublicTarget>();
        // Menu pages and detail samples are collected separately so many menus
        // cannot push articles/products/certificates out of the 20-page budget.
        var details = new List<PublicTarget>();
        var sourceLimited = false;
        string? notice = null;
        var menuTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Uri.TryCreate(site.DefaultUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var root) || !PublicProbeClient.IsHttp(root)
            || root.Query.Length != 0 || root.Fragment.Length != 0)
            return new(websiteId, "", targets, false, "網站的主要網址尚未設定為可檢測的公開 HTTP／HTTPS 網址。請先確認網站資料。");
        targets.Add(new("首頁", root.AbsoluteUri));
        var allowedLinks = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.GetLeftPart(UriPartial.Path).TrimEnd('/') };
        if (features.Contains("CustomPage")) allowedLinks.Add("site-prefix:" + new Uri(root, Uri.EscapeDataString(site.OrgName) + "/").AbsoluteUri);
        if (features.Contains("CustomPage") || features.Contains("MemberList") || features.Contains("OrderList"))
        {
            var menus = await db.WebMenus.AsNoTracking().Where(menu => menu.FK_WebsiteId == websiteId && menu.Visible && !menu.RemovedFromShelves)
                .OrderBy(menu => menu.SerNO).ThenBy(menu => menu.Id).Take(200).ToListAsync(token);
            sourceLimited = menus.Count == 200;
            var byId = menus.ToDictionary(menu => menu.Id);
            bool EnabledParents(EtheriT.Coker.Core.Models.WebMenu menu)
            {
                var visited = new HashSet<long>();
                while (menu.FK_TopNodeId is > 0)
                {
                    if (!visited.Add(menu.Id) || !byId.TryGetValue(menu.FK_TopNodeId.Value, out var parent)) return false;
                    menu = parent;
                }
                return true;
            }
            foreach (var menu in menus.Where(EnabledParents))
            {
                var supported = menu.PageType is PageTypeEnum.一般頁面 or PageTypeEnum.首頁 or PageTypeEnum.搜尋
                    ? features.Contains("CustomPage")
                    : menu.PageType == PageTypeEnum.會員 ? features.Contains("MemberList")
                    : menu.PageType == PageTypeEnum.購物車 && features.Contains("OrderList");
                if (!supported) continue;
                if (string.IsNullOrWhiteSpace(menu.RouterName) || !System.Text.RegularExpressions.Regex.IsMatch(menu.RouterName, @"^[\p{L}\p{N}_-]+$")) continue;
                var uri = new Uri(root, PublicUrlRules.MenuPath(site.OrgName, menu.RouterName));
                allowedLinks.Add(uri.GetLeftPart(UriPartial.Path).TrimEnd('/'));
                menuTitles.TryAdd(uri.GetLeftPart(UriPartial.Path).TrimEnd('/'), menu.Title ?? "網站頁面");
                if (menu.PageType == PageTypeEnum.一般頁面) targets.Add(new(menu.Title ?? "網站頁面", uri.AbsoluteUri));
            }
        }
        if (features.Contains("Article"))
        {
            allowedLinks.Add("detail-prefix:" + new Uri(root, PublicUrlRules.DetailPrefix(site.OrgName, PublicUrlKind.Article)).AbsoluteUri);
            var now = DateTime.Now;
            var ids = await db.Article.AsNoTracking().Where(row => row.FK_WebsiteId == websiteId && row.Visible && !row.RemovedFromShelves
                && (row.permanent || (row.StartTime < now && row.EndTime > now)))
                .OrderByDescending(row => row.Id).Select(row => new { row.Id, row.Title }).Take(3).ToListAsync(token);
            details.AddRange(ids.Select(row => new PublicTarget("文章：" + row.Title, new Uri(root, PublicUrlRules.ArticlePath(site.OrgName, row.Id)).AbsoluteUri)));
        }
        if (features.Contains("ProductList"))
        {
            allowedLinks.Add("detail-prefix:" + new Uri(root, PublicUrlRules.DetailPrefix(site.OrgName, PublicUrlKind.Product)).AbsoluteUri);
            var now = DateTime.Now;
            var ids = await db.Prods.AsNoTracking().Where(row => row.FK_WebsiteId == websiteId && row.Visible && !row.RemovedFromShelves
                && (row.permanent || (row.StartTime <= now && row.EndTime > now)))
                .OrderByDescending(row => row.Id).Select(row => new { row.Id, row.Title }).Take(3).ToListAsync(token);
            details.AddRange(ids.Select(row => new PublicTarget("商品：" + row.Title, new Uri(root, PublicUrlRules.ProductPath(site.OrgName, row.Id)).AbsoluteUri)));
        }
        if (features.Contains("TechnicalCertificate"))
        {
            allowedLinks.Add("detail-prefix:" + new Uri(root, PublicUrlRules.DetailPrefix(site.OrgName, PublicUrlKind.TechnicalCertificate)).AbsoluteUri);
            var now = DateTime.Now;
            var ids = await db.TechnicalCertificates.AsNoTracking().Where(row => row.FK_WebsiteId == websiteId && row.Disp_opt
                && (row.Permanent || ((!row.StartDate.HasValue || row.StartDate <= now) && (!row.EndDate.HasValue || row.EndDate >= now))))
                .OrderByDescending(row => row.Id).Select(row => new { row.Id, row.Title }).Take(3).ToListAsync(token);
            details.AddRange(ids.Select(row => new PublicTarget("技術證照：" + row.Title, new Uri(root, PublicUrlRules.TechnicalCertificatePath(site.OrgName, row.Id)).AbsoluteUri)));
        }
        if (!functionScan)
        {
            var sitemap = await SitemapAsync(websiteId, root, refreshSitemap, token);
            if (sitemap.Error == null)
                return await SitemapPlanAsync(websiteId, site.OrgName, root, sitemap.Urls, features, allowedLinks, menuTitles, token);
            notice = sitemap.Error;
        }
        targets = targets.DistinctBy(target => target.Url).ToList();
        details = details.DistinctBy(target => target.Url).Where(detail => targets.All(target => target.Url != detail.Url)).ToList();
        allowedLinks.UnionWith(targets.Concat(details).Select(target => new Uri(target.Url).GetLeftPart(UriPartial.Path).TrimEnd('/')));
        const int pageBudget = 20;
        var limited = sourceLimited || targets.Count + details.Count > pageBudget;
        // Home page first, then reserve room for the newest detail samples, then fill with menu pages.
        var reservedDetails = details.Take(pageBudget - 1).ToList();
        targets = targets.Take(Math.Max(1, pageBudget - reservedDetails.Count)).Concat(reservedDetails).Take(pageBudget).ToList();
        return new(websiteId, PublicPageChecks.Stamp(targets, features.Concat(allowedLinks)) + (functionScan ? "-functions-v3" : "-resources"), targets, limited, null)
        { AllowedLinks = allowedLinks, EnabledFeatures = features, Notice = notice };
    }

    private async Task<PublicPlan> SitemapPlanAsync(long websiteId, string? orgName, Uri root, List<string> urls, HashSet<string> features,
        HashSet<string> allowedLinks, Dictionary<string, string> menuTitles, CancellationToken token)
    {
        var limited = urls.Count > SitemapPageLimit;
        var parsed = urls.Take(SitemapPageLimit).Select(url =>
            (Url: url, Ok: PublicUrlRules.TryParse(url, out var target), Target: target)).ToList();
        HashSet<long> Ids(PublicUrlKind kind) => parsed.Where(row => row.Ok && row.Target.Kind == kind && row.Target.Id is > 0)
            .Select(row => row.Target.Id!.Value).ToHashSet();
        var productIds = Ids(PublicUrlKind.Product);
        var articleIds = Ids(PublicUrlKind.Article);
        var certificateIds = Ids(PublicUrlKind.TechnicalCertificate);
        var products = productIds.Count == 0 ? new() : await db.Prods.AsNoTracking()
            .Where(row => row.FK_WebsiteId == websiteId && productIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Title, token);
        var articles = articleIds.Count == 0 ? new() : await db.Article.AsNoTracking()
            .Where(row => row.FK_WebsiteId == websiteId && articleIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Title, token);
        var certificates = certificateIds.Count == 0 ? new() : await db.TechnicalCertificates.AsNoTracking()
            .Where(row => row.FK_WebsiteId == websiteId && certificateIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Title, token);
        string Title(string url, bool ok, PublicUrlTarget target)
        {
            var path = new Uri(url).GetLeftPart(UriPartial.Path).TrimEnd('/');
            if (!ok) return menuTitles.GetValueOrDefault(path) ?? "網站頁面";
            var id = target.Id ?? 0;
            return target.Kind switch
            {
                PublicUrlKind.Home => "首頁",
                PublicUrlKind.Product => "商品：" + (products.GetValueOrDefault(id) ?? "#" + id),
                PublicUrlKind.Article => "文章：" + (articles.GetValueOrDefault(id) ?? "#" + id),
                PublicUrlKind.TechnicalCertificate => "技術證照：" + (certificates.GetValueOrDefault(id) ?? "#" + id),
                _ => menuTitles.GetValueOrDefault(path) ?? target.RouterName ?? "網站頁面"
            };
        }
        var targets = parsed.Select(row => new PublicTarget(Title(row.Url, row.Ok, row.Target), row.Url)).ToList();
        // Sitemap pages are public by definition: links to them and to their detail kinds may be checked.
        allowedLinks.UnionWith(targets.Select(target => new Uri(target.Url).GetLeftPart(UriPartial.Path).TrimEnd('/')));
        foreach (var kind in parsed.Where(row => row.Ok && row.Target.Id is > 0).Select(row => row.Target.Kind).Distinct())
            allowedLinks.Add("detail-prefix:" + new Uri(root, PublicUrlRules.DetailPrefix(orgName, kind)).AbsoluteUri);
        // Titles are display-only; the stamp follows the URL list so a renamed product does not abort a long run.
        var stamp = PublicPageChecks.Stamp(targets.Select(target => target with { Title = "" }), features.Concat(allowedLinks)) + "-sitemap";
        return new(websiteId, stamp, targets, limited, null)
        { AllowedLinks = allowedLinks, EnabledFeatures = features, FromSitemap = true };
    }

}
