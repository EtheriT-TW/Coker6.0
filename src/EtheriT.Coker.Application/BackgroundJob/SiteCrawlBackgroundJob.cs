using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.ImportLogs;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using Hangfire;
using System.Text.Json;
using Hangfire.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Application.BackgroundJob;

public sealed class SiteCrawlBackgroundJob(
    EntityFrameworkCore.EntityFrameworkCore.CokerDbContext db,
    BackgroundTaskService tasks,
    BackgroundOperationContext operationContext,
    LoginUserData user,
    SiteMenuImporter importer,
    SiteLayoutImporter layoutImporter,
    SiteContentImporter contentImporter,
    SiteArticleImporter articleImporter,
    SiteGlobalCssImporter globalCssImporter,
    SiteMarqueeImporter marqueeImporter,
    SiteListDetector listDetector,
    SiteRouteNamer routeNamer,
    SiteRouteRenamer routeRenamer,
    SiteCrawlStateStore stateStore,
    SiteCrawlPendingStore pendingStore,
    SiteCrawlRemovalService removals,
    SiteMenuAdjuster adjuster,
    SiteImportHistory history,
    ImportLogService importLogs,
    IOptions<SiteCrawlOptions> options,
    ILogger<SiteCrawlBackgroundJob> logger)
{
    public const string EmptyResult = """{"menusCreated":0,"articlesCreated":0,"errors":[]}""";

    // 舊版排程（沒有選單選擇）的相容入口：部署前已排進 Hangfire 的任務會用這個簽章執行。
    [AutomaticRetry(Attempts = 0)]
    public Task Run(long taskId, string sourceUrl, string[] productLists, CancellationToken cancellationToken)
        => Run(taskId, sourceUrl, productLists, [], cancellationToken);

    // 同上：沒有「建議調整」的舊排程。
    [AutomaticRetry(Attempts = 0)]
    public Task Run(long taskId, string sourceUrl, string[] productLists, SiteMenuChoice[] menus, CancellationToken cancellationToken)
        => Run(taskId, sourceUrl, productLists, menus, [], cancellationToken);

    // productLists：使用者確認要當商品的列表（SiteListDetector.ListKey）；menus：確認畫面的主選單勾選與路徑名稱；
    // adjustments：勾選的「建議調整」（SiteMenuAdjustment.Id）。
    [AutomaticRetry(Attempts = 0)]
    public async Task Run(long taskId, string sourceUrl, string[] productLists, SiteMenuChoice[] menus,
        string[] adjustments, CancellationToken cancellationToken)
    {
        if (await BeginAsync(taskId) is not { } started) return;
        using (started.Lock)
            await ImportMenusAsync(started.Task, sourceUrl, productLists, menus, adjustments, cancellationToken);
    }

    // 匯入前的列表偵測：只用 HTTP 掃描，找出列表並預猜文章／商品，結果放在 ResultJson 給確認畫面用。
    [AutomaticRetry(Attempts = 0)]
    public async Task Detect(long taskId, string sourceUrl, CancellationToken cancellationToken)
    {
        if (await BeginAsync(taskId) is not { } started) return;
        using (started.Lock)
            await DetectListsAsync(started.Task, sourceUrl, cancellationToken);
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task ResumeQuotaWork(long taskId, CancellationToken token)
    {
        if (await tasks.GetAsync(taskId) is not { AiQuotaSiteCrawlCheckpoint: not null }) return;
        if (await BeginAsync(taskId) is not { } started) return;
        using (started.Lock)
        {
            if (started.Task.AiQuotaSiteCrawlCheckpoint is not string payload) return;
            if (payload.StartsWith("[", StringComparison.Ordinal))
            {
                await DetectListsAsync(started.Task, "", token);
                return;
            }
            var checkpoint = JsonSerializer.Deserialize<ImportQuotaCheckpoint>(payload)
                ?? throw new InvalidOperationException("找不到網站匯入的續跑資料。");
            await ImportMenusAsync(started.Task, checkpoint.SourceUrl, checkpoint.ProductLists, checkpoint.Menus,
                checkpoint.Adjustments, token, checkpoint.Names);
        }
    }

    private async Task<(BackgroundTaskRecord Task, IDisposable Lock)?> BeginAsync(long taskId)
    {
        var task = await tasks.GetAsync(taskId);
        if (task is null || task.Type != BackgroundTaskTypeEnum.SiteCrawl || task.ActiveKey is null)
            return null;

        operationContext.Set(task.FK_WebsiteId, task.FK_UserId);
        var connection = JobStorage.Current.GetConnection();
        var operationLock = connection.AcquireDistributedLock(
            BackgroundTaskService.SiteCrawlKey(task.FK_WebsiteId), TimeSpan.FromSeconds(5));
        var held = new CompositeLock(operationLock, connection);
        if (await tasks.StartSiteCrawlAsync(task)) return (task, held);
        held.Dispose();
        await FinishCancellationAsync(task);
        return null;
    }

    private sealed class CompositeLock(IDisposable operationLock, IDisposable connection) : IDisposable
    {
        public void Dispose()
        {
            operationLock.Dispose();
            connection.Dispose();
        }
    }

    private async Task DetectListsAsync(BackgroundTaskRecord task, string sourceUrl, CancellationToken cancellationToken)
    {
        var result = task.AiQuotaSiteCrawlCheckpoint is null ? new SiteDetectResult()
            : JsonSerializer.Deserialize<SiteDetectResult>(task.ResultJson!, JsonSerializerOptions.Web) ?? new SiteDetectResult();
        result.Logs.Stage = "偵測";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (options.Value.MaxSeconds > 0)
            timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.MaxSeconds));

        async Task Checkpoint(int pages)
        {
            if (!await tasks.UpdateSiteCrawlProgressAsync(task, Math.Min(90, 10 + pages / 2), $"正在偵測列表，已讀取 {pages} 頁"))
                throw new OperationCanceledException("網站匯入任務已停止。");
            timeout.Token.ThrowIfCancellationRequested();
        }

        try
        {
            if (!await user.isSystemUser() || !await user.CheckedWebSiteId(task.FK_UserId, task.FK_WebsiteId))
                throw new UnauthorizedAccessException("網站匯入權限已撤銷。");
            if (task.AiQuotaSiteCrawlCheckpoint is string payload)
            {
                var pending = JsonSerializer.Deserialize<SiteRouteNameRequest[]>(payload) ?? [];
                var used = result.SiteRoutes.Concat(ExistingRoutes(result.Menus));
                var named = await routeNamer.NameAsync(pending, used, timeout.Token);
                var updated = result.Menus.Select(ApplyName).ToArray();
                result.Menus.Clear();
                result.Menus.AddRange(updated);
                if (await PauseNamingAsync(task, result, pending, named)) return;
                ReportMissingRoutes(result, pending, named);
                await CompleteDetectionAsync(task, result);
                return;

                SiteMenuCandidate ApplyName(SiteMenuCandidate menu) => menu with
                {
                    RouterName = named.Names.GetValueOrDefault(menu.Key) ?? menu.RouterName,
                    AiSuggested = menu.AiSuggested || named.Names.ContainsKey(menu.Key),
                    Children = menu.Children.Select(ApplyName).ToArray()
                };
            }

            var source = new Uri(sourceUrl);
            SiteCrawlImportState? imports = null;
            try
            {
                imports = await stateStore.LoadAsync(await user.GetWebsiteOrgName(task.FK_WebsiteId), source, timeout.Token);
            }
            catch (DirectoryNotFoundException)
            {
                // 站台尚無 Upload 目錄時仍能讀取舊站供確認。
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new IOException("無法讀取網站匯入對照。", ex);
            }
            var navigation = await ReadMenusAsync(sourceUrl, result, () => Checkpoint(0), timeout.Token);
            await listDetector.DetectAsync(source, result, Checkpoint, timeout.Token);
            if (navigation is { } nav)
            {
                // 左欄子頁、分類頁的子分類也列進確認畫面，讓使用者可以勾選、改路徑名稱（使用者 2026-11-18 要求）。
                var extras = await importer.ReadPageExtrasAsync(nav.Links, nav.Entry, result.AddError,
                    () => Checkpoint(result.PagesScanned), timeout.Token);
                var tree = SiteMenuSelection.AttachCategories(
                    SiteMenuSelection.AttachSections(nav.Links, nav.Entry, extras.Sections), nav.Entry, extras.Categories);
                var suggestions = await importer.SuggestRoutesAsync(tree, nav.Entry, task.FK_WebsiteId, imports, timeout.Token);
                var (routes, named) = await NameRoutesAsync(task, suggestions, timeout.Token);
                result.SiteRoutes.AddRange(suggestions.SiteRoutes);
                result.Menus.AddRange(SiteMenuSelection.Describe(tree, nav.Entry,
                    result.Lists.Select(item => item.Key).ToHashSet(StringComparer.Ordinal), routes));
                if (imports != null)
                    result.Adjustments.AddRange(await adjuster.SuggestAsync(task.FK_WebsiteId, tree, extras, nav.Entry, imports, timeout.Token));
                if (await PauseNamingAsync(task, result, suggestions.Unnamed, named)) return;
                ReportMissingRoutes(result, suggestions.Unnamed, named);
            }
            await CompleteDetectionAsync(task, result);
        }
        catch (Exception ex)
        {
            var summary = result.Serialize();
            if (await FinishCancellationAsync(task, summary)) return;
            logger.LogError(ex, "Site crawl list detection failed for task {TaskId}", task.Id);
            var error = ex switch
            {
                SiteCrawlSourceMismatchException => ex.Message,
                IOException => "無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。",
                OperationCanceledException when timeout.IsCancellationRequested => "列表偵測超過時間上限。",
                UnauthorizedAccessException => "網站匯入權限已撤銷。",
                _ => $"無法完成列表偵測，請查看匯入紀錄中的任務 {task.Id}。"
            };
            result.Logs.Fatal(error, ex);
            if (!await tasks.FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.Running,
                BackgroundTaskStatusEnum.Failed, "列表偵測失敗", summary, error))
                throw;
        }
        finally
        {
            await importLogs.WriteAsync(task, string.IsNullOrWhiteSpace(sourceUrl) ? result.SourceUrl : sourceUrl, result.Logs);
        }
    }

    // 新頁面的路徑名稱交給 AI 建議；AI 不能用或沒能命名的頁面留空，確認畫面標紅讓使用者自己填。
    private async Task<(IReadOnlyDictionary<string, SiteMenuRoute> Routes, SiteRouteNameResult Named)> NameRoutesAsync(
        BackgroundTaskRecord task, SiteRouteSuggestions suggestions, CancellationToken token)
    {
        if (suggestions.Unnamed.Count == 0) return (suggestions.Routes, new(new Dictionary<string, string>(), null));
        if (!await tasks.UpdateSiteCrawlProgressAsync(task, 92, $"正在請 AI 建議 {suggestions.Unnamed.Count} 個頁面的路徑名稱"))
            throw new OperationCanceledException("網站匯入任務已停止。");
        var named = await routeNamer.NameAsync(suggestions.Unnamed, suggestions.SiteRoutes, token);
        var routes = new Dictionary<string, SiteMenuRoute>(suggestions.Routes, StringComparer.Ordinal);
        foreach (var (key, name) in named.Names)
            routes[key] = routes[key] with { Name = name, AiSuggested = true };
        return (routes, named);
    }

    private static void ReportMissingRoutes(SiteDetectResult result, IReadOnlyList<SiteRouteNameRequest> pending, SiteRouteNameResult named)
    {
        var missing = pending.Count - named.Names.Count;
        if (missing > 0)
        {
            // 列出每頁 AI 最後給的名稱與被退原因，方便判斷要自己填還是按「重新建議」。
            var details = string.Join("、", pending.Where(page => !named.Names.ContainsKey(page.Key))
                .Select(page => named.Rejected?.GetValueOrDefault(page.Key) is { } why ? $"{page.Title} → {why}" : page.Title));
            result.AddError($"有 {missing} 個頁面 AI 沒能取得可用的路徑名稱，已在「頁面與路徑名稱」標紅，請自行填寫：{details}。"
                + (named.Error == null ? "" : $"原因：{named.Error}"));
        }
    }

    private async Task<bool> PauseNamingAsync(BackgroundTaskRecord task, SiteDetectResult result,
        IReadOnlyList<SiteRouteNameRequest> pending, SiteRouteNameResult named)
    {
        if (!named.QuotaExhausted) return false;
        var unfinished = pending.Where(page => !named.Names.ContainsKey(page.Key)).ToArray();
        if (!await tasks.PauseSiteCrawlForQuotaAsync(task, result.Serialize(), JsonSerializer.Serialize(unfinished)))
            await FinishCancellationAsync(task, result.Serialize());
        return true;
    }

    private async Task CompleteDetectionAsync(BackgroundTaskRecord task, SiteDetectResult result)
    {
        if (!await tasks.FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.Running,
            BackgroundTaskStatusEnum.Succeeded, "偵測完成，請確認選單和列表後開始匯入。", result.Serialize()))
            await FinishCancellationAsync(task, result.Serialize());
    }

    private static IEnumerable<string> ExistingRoutes(IEnumerable<SiteMenuCandidate> menus) =>
        menus.SelectMany(menu => menu.RouterName is string route
            ? ExistingRoutes(menu.Children).Prepend(route) : ExistingRoutes(menu.Children));

    // 偵測時用和正式匯入同一套讀法（含瀏覽器備援）讀主選單，確認畫面的 Key 才對得上；讀不到時記錯誤，列表偵測照常進行。
    private async Task<(Uri Entry, IReadOnlyList<SiteMenuLink> Links)?> ReadMenusAsync(string sourceUrl,
        SiteDetectResult result, Func<Task> checkpoint, CancellationToken token)
    {
        var scratch = new SiteLayoutResult { Logs = result.Logs };
        result.Logs.EnterPage(new Uri(sourceUrl));
        try
        {
            var navigation = await importer.ReadNavigationAsync(new Uri(sourceUrl), scratch, checkpoint, token);
            if (navigation.Links.Count == 0)
                result.AddError("入口頁沒有辨識到主導覽選單，無法匯入。" + scratch.FirstPageDiagnostic);
            return navigation;
        }
        catch (Exception ex) when (!token.IsCancellationRequested &&
            ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
        {
            result.AddError($"無法讀取舊站主選單。{ex.Message}");
            return null;
        }
        finally
        {
            foreach (var error in scratch.Errors) result.AddMessage(error);
            result.Logs.LeavePage();
        }
    }

    private sealed record ImportQuotaCheckpoint(string SourceUrl, string[] ProductLists, SiteMenuChoice[] Menus,
        string[] Adjustments, Dictionary<string, string> Names);

    private async Task ImportMenusAsync(BackgroundTaskRecord task, string sourceUrl, string[] productLists,
        SiteMenuChoice[] menus, string[] adjustments, CancellationToken cancellationToken, Dictionary<string, string>? priorNames = null)
    {
        var result = new SiteLayoutResult { SourceUrl = sourceUrl };
        result.Logs.Stage = "選單";
        if (priorNames != null)
            foreach (var (key, name) in priorNames) result.QuotaRouteNames[key] = name;
        result.ProductListKeys.UnionWith(productLists);
        foreach (var choice in menus) result.MenuChoices.TryAdd(choice.Key, choice);
        var scanningLayout = false;
        var importingContent = false;
        var importingArticles = false;
        var checkingRemovals = false;
        long? versionId = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (options.Value.MaxSeconds > 0)
            timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.MaxSeconds));

        async Task Checkpoint()
        {
            if (versionId != null && result.OldUrls.Ready && !db.ChangeTracker.HasChanges())
                await result.OldUrls.FlushAsync(db, user, task.FK_WebsiteId, result, false);
            await importLogs.WriteAsync(task, sourceUrl, result.Logs);
            var processed = result.ImportedMenus.Count(menu => !menu.IsAlias);
            var progress = result.ScanComplete ? Math.Min(95, 30 + processed) : 10;
            var message = result.ScanComplete ? $"正在匯入選單，已處理 {processed} 個" : "正在抓取入口頁的導覽選單";
            if (scanningLayout)
            {
                progress = 95;
                message = $"正在處理版頭與頁尾，已掃描 {result.PagesScanned} 頁，其中 {result.PagesRendered} 頁由瀏覽器讀取";
            }
            if (importingArticles)
            {
                progress = 97;
                message = $"正在匯入文章，已補抓 {result.ArticlesFetched} 篇詳細頁、完成 {result.ArticlesCreated + result.ArticlesUpdated} 篇";
            }
            if (importingContent)
            {
                progress = 98;
                message = $"正在匯入頁面內容，已完成 {result.PagesImported} 頁";
            }
            if (checkingRemovals)
            {
                progress = 99;
                message = "正在確認舊站已刪除的項目";
            }
            if (!await tasks.UpdateSiteCrawlProgressAsync(task, progress, message))
                throw new OperationCanceledException("網站匯入任務已停止。");
            await result.SaveImportStateAsync();
            timeout.Token.ThrowIfCancellationRequested();
        }

        try
        {
            result.Logs.Info(ImportLogBuffer.StartStage, "開始網站匯入。");
            await importLogs.WriteAsync(task, sourceUrl, result.Logs);
            cancellationToken.ThrowIfCancellationRequested();
            if (!await user.isSystemUser() || !await user.CheckedWebSiteId(task.FK_UserId, task.FK_WebsiteId))
                throw new UnauthorizedAccessException("網站匯入權限已撤銷。");
            result.OrgName = await user.GetWebsiteOrgName(task.FK_WebsiteId);

            var source = new Uri(sourceUrl);
            try
            {
                result.ImportState = await stateStore.LoadAsync(result.OrgName, source, timeout.Token);
                result.ImportState.RememberSource(source);
                if (priorNames is null) pendingStore.Clear(result.OrgName);
                result.PendingStore = pendingStore;
                result.ImportTaskId = task.Id;
            }
            catch (DirectoryNotFoundException ex)
            {
                // 尚無 Upload 根目錄時沿用既有匯入流程，並提示這次無法建立對照。
                logger.LogWarning(ex, "Could not load site crawl import state for task {TaskId}", task.Id);
                result.AddError("無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 對照可能存在但無法讀取，無法確認來源相符就不能開始更新新站。
                result.AddError("無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。");
                throw;
            }

            // 從這裡開始寫入新站，改過的資料都記到這個版本，之後才能還原。
            versionId = await history.BeginOrResumeImportAsync(task.FK_WebsiteId, result.OrgName, task.Id, sourceUrl);
            await adjuster.ApplyAsync(task.FK_WebsiteId, adjustments, result, timeout.Token);
            var entry = await importer.ImportAsync(source, task.FK_WebsiteId, result, Checkpoint, timeout.Token);
            await Checkpoint();
            if (result.ImportedMenus.Count == 0)
                throw new InvalidOperationException("沒有儲存任何選單。");
            scanningLayout = true;
            result.Logs.Stage = "掃描頁面";
            result.PagesScanned = 0;
            result.PagesRendered = 0;
            await result.OldUrls.FlushAsync(db, user, task.FK_WebsiteId, result, true);
            var layout = await layoutImporter.ImportAsync(entry, result, Checkpoint, timeout.Token);
            await Checkpoint();
            await importer.ImportSectionMenusAsync(layout, task.FK_WebsiteId, result, Checkpoint, timeout.Token);
            await importer.ImportHiddenPagesAsync(layout, task.FK_WebsiteId, result, Checkpoint, timeout.Token);
            await Checkpoint();
            importingArticles = true;
            result.Logs.Stage = "文章與商品";
            var listMenuIds = await articleImporter.ImportAsync(layout, result, Checkpoint, timeout.Token);
            await Checkpoint();
            importingArticles = false;
            importingContent = true;
            result.Logs.Stage = "頁面內容";
            listMenuIds.UnionWith(result.HandledMenuIds);
            // 獨立首頁自己的樣式要在首頁內容寫入時一起存進首頁選單的 CSS。
            result.HomePageCss = await globalCssImporter.CollectHomeOnlyAsync(entry, layout, result, Checkpoint, timeout.Token);
            await contentImporter.ImportAsync(layout, listMenuIds, result, Checkpoint, timeout.Token);
            await Checkpoint();
            result.Logs.Stage = "版頭頁尾與樣式";
            // 所有選單、文章、商品都建好了，版頭輪播與頁尾的連結才改寫得到新站網址。
            await layoutImporter.ImportBannerAndFooterAsync(layout, result, Checkpoint, timeout.Token);
            await Checkpoint();
            await globalCssImporter.ImportAsync(entry, layout, result, Checkpoint, timeout.Token);
            await Checkpoint();
            await marqueeImporter.ImportAsync(layout, result, Checkpoint, timeout.Token);
            await Checkpoint();
            await adjuster.FinishAsync(task.FK_WebsiteId, result, timeout.Token);
            // 內容都寫完後，再把全站連到改名選單舊網址的連結換成新名稱（這次匯入寫的內容已經是新名稱）。
            result.Logs.Stage = "連結改寫";
            await routeRenamer.RewriteAsync(task.FK_WebsiteId, result, timeout.Token);
            checkingRemovals = true;
            result.Logs.Stage = "刪除檢查";
            await Checkpoint();
            await removals.DetectAsync(entry, layout, result, Checkpoint, timeout.Token);
            await Checkpoint();
            await result.OldUrls.FlushAsync(db, user, task.FK_WebsiteId, result, true);
            result.ImportState?.Complete();
            await result.SaveImportStateAsync();
            var message = result.ErrorCount > 0 ? "選單匯入完成，部分項目未能處理。" : "網站匯入完成。";
            if (!await tasks.FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.Running,
                BackgroundTaskStatusEnum.Succeeded, message, result.Serialize()))
                await FinishCancellationAsync(task, result.Serialize());
        }
        catch (SiteCrawlAiQuotaException)
        {
            await result.SaveImportStateAsync();
            var checkpoint = new ImportQuotaCheckpoint(sourceUrl, productLists, menus, adjustments, result.QuotaRouteNames);
            if (!await tasks.PauseSiteCrawlForQuotaAsync(task, result.Serialize(), JsonSerializer.Serialize(checkpoint)))
                await FinishCancellationAsync(task, result.Serialize());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await result.SaveImportStateAsync();
            if (!await FinishCancellationAsync(task, result.Serialize()))
                throw;
        }
        catch (Exception ex)
        {
            await result.SaveImportStateAsync();
            var summary = result.Serialize();
            if (await FinishCancellationAsync(task, summary)) return;
            logger.LogError(ex, "Site crawl failed for task {TaskId} after scanning {PagesScanned} pages",
                task.Id, result.PagesScanned);
            var error = ex switch
            {
                SiteCrawlSourceMismatchException => ex.Message,
                OperationCanceledException when timeout.IsCancellationRequested => "網站匯入超過時間上限。",
                UnauthorizedAccessException => "網站匯入權限已撤銷。",
                _ when result.ImportedMenus.Count == 0 && result.Errors.Count > 0 => result.Errors[0],
                _ => $"無法完成網站匯入任務，請查看匯入紀錄中的任務 {task.Id}。"
            };
            result.Logs.Fatal(error, ex);
            if (!await tasks.FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.Running,
                BackgroundTaskStatusEnum.Failed, "網站匯入任務失敗", summary, error)
                && await FinishCancellationAsync(task, summary))
                return;
            throw;
        }
        finally
        {
            // 停止或逾時也要保存已提交的資料，不使用已取消的 token 寫檔。
            await result.SaveImportStateAsync();
            if (versionId is { } importVersion)
            {
                try
                {
                    // 失敗時不可把尚未提交的其他變更一起存入。
                    db.ChangeTracker.Clear();
                    await result.OldUrls.FlushAsync(db, user, task.FK_WebsiteId, result, true);
                }
                finally { await history.EndAsync(importVersion); }
            }
            await importLogs.WriteAsync(task, sourceUrl, result.Logs);

            // 成功、失敗、取消都記一筆結果；任務還沒結束（例如站台重啟後會重跑）就不記。
            if (await tasks.GetAsync(task.Id) is { ActiveKey: null } finished)
            {
                result.Logs.Info(ImportLogBuffer.ResultStage,
                    $"{finished.Message.TrimEnd('。')}：選單新增 {result.MenusCreated} 個、更新 {result.MenusUpdated} 個；"
                    + $"文章新增 {result.ArticlesCreated} 篇、更新 {result.ArticlesUpdated} 篇；"
                    + $"商品新增 {result.ProductsCreated} 個、更新 {result.ProductsUpdated} 個；"
                    + $"頁面內容匯入 {result.PagesImported} 頁。");
                await importLogs.WriteAsync(task, sourceUrl, result.Logs);
            }
        }
    }

    private Task<bool> FinishCancellationAsync(BackgroundTaskRecord task, string summary = EmptyResult)
        => tasks.FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.CancelRequested,
            BackgroundTaskStatusEnum.Canceled, "網站匯入已取消", summary);
}
