using System.Collections.Concurrent;
using AutoMapper;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeBrowserChecks
{
    private static readonly HashSet<string> Pages = new(StringComparer.Ordinal)
    { "ProductManagement.ProductList", "ContentManagement.Article", "SearchManagement.CustSearch", "Page.Index" };

    public static bool Supports(string page, string? executor) =>
        (executor == "browser/page" && Pages.Contains(page)) ||
        (executor == "browser/guards" && page == "SystemDiagnostics.Backoffice") ||
        (executor == "browser/upload-feedback" && page == "Page.Index") ||
        (executor == "browser/product-list" && page == "ProductManagement.ProductList");

    public static async Task<BackofficeCheckOutcome?> ExecuteAsync(BackofficeTestPage selected, string? executor,
        BackofficeSandboxFactory factory, IMapper mapper, WebsiteLevelEnum level, IConfiguration configuration,
        IWebHostEnvironment environment, ILogger logger, PublicBrowserSession browserSession, CancellationToken token)
    {
        if (!Supports(selected.Id, executor)) return null;
        token.ThrowIfCancellationRequested();
        IBrowser browser;
        try { browser = await browserSession.GetAsync(configuration); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Backoffice diagnostics browser is unavailable");
            return new(BackofficeTestStatus.Skipped, "瀏覽器檢測目前無法啟動，請聯絡系統維護人員；此項尚未檢測。");
        }

        if (executor == "browser/guards") return await VerifyErrorDetectionAsync(browser, token);
        if (executor == "browser/upload-feedback") return await UploadFeedbackAsync(browser, environment, logger, token);
        await using var sandbox = await factory.CreateAsync(mapper, level, token, BackofficeBrowserHost.Configure);
        if (selected.Id == "ProductManagement.ProductList")
        {
            sandbox.Db.Prods.RemoveRange(await sandbox.Db.Prods.IgnoreQueryFilters()
                .Where(product => product.FK_WebsiteId == 999000001).ToListAsync(token));
            for (var index = 1; index <= 45; index++) sandbox.Db.Prods.Add(new Prod
            {
                FK_WebsiteId = 999000001, Title = $"Browser product {index:00}", ItemNo = $"BROWSER-{index:00}",
                Introduction = "Browser fixture", Description = "Browser fixture", Visible = true, permanent = true,
                NoStockManagement = true, Ser_No = index
            });
            await sandbox.Db.SaveChangesAsync(token);
        }
        var webRoot = string.IsNullOrWhiteSpace(environment.WebRootPath)
            ? Path.Combine(environment.ContentRootPath, "wwwroot") : environment.WebRootPath;
        using var host = new BackofficeBrowserHost(sandbox, selected, webRoot, logger, token);
        await using var context = await browser.NewContextAsync(new()
        {
            ViewportSize = new ViewportSize { Width = 1440, Height = 1000 },
            ServiceWorkers = ServiceWorkerPolicy.Block, AcceptDownloads = false
        });
        await context.RouteAsync("**/*", host.RouteAsync);
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(15000);
        var errors = CaptureErrors(page);
        using var cancellation = token.Register(() => { _ = ClosePageAsync(page); });
        try
        {
            var response = await page.GotoAsync($"{BackofficeBrowserHost.Origin}/{selected.Controller}/{selected.Action}",
                new() { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 45000 });
            token.ThrowIfCancellationRequested();
            if (response == null || response.Status != 200 || await page.Locator("body").InnerTextAsync() is not { Length: > 0 })
                throw new InvalidOperationException("The browser did not render the actual page.");
            var rootSelector = selected.Id switch
            {
                "ProductManagement.ProductList" => "#devProdListGrid",
                "SearchManagement.CustSearch" => "#CustSearchGrid",
                "ContentManagement.Article" => "#ContentManagementWorkspace",
                _ => "#pages"
            };
            await page.WaitForFunctionAsync("""
                selector => {
                    if (document.readyState !== 'complete' || !document.querySelector(selector)) return false;
                    if (!Array.from(document.querySelectorAll('script[type="module"][data-init-function]'))
                        .every(script => typeof window[script.dataset.initFunction] === 'function')) return false;
                    return Array.from(document.querySelectorAll('.dx-datagrid,.dx-treelist'))
                        .filter(element => element.getClientRects().length > 0).every(element => {
                            const widget = element.classList.contains('dx-treelist')
                                ? jQuery(element).dxTreeList('instance') : jQuery(element).dxDataGrid('instance');
                            const source = widget?.getDataSource();
                            return !!source && source.isLoaded() && !source.isLoading();
                        });
                }
                """, rootSelector);
            if (executor == "browser/product-list") await ProductListAsync(page, token);
            token.ThrowIfCancellationRequested();
            if (!errors.IsEmpty || host.Errors.Count > 0)
            {
                logger.LogWarning("Backoffice browser check failed for {PageId}. BrowserErrors={BrowserErrors}; HostErrors={HostErrors}",
                    selected.Id, string.Join(" | ", errors.Take(10)), string.Join(" | ", host.Errors));
                return new(BackofficeTestStatus.Failed, "頁面執行時發現錯誤或必要資源載入失敗，請聯絡系統維護人員。");
            }
            return new(BackofficeTestStatus.Passed, executor == "browser/product-list"
                ? "已在瀏覽器完成商品搜尋、排序及換頁，畫面資料符合預期。"
                : "已在瀏覽器開啟頁面並完成初始載入，未發現程式或必要資源錯誤。");
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !token.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Backoffice browser workflow failed for {PageId}. BrowserErrors={BrowserErrors}; HostErrors={HostErrors}",
                selected.Id, string.Join(" | ", errors.Take(10)), string.Join(" | ", host.Errors));
            return new(BackofficeTestStatus.Failed, "瀏覽器未能完成此項頁面操作，請聯絡系統維護人員。");
        }
        finally { token.ThrowIfCancellationRequested(); }
    }

    private static async Task ProductListAsync(IPage page, CancellationToken token)
    {
        const string grid = "#devProdListGrid";
        await page.WaitForFunctionAsync("""
            () => { const grid = window.jQuery?.('#devProdListGrid').dxDataGrid('instance');
                return grid && !grid.getDataSource().isLoading() && grid.getVisibleRows().some(row => row.rowType === 'data'); }
            """);
        // These are visible UI actions. Grid APIs below only inspect the resulting state.
        var search = page.Locator(grid + " .dx-datagrid-search-panel input");
        await search.FillAsync("Browser product 07");
        await search.PressAsync("Enter");
        await page.WaitForFunctionAsync("""
            () => { const g = jQuery('#devProdListGrid').dxDataGrid('instance'); const rows = g.getVisibleRows().filter(r => r.rowType === 'data');
                return !g.getDataSource().isLoading() && rows.length === 1 && rows[0].data.Title === 'Browser product 07'; }
            """);
        await search.FillAsync("");
        await search.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => { const g = jQuery('#devProdListGrid').dxDataGrid('instance'); return !g.getDataSource().isLoading() && g.totalCount() === 45; }");
        var titleHeader = page.Locator(grid + " .dx-header-row td").Filter(new() { HasText = "商品名稱" }).First;
        await titleHeader.ClickAsync();
        await WaitForTitleOrder(page, false);
        await titleHeader.ClickAsync();
        await WaitForTitleOrder(page, true);
        var firstKeys = await page.EvaluateAsync<long[]>("() => jQuery('#devProdListGrid').dxDataGrid('instance').getVisibleRows().filter(r => r.rowType === 'data').map(r => r.key)");
        await page.Locator(grid + " .dx-page").Filter(new() { HasText = "2" }).ClickAsync();
        await page.WaitForFunctionAsync("() => { const g = jQuery('#devProdListGrid').dxDataGrid('instance'); return g.pageIndex() === 1 && !g.getDataSource().isLoading(); }");
        var secondKeys = await page.EvaluateAsync<long[]>("() => jQuery('#devProdListGrid').dxDataGrid('instance').getVisibleRows().filter(r => r.rowType === 'data').map(r => r.key)");
        if (firstKeys.Length == 0 || secondKeys.Length == 0 || firstKeys.Intersect(secondKeys).Any())
            throw new InvalidOperationException("Paging repeated records or returned no data.");
        token.ThrowIfCancellationRequested();
    }

    private static Task<IJSHandle> WaitForTitleOrder(IPage page, bool descending) => page.WaitForFunctionAsync("""
        descending => { const g = jQuery('#devProdListGrid').dxDataGrid('instance');
            const rows = g.getVisibleRows().filter(r => r.rowType === 'data');
            return !g.getDataSource().isLoading() && g.columnOption('Title', 'sortOrder') === (descending ? 'desc' : 'asc')
                && rows.length > 1 && rows.every((r, i) => i === 0 || (descending
                    ? rows[i-1].data.Title.localeCompare(r.data.Title) > 0 : rows[i-1].data.Title.localeCompare(r.data.Title) < 0)); }
        """, descending);

    private static async Task ClosePageAsync(IPage page)
    { try { await page.CloseAsync(); } catch (PlaywrightException) { } }

    private static ConcurrentQueue<string> CaptureErrors(IPage page)
    {
        var errors = new ConcurrentQueue<string>();
        void Record(string message)
        { if (errors.Count < 100) errors.Enqueue(message.Length > 2000 ? message[..2000] : message); }
        page.PageError += (_, error) => Record(error);
        page.Console += (_, message) => { if (message.Type == "error") Record(message.Text); };
        page.RequestFailed += (_, request) =>
        {
            if (request.Url.StartsWith(BackofficeBrowserHost.Origin, StringComparison.Ordinal)
                && request.ResourceType is "document" or "script" or "stylesheet" or "xhr" or "fetch")
                Record("頁面必要請求未能完成。");
        };
        page.Response += (_, response) =>
        {
            if (response.Status >= 400 && response.Url.StartsWith(BackofficeBrowserHost.Origin, StringComparison.Ordinal)
                && response.Request.ResourceType is "document" or "script" or "stylesheet" or "xhr" or "fetch")
                Record("頁面必要請求失敗。");
        };
        return errors;
    }

    private static async Task<BackofficeCheckOutcome> VerifyErrorDetectionAsync(IBrowser browser, CancellationToken token)
    {
        var root = Path.Combine(Path.GetTempPath(), "backoffice-browser-boundary");
        if (BackofficeBrowserHost.ResolveAsset(root, "/../outside.js") != null
            || BackofficeBrowserHost.ResolveAsset(root, "/lib/fixture.js") == null
            || !BackofficeBrowserHost.IsReadAction("GetAll") || BackofficeBrowserHost.IsReadAction("GetDelete")
            || BackofficeBrowserHost.IsReadAction("GetSend") || BackofficeBrowserHost.IsReadAction("Save"))
            throw new InvalidOperationException("Browser fixture boundary validation failed.");
        await using var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
        await context.RouteAsync("**/*", route => route.FulfillAsync(route.Request.Url == BackofficeBrowserHost.Origin + "/guard"
            ? new RouteFulfillOptions { Status = 200, ContentType = "text/html", Body = "<html><body>guard<script src='/missing.js'></script><script>throw new Error('browser-fixture-expected-error');</script></body></html>" }
            : new RouteFulfillOptions { Status = 404, ContentType = "text/javascript", Body = "" }));
        var page = await context.NewPageAsync();
        var errors = CaptureErrors(page);
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.PageError += (_, error) => { if (error.Contains("browser-fixture-expected-error", StringComparison.Ordinal)) observed.TrySetResult(); };
        using var cancellation = token.Register(() => { _ = ClosePageAsync(page); });
        await page.GotoAsync(BackofficeBrowserHost.Origin + "/guard", new() { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 15000 });
        await observed.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        if (!errors.Any(error => error.Contains("browser-fixture-expected-error", StringComparison.Ordinal))
            || !errors.Contains("頁面必要請求失敗。"))
            throw new InvalidOperationException("Browser JavaScript or failed-resource evidence was lost.");
        return new(BackofficeTestStatus.Passed, "已確認瀏覽器能偵測程式錯誤與必要資源載入失敗。");
    }
}
