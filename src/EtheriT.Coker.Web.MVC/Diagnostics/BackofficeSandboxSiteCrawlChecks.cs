using System.Net;
using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using HtmlAgilityPack;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task SiteOldUrls(BackofficeSandbox sandbox, CancellationToken token)
    {
        var db = sandbox.Db;
        var user = sandbox.Services.GetRequiredService<LoginUserData>();
        var site = await user.GetWebsiteId();
        var org = await db.Websites.Where(x => x.Id == site).Select(x => x.OrgName).SingleAsync(token);
        var menu = new WebMenu { FK_WebsiteId = site, RouterName = "about", Visible = true };
        db.WebMenus.Add(menu);
        var file = new EtheriT.Coker.Core.Models.FileUpload
        {
            FK_WebsiteId = site, DownloadFileName = "/upload/new.pdf", ContentType = "application/pdf", OriginalFileName = "new.pdf",
            GuidKey = FileUploadAppService.CreateCanvasImageSourceKey(site, "https://example.org/reused.pdf")
        };
        db.FileUploads.Add(file);
        var article = new Article { FK_WebsiteId = site, Title = "A", permanent = true };
        var product = new Prod { FK_WebsiteId = site, Title = "P", Introduction = "", Description = "", permanent = true };
        db.Article.Add(article);
        db.Prods.Add(product);
        await db.SaveChangesAsync(token);
        const string host = "https://example.org";
        string[] paths = ["/about.php?id=3", "/?page=about", "/news.php", "/list?a=A&b=2"];
        for (var i = 0; i < 2; i++)
        {
            var result = new SiteLayoutResult { SourceUrl = host };
            foreach (var path in paths)
                result.ImportedMenus.Add(new ImportedSiteMenu(menu.Id, null, "A", "A", host + path, "about", default));
            foreach (var path in new[] { "/old.jpg", "/old.pdf", "/upload/doc.pdf" })
                result.OldUrls.File(new Uri(host + path), file.Id);
            result.OldUrls.File(new Uri("https://elsewhere.org/image.jpg"), file.Id);
            result.OldUrls.ReuseFiles(HtmlNode.CreateNode("<a href='/reused.pdf'>PDF</a>"), new Uri(host));
            SiteCrawlHtml.RegisterDetail(result, new Uri(host + "/story"), new Uri(host + "/news.php"), false, article.Id);
            SiteCrawlHtml.RegisterDetail(result, new Uri(host + "/p?id=X&sub_id=1"), null, true, product.Id);
            SiteCrawlHtml.RegisterDetail(result, new Uri(host + "/mixed?id=X&sub_id=1"), null, false, article.Id);
            SiteCrawlHtml.RegisterDetail(result, new Uri(host + "/mixed?id=X&sub_id=2"), null, true, product.Id);
            await result.OldUrls.FlushAsync(db, user, site, result, true);
        }
        Require(await db.SiteOldUrls.CountAsync(x => x.FK_WebsiteId == site, token) == 12 && await db.SiteOldUrls.AnyAsync(x => x.FK_WebsiteId == site
            && x.OriginalUrl == host + "/reused.pdf" && x.TargetId == file.Id, token), "Duplicate, external or missing reused URL.");
        Task<SiteOldUrl?> Find(string path) => OldUrlRedirect.FindAsync(db, site, new Uri(host + path), token);
        var row = await Find(paths[0]) ?? throw new InvalidOperationException("Missing imported URL.");
        Task<string?> Route() => OldUrlRedirect.DestinationAsync(db, site, row, token);
        Require(await Route() == $"/{org}/about", "Wrong menu.");
        menu.RouterName = "changed";
        await db.SaveChangesAsync(token);
        Require(await Route() == $"/{org}/changed" && await Find("/") == null && await Find("/?page=about") != null
            && await Find("/news.php?page=2") != null && await Find("/news.php?page=about") == null
            && await Find("/list?a=a&b=2") == null && await Find("/missing") == null, "Wrong route or page fallback.");
        Require(await OldUrlRedirect.FindAsync(db, site, new Uri("http://www.example.org/LIST?B=2&utm_a=1&A=A#x"), token) != null
            && await OldUrlRedirect.FindAsync(db, site, new Uri("https://en.example.org/list?a=A&b=2"), token) == null
            && await OldUrlRedirect.FindAsync(db, site + 1, new Uri(row.OriginalUrl), token) == null, "Wrong URL scope.");
        foreach (var path in new[] { "/old.jpg", "/old.pdf", "/upload/doc.pdf" })
            Require(await Find(path) is { } link && await OldUrlRedirect.DestinationAsync(db, site, link, token) == "/upload/new.pdf", "Wrong file.");
        Require(await Find("/story") is { } story
            && await OldUrlRedirect.DestinationAsync(db, site, story, token) == $"/{org}/changed/article/{article.Id}"
            && await Find("/p?id=X&au_id=8") is { } item
            && await OldUrlRedirect.DestinationAsync(db, site, item, token) == $"/{org}/search/product/{product.Id}"
            && await Find("/other?id=X") == null && await Find("/mixed?id=X") == null, "Wrong detail fallback.");
        var website = await db.Websites.SingleAsync(x => x.Id == site, token);
        var defaultUrl = website.DefaultUrl;
        website.DefaultUrl = "https://new.example.org/";
        await db.SaveChangesAsync(token);
        Task<OldUrlPage> List(string? keyword, OldUrlKind? kind, int page = 1) => OldUrlRedirect.ListAsync(db, site, keyword, kind, page, token);
        Require(await List(null, null, 99) is { Total: 12, Page: 1, PageCount: 1, Rows.Count: 12 }
            && await List("ABOUT.php", OldUrlKind.Menu) is { Total: 1 } found
            && found.Rows[0] == new OldUrlRow(host + paths[0], "Menu", $"https://new.example.org/{org}/changed")
            && (await List(null, OldUrlKind.File)).Rows.All(x => x.NewUrl == "https://new.example.org/upload/new.pdf")
            && (await OldUrlRedirect.ListAsync(db, site + 1, null, null, 1, token)).Total == 0, "Wrong old URL list.");
        website.DefaultUrl = defaultUrl;
        menu.RemovedFromShelves = true;
        await db.SaveChangesAsync(token);
        Require(await Route() == null && (await List("about.php", null)).Rows.Single().NewUrl == null, "Unpublished destination.");
        menu.RemovedFromShelves = false;
        menu.IsDeleted = true;
        await db.SaveChangesAsync(token);
        Require(await Route() == null, "Deleted destination.");
        menu.IsDeleted = false;
        var tracked = await db.SiteOldUrls.SingleAsync(x => x.FK_WebsiteId == site && x.Id == row.Id, token);
        var plan = new SiteImportPlan();
        plan.Add(tracked).Delete = true;
        plan.ApplyDeletes(db, user, await user.GetUserId());
        await db.SaveChangesAsync(token);
        Require(await Find(paths[0]) == null, "Deleted URL matched.");
        plan = new SiteImportPlan();
        plan.Add(tracked).Values[nameof(tracked.IsDeleted)] = false;
        plan.ApplyValues(db, user, await user.GetUserId());
        await db.SaveChangesAsync(token);
        Require(await Find(paths[0]) != null && await Route() == $"/{org}/changed" && OldUrlRedirect.Permanent("301") && !OldUrlRedirect.Permanent(null)
            && !OldUrlRedirect.Permanent("308") && OldUrlRedirect.Eligible("HEAD", "/")
            && !OldUrlRedirect.Eligible("POST", "/") && !OldUrlRedirect.Eligible("GET", "/api/test"), "Restore or policy failed.");
        await ManualOldUrls(sandbox, site, org!, menu, article, product, token);
    }

    // 編輯畫面新增、刪除舊網址，以及重新匯入時保留人工設定。
    private static async Task ManualOldUrls(BackofficeSandbox sandbox, long site, string org, WebMenu menu, Article article, Prod product,
        CancellationToken token)
    {
        var db = sandbox.Db;
        var user = sandbox.Services.GetRequiredService<LoginUserData>();
        var editor = sandbox.Services.GetRequiredService<OldUrlEditor>();
        const string host = "https://example.org";
        Task<OldUrlSaveResult> Add(OldUrlKind kind, long id, string? url) => editor.SaveAsync(site, kind, id, url, null, token);
        Task<SiteOldUrl?> Find(string path) => OldUrlRedirect.FindAsync(db, site, new Uri(host + path), token);
        async Task Import(string path, long articleId)
        {
            var result = new SiteLayoutResult { SourceUrl = host };
            SiteCrawlHtml.RegisterDetail(result, new Uri(host + path), null, false, articleId);
            await result.OldUrls.FlushAsync(db, user, site, result, true);
        }

        foreach (var url in new[] { null, " ", "about.php", "//example.org/a", "ftp://example.org/a", "https://other.org/a", "/api/test" })
            Require((await Add(OldUrlKind.Article, article.Id, url)).Error != null, "Accepted an invalid old URL.");
        Require((await Add(OldUrlKind.Article, 987654321, "/hand.php")).Error != null
            && await editor.ListAsync(site, OldUrlKind.Article, 987654321, token) == null
            && await editor.ListAsync(site + 1, OldUrlKind.Article, article.Id, token) == null, "Accepted a target outside this site.");

        // 只填路徑會補舊站網域；沿用同一篇文章已有的列表路徑。
        Require(await Add(OldUrlKind.Article, article.Id, "/hand.php?id=9#top") is { Error: null, Warning: null }
            && await Find("/hand.php?id=9&utm_source=x") is { IsManual: true, DetailHash: null } hand && hand.OriginalUrl == host + "/hand.php?id=9"
            && await OldUrlRedirect.DestinationAsync(db, site, hand, token) == $"/{org}/changed/article/{article.Id}"
            && (await Add(OldUrlKind.Article, article.Id, host + "/HAND.php?id=9")).Error != null
            && (await Add(OldUrlKind.Product, product.Id, "/hand.php?id=9")).Error?.Contains("文章「A」") == true, "Wrong manual old URL.");
        Require((await Add(OldUrlKind.Menu, menu.Id, "/changed")).Warning != null, "Missing existing page warning.");

        var other = new Article { FK_WebsiteId = site, Title = "B", permanent = true };
        db.Article.Add(other);
        await db.SaveChangesAsync(token);
        await Import("/hand.php?id=9", other.Id);
        Require((await Find("/hand.php?id=9"))?.TargetId == article.Id, "Reimport replaced a manual old URL.");

        // 人工刪除後重新匯入不會加回來，也不能刪別筆資料的對照。
        var row = (await editor.ListAsync(site, OldUrlKind.Article, article.Id, token))!.Single(x => x.OldUrl == host + "/hand.php?id=9");
        Require((await editor.DeleteAsync(site, OldUrlKind.Product, product.Id, long.Parse(row.Id), token)).Error != null
            && (await editor.DeleteAsync(site, OldUrlKind.Article, article.Id, long.Parse(row.Id), token)).Error == null, "Wrong old URL delete.");
        await Import("/hand.php?id=9", article.Id);
        Require(await Find("/hand.php?id=9") == null, "Reimport restored a manually deleted old URL.");

        // 目的地已刪除：可以改到別的地方，匯入也會接手。
        Require((await Add(OldUrlKind.Article, article.Id, "/hand.php?id=9")).Error == null
            && (await Add(OldUrlKind.Article, article.Id, "/hand.php?id=10")).Error == null, "Could not add the old URL again.");
        article.IsDeleted = true;
        await db.SaveChangesAsync(token);
        await Import("/hand.php?id=9", other.Id);
        Require(await Find("/hand.php?id=9") is { IsManual: false } taken && taken.TargetId == other.Id
            && (await Add(OldUrlKind.Product, product.Id, "/hand.php?id=10")).Error == null
            && (await Find("/hand.php?id=10"))?.Kind == OldUrlKind.Product, "A deleted destination kept its old URL.");

        // 編輯：換成新的舊網址，原本的不再跳轉，重新匯入也不會加回來；別人的舊網址不能搶，失敗時維持原樣。
        var edited = (await Find("/hand.php?id=9"))!;
        Task<OldUrlSaveResult> Edit(string url, long id) => editor.SaveAsync(site, OldUrlKind.Article, other.Id, url, id, token);
        Require((await Edit("/hand.php?id=10", edited.Id)).Error != null && await Find("/hand.php?id=9") != null
            && (await Edit("/HAND.php?id=9", edited.Id)).Error == null && (await Find("/hand.php?id=9"))?.Id == edited.Id
            && (await Edit("/edited.php", edited.Id)).Error == null && (await Edit("/again.php", edited.Id)).Error != null, "Wrong old URL edit.");
        await Import("/hand.php?id=9", other.Id);
        Require(await Find("/hand.php?id=9") == null && (await Find("/edited.php"))?.TargetId == other.Id, "Edited old URL came back.");
    }

    private static async Task SiteCrawlRemovals(BackofficeSandbox sandbox, CancellationToken token)
    {
        Require(SiteCrawlRemovalService.IsDeletedStatus(HttpStatusCode.NotFound)
            && SiteCrawlRemovalService.IsDeletedStatus(HttpStatusCode.Gone)
            && !SiteCrawlRemovalService.IsDeletedStatus(HttpStatusCode.OK)
            && !SiteCrawlRemovalService.IsDeletedStatus(HttpStatusCode.Forbidden)
            && !SiteCrawlRemovalService.IsDeletedStatus(HttpStatusCode.Redirect)
            && !SiteCrawlRemovalService.IsDeletedStatus(null), "Only 404 and 410 may confirm a deleted page.");
        Require(SiteCrawlRemovalService.IsSectionRemoval(1, false)
            && !SiteCrawlRemovalService.IsSectionRemoval(0, false)
            && !SiteCrawlRemovalService.IsSectionRemoval(1, true), "An empty or matching section incorrectly confirmed removal.");

        var config = JObject.Parse("""{"custom":4,"sliders":[{"DesktopImage":"/gone.png","Enabled":true},{"DesktopImage":"/still.png","Enabled":true}]}""");
        Require(SiteCrawlRemovalService.DisableSlider(config, "/gone.png")
            && (bool?)config["sliders"]?[0]?["Enabled"] == false
            && (bool?)config["sliders"]?[1]?["Enabled"] == true
            && (int?)config["custom"] == 4
            && !SiteCrawlRemovalService.DisableSlider(config, "/missing.png"), "Slider disable changed the wrong item or discarded configuration.");
        var duplicate = JObject.Parse("""{"Sliders":[{"DesktopImage":"/duplicate.png","Enabled":true},{"DesktopImage":"/duplicate.png","Enabled":true}]}""");
        Require(!SiteCrawlRemovalService.DisableSlider(duplicate, "/duplicate.png")
            && (bool?)duplicate["Sliders"]?[0]?["Enabled"] == true, "Ambiguous image paths must not change the slider.");

        var root = sandbox.Services.GetRequiredService<IUploadPathResolver>().GetRootPath("diagnostics");
        var paths = new UploadPathResolver(Options.Create(new VirtualDirectory { UploadRoots = new() { ["fixture"] = root } }));
        System.IO.Directory.CreateDirectory(Path.Combine(root, "first"));
        System.IO.Directory.CreateDirectory(Path.Combine(root, "second"));
        var store = new SiteCrawlPendingStore(paths);
        var article = new SiteCrawlRemovalItem("1", "Article", "已刪除", "https://example.invalid/article", 5, null);
        var marquee = new SiteCrawlRemovalItem("2", "Marquee", "沒掃到", null, 6, null);
        await store.WriteRemovalsAsync("first", new(21, [article], [marquee]));
        var batch = await store.ReadRemovalsAsync("first", 21, token);
        Require(batch.Removed.SequenceEqual([article]) && batch.NotScanned.SequenceEqual([marquee])
            && (await store.ReadRemovalsAsync("first", 22, token)).Removed.Length == 0
            && (await store.ReadRemovalsAsync("second", 21, token)).Removed.Length == 0,
            "Removal evidence was mixed across statuses, tasks, or sites.");
    }

    private static async Task SiteCrawlConflicts(BackofficeSandbox sandbox, CancellationToken token)
    {
        var root = sandbox.Services.GetRequiredService<IUploadPathResolver>().GetRootPath("diagnostics");
        var paths = new UploadPathResolver(Options.Create(new VirtualDirectory { UploadRoots = new() { ["fixture"] = root } }));
        System.IO.Directory.CreateDirectory(Path.Combine(root, "first"));
        System.IO.Directory.CreateDirectory(Path.Combine(root, "second"));
        var store = new SiteCrawlPendingStore(paths);
        var item = new SiteCrawlPendingItem(21, SiteCrawlConflictKind.Menu, 5, "Menu|example.invalid/page",
            "https://example.invalid/page", "/first/page", "匯入頁面", "source", "<p>來源</p>", "",
            SiteCrawlFingerprint.ComputeWritten("<p>新站</p>", ""), SiteCrawlFingerprint.ComputeWritten("<p>草稿</p>", ""));
        await store.WriteAsync("first", item);
        var saved = (await store.ReadAsync("first", 21, token)).Single();
        Require(saved == item && saved.Id == "Menu-5", "The staged conflict did not preserve the original payload and fingerprints.");
        Require((await store.ReadAsync("first", 22, token)).Count == 0
            && (await store.ReadAsync("second", 21, token)).Count == 0, "A different task or site could see the pending item.");
        Require(saved.Matches("<p>新站</p>", "", "<p>草稿</p>", "")
            && !saved.Matches("<p>再改過的發布內容</p>", "", "<p>草稿</p>", "")
            && !saved.Matches("<p>新站</p>", "", "<p>草稿</p>", "a{color:red}"),
            "Published or draft changes after import did not invalidate the pending overwrite.");

        var statePath = Path.Combine(root, "first", "_crawl", "import-state.json");
        var originalHash = SiteCrawlFingerprint.ComputeWritten("<p>匯入原稿</p>", "");
        var source = new Uri(item.SourceUrl);
        var stateStore = new SiteCrawlStateStore(paths);
        var initialState = await stateStore.LoadAsync("first", source, token);
        await initialState.RecordTargetAsync(item.StateKey, item.NewId, source, item.Title, created: true);
        var contents = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(statePath, token))!;
        var initialItem = contents["items"]![item.StateKey]!;
        initialItem["writtenHash"] = originalHash;
        initialItem["writtenDraftHash"] = originalHash;
        initialItem["hasVerifiedContentBaseline"] = true;
        initialItem["sourceHash"] = "first-source";
        await File.WriteAllTextAsync(statePath, contents.ToJsonString(), token);
        var updated = await stateStore.LoadAsync("first", source, token);
        updated.RememberConflict(item.StateKey, item.NewId, source, item.Title, "second-source");
        await updated.SaveAsync();
        using (var savedState = JsonDocument.Parse(await File.ReadAllTextAsync(statePath, token)))
        {
            var entry = savedState.RootElement.GetProperty("items").GetProperty(item.StateKey);
            var observedSource = entry.GetProperty("sourceHash").GetString();
            var savedHash = entry.GetProperty("writtenHash").GetString();
            var savedDraftHash = entry.GetProperty("writtenDraftHash").GetString();
            Require(observedSource == "second-source" && savedHash == originalHash && savedDraftHash == originalHash
                && entry.GetProperty("hasVerifiedContentBaseline").GetBoolean(),
                "Observing a conflict replaced the last written baseline.");
            Require(SiteCrawlReimport.Decide("second-source", observedSource, savedHash, "<p>手改</p>", "", false,
                    "<p>手改</p>", "", savedDraftHash) == SiteCrawlImportDecision.Unchanged
                && SiteCrawlReimport.Decide("third-source", observedSource, savedHash, "<p>手改</p>", "", false,
                    "<p>手改</p>", "", savedDraftHash) == SiteCrawlImportDecision.Conflict,
                "Keeping a conflict should skip the same source and protect the edit at the next source change.");
        }

        var siteId = await sandbox.Services.GetRequiredService<LoginUserData>().GetWebsiteId();
        var site = await sandbox.Db.Websites.SingleAsync(website => website.Id == siteId, token);
        sandbox.Db.WebMenus.AddRange(
            new WebMenu { Id = 5, FK_WebsiteId = site.Id, RouterName = "新路徑" },
            new WebMenu { Id = 6, FK_WebsiteId = site.Id + 1, RouterName = "other-site" });
        await sandbox.Db.SaveChangesAsync(token);

        var pending = sandbox.Services.GetRequiredService<SiteCrawlPendingStore>();
        await pending.WriteAsync(site.OrgName, item);
        await pending.WriteAsync(site.OrgName, item with { NewId = 6 });
        await pending.WriteAsync(site.OrgName, item with { Kind = SiteCrawlConflictKind.Article, NewId = 7 });
        await pending.WriteAsync(site.OrgName, item with { Kind = SiteCrawlConflictKind.Product, NewId = 8 });
        await pending.WriteAsync(site.OrgName, item with { Kind = SiteCrawlConflictKind.Footer, NewId = 9 });
        var service = sandbox.Services.GetRequiredService<SiteCrawlConflictService>();
        var links = (await service.ListAsync(21, token)).ToDictionary(x => x.Id, x => x.NewUrl);
        var currentRoute = Uri.EscapeDataString("新路徑");
        Require(links["Menu-5"] == $"https://example.invalid/diagnostics/{currentRoute}"
            && links["Menu-6"] == null
            && links["Article-7"] == "https://example.invalid/diagnostics/search/article/7"
            && links["Product-8"] == "https://example.invalid/diagnostics/search/product/8"
            && links["Footer-9"] == "https://example.invalid/diagnostics/Home",
            "Conflict links must use the current site's public routes and the mapped target, not the stored route.");

        site.DefaultUrl = "https://example.invalid/public/diagnostics/";
        await sandbox.Db.SaveChangesAsync(token);
        var menu = (await service.ListAsync(21, token)).Single(x => x.Id == "Menu-5");
        Require(menu.NewUrl == $"https://example.invalid/public/diagnostics/{currentRoute}",
            "A website prefix was duplicated or the public base path was lost.");
    }

    private static async Task SiteCrawlState(BackofficeSandbox sandbox, CancellationToken token)
    {
        var root = sandbox.Services.GetRequiredService<IUploadPathResolver>().GetRootPath("diagnostics");
        var paths = new UploadPathResolver(Options.Create(new VirtualDirectory { UploadRoots = new() { ["fixture"] = root } }));
        var firstRoot = System.IO.Directory.CreateDirectory(Path.Combine(root, "first")).FullName;
        var secondRoot = System.IO.Directory.CreateDirectory(Path.Combine(root, "second")).FullName;
        var firstPath = Path.Combine(firstRoot, "_crawl", "import-state.json");
        var secondPath = Path.Combine(secondRoot, "_crawl", "import-state.json");
        var store = new SiteCrawlStateStore(paths);
        var source = new Uri("https://www.example.invalid/old");
        var sameSource = new Uri("https://example.invalid/old");
        var otherSource = new Uri("https://other.invalid/old");
        const string menuKey = "Menu|www.example.invalid/old";
        const string detailKey = "Article|example.invalid|1";

        var first = await store.LoadAsync("first", source, token);
        await first.RecordTargetAsync(menuKey, 12, source, "頁面", created: true);
        Require(File.Exists(firstPath) && !File.Exists(firstPath + ".tmp"), "The new ID was not immediately persisted.");
        using (var json = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath, token)))
        {
            var item = json.RootElement.GetProperty("items").GetProperty(menuKey);
            Require(item.GetProperty("sourceUrl").GetString() == source.AbsoluteUri
                && item.GetProperty("sourceTitle").GetString() == "頁面"
                && item.GetProperty("sourceHash").ValueKind == JsonValueKind.Null,
                "The source identity or the incomplete fingerprint state was lost.");
        }
        await first.RecordTargetAsync(detailKey, 34, source, "文章", created: false);
        using (var json = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath, token)))
            Require(!json.RootElement.GetProperty("items").TryGetProperty(detailKey, out _), "An existing ID was not batched.");
        await first.SaveAsync();
        Require(File.Exists(firstPath + ".bak"), "The previous JSON was not retained.");
        var original = await File.ReadAllTextAsync(firstPath, token);

        var rejected = false;
        try { await store.LoadAsync("first", otherSource, token); }
        catch (SiteCrawlSourceMismatchException ex) { rejected = ex.Message.Contains("_crawl", StringComparison.Ordinal); }
        Require(rejected && original == await File.ReadAllTextAsync(firstPath, token), "The other source replaced the first site's records.");
        var second = await store.LoadAsync("second", otherSource, token);
        await second.RecordTargetAsync(menuKey, 56, otherSource, "第二站", created: true);
        Require(File.Exists(secondPath) && original == await File.ReadAllTextAsync(firstPath, token), "The site paths were not isolated.");

        await File.WriteAllTextAsync(firstPath, "{", token);
        var recovered = await store.LoadAsync("first", sameSource, token);
        await recovered.RecordTargetAsync(detailKey, 78, sameSource, "恢復", created: true);
        using (var json = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath, token)))
        {
            var items = json.RootElement.GetProperty("items");
            Require(items.GetProperty(menuKey).GetProperty("newId").GetInt64() == 12
                && items.GetProperty(detailKey).GetProperty("newId").GetInt64() == 78, "Backup recovery lost a persisted ID.");
        }
        using (var backup = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath + ".bak", token)))
            Require(backup.RootElement.GetProperty("items").TryGetProperty(menuKey, out _), "The corrupt primary replaced the backup.");
        await File.WriteAllTextAsync(firstPath, "{", token);
        await File.WriteAllTextAsync(firstPath + ".bak", "{}", token);
        var fresh = await store.LoadAsync("first", otherSource, token);
        await fresh.RecordTargetAsync(detailKey, 90, otherSource, "重建", created: true);
        using (var json = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath, token)))
            Require(!json.RootElement.GetProperty("items").TryGetProperty(menuKey, out _), "Invalid state was carried into a new import.");

        using var redirectClient = new HttpClient(new SiteCrawlRedirectFixture(sameSource, source));
        var crawler = new SiteCrawlHttp(new SiteCrawlHttpFixture(redirectClient));
        var redirected = await crawler.GetAsync(sameSource, sameSource.IdnHost, false, 1024, token);
        using var redirectedContent = redirected.Content;
        Require(redirected.Url == source && redirectedContent.Length > 0
            && SiteCrawlHttp.IsAllowed(sameSource, source.IdnHost)
            && !SiteCrawlHttp.IsAllowed(otherSource, source.IdnHost)
            && !SiteCrawlHttp.IsAllowed(new Uri("https://news.example.invalid/old"), source.IdnHost)
            && !SiteCrawlHttp.IsAllowed(new Uri("https://www.example.invalid:444/old"), source.IdnHost),
            "The www redirect must be followed without allowing other hosts or ports.");

        var page = HtmlNode.CreateNode("<div><p>內容</p><span id='list_ctrl'>雜訊</span></div>");
        var samePage = HtmlNode.CreateNode("<div> <!--忽略--> <p> 內容 </p> </div>");
        var date = new DateTime(2026, 1, 2);
        var hash = SiteCrawlFingerprint.ComputeSource(page, "標題", date, "摘要", "https://example.invalid/image.png");
        Require(hash.Length == 64
            && hash == SiteCrawlFingerprint.ComputeSource(samePage, "標題", date, "摘要", "https://example.invalid/image.png")
            && hash != SiteCrawlFingerprint.ComputeSource(page, "新標題", date, "摘要", "https://example.invalid/image.png")
            && hash != SiteCrawlFingerprint.ComputeSource(page, "標題", date.AddDays(1), "摘要", "https://example.invalid/image.png")
            && hash != SiteCrawlFingerprint.ComputeSource(page, "標題", date, "新摘要", "https://example.invalid/image.png")
            && hash != SiteCrawlFingerprint.ComputeSource(page, "標題", date, "摘要", "https://example.invalid/other.png"),
            "The source fingerprint did not normalize markup or detect a metadata change.");
        Require(SiteCrawlFingerprint.ComputeWritten("&lt;p&gt;內容&lt;/p&gt;", "p{color:red}")
            != SiteCrawlFingerprint.ComputeWritten("&lt;p&gt;內容&lt;/p&gt;", "p{color:blue}"),
            "A CSS-only change did not change the stored content fingerprint.");

        var firstList = HtmlNode.CreateNode("""
            <div><p>分類介紹</p><form><input type="hidden" name="token" value="134274"></form>
            <div id="moduleCont"><a href="/page-a">甲</a><a href="/page-b">乙</a></div></div>
            """);
        var sameList = HtmlNode.CreateNode("""
            <div><p>分類介紹</p><form><input type="hidden" name="token" value="471293"></form>
            <div id="moduleCont"><a href="/page-b">乙</a><a href="/page-a">甲</a></div></div>
            """);
        var changedIntro = sameList.CloneNode(true);
        changedIntro.SelectSingleNode("./p").InnerHtml = "新介紹";
        var listHash = SiteCrawlFingerprint.ComputeListSource(firstList, "商品", "product", out var intro);
        Require(listHash == SiteCrawlFingerprint.ComputeListSource(sameList, "商品", "product", out _)
            && listHash != SiteCrawlFingerprint.ComputeListSource(changedIntro, "商品", "product", out _)
            && listHash != SiteCrawlFingerprint.ComputeListSource(firstList, "商品", "article", out _)
            && intro?.SelectSingleNode(".//*[@id='moduleCont']") == null && intro?.InnerText.Contains("分類介紹") == true,
            "A transient token or listing order changed the directory fingerprint, or a real introduction change was ignored.");
        var tokenA = HtmlNode.CreateNode("<div><input type='hidden' name='token' value='1'><input type='text' name='query' value='A'></div>");
        var tokenB = HtmlNode.CreateNode("<div><input type='hidden' name='token' value='2'><input type='text' name='query' value='A'></div>");
        var tokenC = HtmlNode.CreateNode("<div><input type='hidden' name='token' value='2'><input type='text' name='query' value='B'></div>");
        Require(SiteCrawlFingerprint.ComputeSource(tokenA, "快照") == SiteCrawlFingerprint.ComputeSource(tokenB, "快照")
            && SiteCrawlFingerprint.ComputeSource(tokenB, "快照") != SiteCrawlFingerprint.ComputeSource(tokenC, "快照"),
            "Snapshot fingerprints must ignore the hidden search token and keep regular input changes.");
        SiteCrawlVideoLinks();

        // 完成畫面只顯示數量，要和寫進匯入紀錄的筆數一致（含超過上限時補的那一筆）。
        var counted = new SiteLayoutResult();
        counted.AddError("錯誤");
        for (var i = 0; i < 600; i++) counted.AddWarning("警告");
        var entries = counted.Logs.Drain();
        Require(counted.LoggedErrors == 1 && counted.LoggedWarnings == 500
            && entries.Count(x => x.Level == EtheriT.Coker.Application.Shared.Dto.enumType.ImportLogLevelEnum.Warning) == counted.LoggedWarnings
            && JObject.Parse(counted.Serialize())["loggedWarnings"]?.Value<int>() == 500,
            "Import summary counts must match the entries written to the import log.");
    }

    // 影片連結只換縮圖，舊站的標題與日期要留著；第二支模擬縮圖抓不到，清理時 <img> 已被拿掉。
    private static void SiteCrawlVideoLinks()
    {
        static string Link(string id) => $"""
            <a href="#window" link="https://www.youtube.com/embed/{id}?autohide=1" title="影片{id}" class="mediaItem"><div class="row">
            <div class="thumb"><img src="/{id}.jpg"></div><div class="text"><div class="menu_title">影片{id}</div><div>2017-07-18</div></div></div></a>
            """;
        var page = HtmlNode.CreateNode($"<div>{Link("UVYn8FmMbPc")}{Link("usP4K0efg3A")}</div>");
        var videos = SiteCrawlHtml.TakeVideoLinks(page, new Uri("https://example.invalid/"));
        videos[1].Link.SelectSingleNode(".//img").Remove();
        foreach (var video in videos) SiteCrawlHtml.ReplaceWithVideoFrame(video);
        var saved = HtmlNode.CreateNode(page.OuterHtml);
        var items = saved.SelectNodes("./div[@class='mediaItem']");
        Require(items?.Count == 2 && saved.SelectSingleNode(".//a") == null
            && items.All(item => item.SelectNodes(".//div[@class='thumb']/div[@class='YTmodal_frame']/button/img[@src]")?.Count == 1
                && item.SelectSingleNode(".//div[@class='text']/div[@class='menu_title']")?.InnerText.StartsWith("影片") == true
                && item.SelectSingleNode(".//div[@class='text']/div[2]")?.InnerText == "2017-07-18"),
            "Imported video links must keep the source title and date beside the thumbnail.");

        static string? Keep(string url) => SiteCrawlHtml.KeepExternalImage(new Uri(url), new Uri("https://www.example.invalid/tw/"));
        Require(Keep("http://mail.google.com/mail/e/1f917") == "https://mail.google.com/mail/e/1f917"
            && Keep("https://img.youtube.com/vi/a/mqdefault.jpg?a=1&b=2") == "https://img.youtube.com/vi/a/mqdefault.jpg?a=1&b=2"
            && Keep("https://example.invalid/upload/a.png") == null && Keep("https://evilgoogle.com/a.png") == null
            && Keep("https://mail.google.com:8443/a.png") == null,
            "Only images the public site allows may keep their external address.");
    }

    private static void SiteCrawlDuplicateArticles()
    {
        static SiteLayoutScanner.LayoutPage Page(string id, string title, string body, int subId = 81) =>
            new(new Uri($"https://example.invalid/tw/index.asp?sub_id={subId}&id={id}"),
                null, null, HtmlNode.CreateNode($"<div id='cont' sub_id='{subId}' menu_id='{id}'><h2>{title}</h2><img src='/upload/{id}.png' alt='{id}'>{body}"
                    + $"<div class='contItem' menuId='{id}'><div id='cockerObjmenu-8{id}'><a href='#cockerObjmenu-8{id}'></a><iframe src='https://maps.example/?q=a'></iframe></div></div><div id='list_ctrl'><a href='?id=9{id}'>上一則</a></div></div>"),
                Article: new SiteArticleInfo(id, title), Title: title);
        static SiteArticleImporter.Membership Member(int day, int order, long tag) =>
            new([tag], new DateTime(2026, 12, day), null, null, new Uri("https://example.invalid/tw/index.asp?sub_id=81"),
                new Uri("https://example.invalid/"), Order: order);
        static Dictionary<string, SiteLayoutScanner.LayoutPage> Pages(params SiteLayoutScanner.LayoutPage[] pages) =>
            pages.ToDictionary(page => page.Article!.Key);
        static string Key(string id) => "Article|example.invalid|" + id;

        const string job = "<p>薪37000以上</p>";
        var pages = Pages(Page("1", "倉管", job), Page("2", "倉管", job, 82), Page("3", "倉管", job),
            Page("4", "倉管", "<p>薪40000以上</p>"), Page("5", "司機", job), Page("6", "相簿", ""), Page("7", "相簿", ""));
        var members = new Dictionary<string, SiteArticleImporter.Membership>
        {
            ["1"] = Member(1, 0, 10), ["2"] = Member(18, 2, 20), ["3"] = Member(18, 1, 10)
        };
        var groups = SiteArticleImporter.MergeDuplicates(pages, members);
        Require(pages.Keys.Order().SequenceEqual(["3", "4", "5", "6", "7"]) && groups.Duplicates.Count == 1
            && groups.Duplicates["3"].Select(page => page.Article!.Key).SequenceEqual(["2", "1"])
            && members["3"].TagIds.SetEquals([10, 20]) && members["3"].MergedTagIds!.SetEquals([20])
            && !groups.Hashes.ContainsKey("6"),
            "Reposted articles were not merged into the newest one, or different or photo-only articles were merged.");

        static SiteCrawlImportState State(params (string Id, long NewId, string? Hash)[] items) => new("unused",
            new SiteCrawlState(1, "example.invalid", null, items.ToDictionary(x => Key(x.Id), x => new SiteCrawlStateItem(
                x.NewId, "source", "written", null, DateTimeOffset.UtcNow, null, null, ContentHash: x.Hash))), false, true);

        var grouped = State(("1", 41, null));
        SiteArticleImporter.ReuseImported(pages, groups, [41], grouped);
        Require(grouped.Find(Key("3")) is { NewId: 41, WrittenHash: "written" } && grouped.Find(Key("1")) == null,
            "An imported duplicate was not reused.");
        var reposted = State(("old", 42, groups.Hashes["4"]));
        SiteArticleImporter.ReuseImported(pages, groups, [42], reposted);
        Require(reposted.Find(Key("4"))?.NewId == 42, "A repost whose old page is gone did not reuse the imported article.");
        var separate = State(("1", 41, null), ("3", 43, null), ("5", 44, groups.Hashes["4"]), ("old", 45, groups.Hashes["4"]));
        SiteArticleImporter.ReuseImported(pages, groups, [41, 43, 44], separate);
        Require(separate.Find(Key("1"))?.NewId == 41 && separate.Find(Key("3"))?.NewId == 43
            && separate.Find(Key("5"))?.NewId == 44 && separate.Find(Key("4")) == null,
            "An existing mapping, a page still on the source site, or a deleted article was taken over.");
    }

    private sealed class SiteCrawlHttpFixture(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class SiteCrawlRedirectFixture(Uri from, Uri to) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri == from)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = to } });
            if (request.RequestUri == to)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<p>來源頁面</p>", System.Text.Encoding.UTF8, "text/html")
                });
            throw new InvalidOperationException("The crawler requested a URL outside the fixture.");
        }
    }

    private static void SiteCrawlReimportRules()
    {
        SiteCrawlDuplicateArticles();
        const string html = "<p>匯入內容</p>";
        const string css = "p{color:red}";
        var written = SiteCrawlFingerprint.ComputeWritten(html, css);
        Require(SiteCrawlReimport.Decide("new", "old", written, html, css, false, requiresManualReview: true)
            == SiteCrawlImportDecision.Conflict, "A legacy fingerprint was trusted on changed source content.");
        Require(SiteCrawlReimport.Decide("old", "old", written, "手動改過", css, false) == SiteCrawlImportDecision.Unchanged,
            "An unchanged source would overwrite a destination-only edit.");
        Require(SiteCrawlReimport.Decide("new", "old", written, html, css, false) == SiteCrawlImportDecision.Write,
            "An untouched destination did not accept a changed source.");
        Require(SiteCrawlReimport.Decide("new", "old", written, html, "p{color:blue}", false) == SiteCrawlImportDecision.Conflict,
            "A CSS-only destination edit did not cause a conflict.");
        Require(SiteCrawlReimport.Decide("new", null, null, html, css, true) == SiteCrawlImportDecision.Write,
            "The first import did not accept a same-title page.");
        Require(SiteCrawlReimport.Decide("new", null, null, html, css, false) == SiteCrawlImportDecision.Conflict
            && SiteCrawlReimport.Decide("new", null, null, null, css, false) == SiteCrawlImportDecision.Conflict,
            "A nonempty unmapped or interrupted target could be overwritten.");
        Require(SiteCrawlReimport.Decide("new", null, null, null, "", false) == SiteCrawlImportDecision.Write,
            "An empty later target could not be filled.");
        var importedAt = new DateTimeOffset(2026, 11, 26, 9, 55, 0, TimeSpan.FromHours(8));
        var reusedId = SiteCrawlReimport.WasRecreated(importedAt.AddDays(1).LocalDateTime, importedAt);
        Require(reusedId && SiteCrawlReimport.Decide("old", null, null, null, null, false) == SiteCrawlImportDecision.Write
            && !SiteCrawlReimport.WasRecreated(importedAt.AddDays(-1).LocalDateTime, importedAt)
            && SiteCrawlReimport.Decide("old", "old", written, null, null, false) == SiteCrawlImportDecision.Unchanged,
            "A recreated empty menu must be restored without repopulating an existing menu cleared by an editor.");
        const string draft = "<p>上次匯入的草稿</p>";
        const string manualDraft = "<p>手動修改的草稿</p>";
        var writtenDraft = SiteCrawlFingerprint.ComputeWritten(draft, css);
        Require(SiteCrawlReimport.Decide("new", "old", written, html, css, false, manualDraft, css, writtenDraft)
            == SiteCrawlImportDecision.Conflict, "A draft-only edit could be overwritten while published content matched.");
        Require(SiteCrawlReimport.Decide("old", "old", written, html, css, false, manualDraft, css, writtenDraft)
            == SiteCrawlImportDecision.Unchanged, "An unchanged source did not skip a manually edited draft.");
        Require(SiteCrawlReimport.Decide("new", "old", written, html, css, false, draft, css, writtenDraft)
            == SiteCrawlImportDecision.Write, "A matching published and draft fingerprint did not accept a changed source.");
        Require(SiteCrawlReimport.Decide("new", "old", written, html, css, false, draft, css) == SiteCrawlImportDecision.Conflict
            && SiteCrawlReimport.Decide("new", null, null, null, null, false, manualDraft) == SiteCrawlImportDecision.Conflict,
            "A missing draft baseline or draft-only content allowed a blind overwrite.");
        Require(SiteCrawlReimport.ShouldUpdate("舊站新標題", "舊站上次標題", "新站上次寫入標題", "新站上次寫入標題")
            && !SiteCrawlReimport.ShouldUpdate("舊站上次標題", "舊站上次標題", "新站上次寫入標題", "新站上次寫入標題")
            && !SiteCrawlReimport.ShouldUpdate("舊站新標題", "舊站上次標題", "人工標題", "新站上次寫入標題"),
            "The title rules did not distinguish the last observed source from the last imported title.");
        var old = new DateTime(2026, 1, 2);
        Require(SiteCrawlReimport.ShouldUpdate<DateTime?>(null, old, old, old)
            && !SiteCrawlReimport.ShouldUpdate(old.AddDays(1), old, old.AddDays(2), old)
            && !SiteCrawlReimport.ShouldUpdate("新摘要", "舊摘要", "人工摘要", "舊摘要"),
            "A source field removal or a manually edited field was handled incorrectly.");
    }
}
