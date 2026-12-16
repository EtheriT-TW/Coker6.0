using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Common;
using Hangfire;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public sealed class DiagnosticsBackgroundJob(IServiceScopeFactory scopes, DiagnosticsWorkStore store,
    ILogger<DiagnosticsBackgroundJob> logger)
{
    internal static string InterruptedMessage(string stage) => stage switch
    {
        "authorization" => "無法確認目前檢測權限，背景檢測已停止；請確認登入、權限及服務狀態。",
        "plan" => "檢測範圍或檢測計畫無法確認，背景檢測已停止；請重新載入頁面。",
        "browser" => "瀏覽器檢測環境無法使用，背景檢測已停止；已保存結果仍保留。",
        "save-results" => "無法保存檢測結果，背景檢測已停止；請檢查儲存空間與服務狀態。",
        _ => "背景檢測環境發生錯誤，已停止並保留完成結果，請聯絡系統維護人員。"
    };
    internal static BackofficePageExecution FailedPage(BackofficeTestPage page, Exception error) => new(
        page with { BasicStatus = BackofficeTestStatus.Failed, BasicMessage = "此頁檢測未能完成，其他頁面將繼續檢測。",
            Cases = page.Cases.Select(test => test with { Status = BackofficeTestStatus.Skipped,
                ResultMessage = "本頁檢測執行失敗，尚未確認此項結果；請稍後複測。" }).ToList() },
        new Dictionary<string, string> { [page.Id] = error.ToString() });

    [Queue("diagnostics")]
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(3600)]
    public async Task ExecuteAsync(long websiteId, long userId, string runId, CancellationToken shutdown)
    {
        var work = store.Load(websiteId, userId);
        if (work == null || work.Id != runId || !work.Active) return;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        lifetime.CancelAfter(TimeSpan.FromMinutes(45));
        // Full-site resource scans run in batches: one page at a time, a pause between pages, and a
        // fresh Hangfire job every batch so thousands of pages never hold one job for hours.
        var batched = work.PublicScan && !work.FunctionScan;
        var batchClock = System.Diagnostics.Stopwatch.StartNew();
        var batchPages = 0;
        using var polling = new CancellationTokenSource();
        var watcher = WatchCancellation();
        var failureStage = "starting"; string? failurePage = null;
        await using var browserSession = new PublicBrowserSession();
        try
        {
            store.Update(websiteId, userId, runId, current => current with
            { State = "Running", Message = "背景檢測執行中，可離開頁面，稍後返回查看。" });
            for (var position = work.Completed; position < work.Targets.Count; position++)
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var current = store.Load(websiteId, userId);
                if (current == null || current.Id != runId || !current.Active || current.CancelRequested)
                    throw new OperationCanceledException();
                // Each page gets a fresh context: no request cookies, stale tracked entities,
                // or client-selected URLs are carried into the background worker.
                await using var scope = scopes.CreateAsyncScope();
                var services = scope.ServiceProvider;
                services.GetRequiredService<BackgroundOperationContext>().Set(websiteId, userId);
                failureStage = "authorization";
                var login = services.GetRequiredService<LoginUserData>();
                if (!await login.IsPlatformAdministrator())
                    throw new InvalidOperationException("Diagnostics authorization was revoked.");
                var plans = services.GetRequiredService<DiagnosticsPlanBuilder>();
                using var pageTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                pageTimeout.CancelAfter(TimeSpan.FromMinutes(3));
                var token = pageTimeout.Token;
                var index = work.Targets[position];
                failureStage = "plan"; failurePage = null;
                PublicPageResult? publicResult = null;
                BackofficePageExecution? backofficeResult = null;
                if (work.PublicScan)
                {
                    var plan = await plans.PublicAsync(websiteId, token, work.FunctionScan);
                    if (plan.Error != null || plan.Stamp != work.Stamp || index < 0 || index >= plan.Targets.Count)
                        throw new InvalidOperationException("Diagnostics scope changed.");
                    publicResult = await PublicBrowserChecks.RunAsync(plan.Targets[index], plan.AllowedLinks,
                        services.GetRequiredService<IConfiguration>(), logger, token, work.FunctionScan, browserSession,
                        websiteId, plan.EnabledFeatures,
                        async (feature, cancellation) => await BackofficeSandboxChecks.ExecutePublicFeatureAsync(feature,
                            services.GetRequiredService<BackofficeSandboxFactory>(), services.GetRequiredService<AutoMapper.IMapper>(),
                            await login.GetWebsiteLevel(), cancellation),
                        work.FunctionScan ? async partial =>
                        {
                            using var progressConnection = store.Connect();
                            using var progressLock = store.Lock(progressConnection, websiteId, userId);
                            token.ThrowIfCancellationRequested();
                            var currentWork = store.Read(progressConnection, websiteId, userId);
                            if (currentWork == null || currentWork.Id != runId || !currentWork.Active || currentWork.CancelRequested)
                                throw new OperationCanceledException();
                            await new PublicResultStore(services.GetRequiredService<IWebHostEnvironment>().ContentRootPath, true)
                                .SaveAsync(websiteId, userId, work.Stamp, partial);
                            store.Save(progressConnection, websiteId, userId, currentWork);
                        } : null,
                        async cancellation => await BackofficeSandboxChecks.CreatePublicProductFixtureAsync(
                            services.GetRequiredService<BackofficeSandboxFactory>(), services.GetRequiredService<AutoMapper.IMapper>(),
                            await login.GetWebsiteLevel(), cancellation));
                }
                else
                {
                    var plan = await plans.BackofficeAsync();
                    if (plan.ScopeStamp != work.Stamp || index < 0 || index >= plan.Pages.Count)
                        throw new InvalidOperationException("Diagnostics scope changed.");
                    failurePage = plan.Pages[index].Id; failureStage = "page-execution";
                    try
                    {
                        backofficeResult = await services.GetRequiredService<DiagnosticsPageRunner>()
                            .BackofficeAsync(websiteId, plan.Pages[index], token, browserSession);
                    }
                    catch (Exception pageError) when (pageError is not OperationCanceledException)
                    {
                        // The scope/authorization checks above still fail closed. A page-specific execution error
                        // must remain visible without turning every later applicable page into NotRun.
                        logger.LogWarning(pageError, "Page diagnostics execution failed for {Page}", failurePage);
                        backofficeResult = FailedPage(plan.Pages[index], pageError);
                    }
                }
                // Serialize result commits with enqueue/reset/stop. A deleted or stale
                // worker must never overwrite the next run's freshly reset results.
                failureStage = "save-results";
                using (var connection = store.Connect())
                using (store.Lock(connection, websiteId, userId))
                {
                    token.ThrowIfCancellationRequested();
                    var latest = store.Read(connection, websiteId, userId);
                    if (latest == null || latest.Id != runId || !latest.Active || latest.CancelRequested)
                        throw new OperationCanceledException();
                    var root = services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
                    if (publicResult != null)
                        await new PublicResultStore(root, work.FunctionScan).SaveAsync(websiteId, userId, work.Stamp, publicResult);
                    else if (backofficeResult != null)
                        await new BackofficeResultStore(root).SaveAsync(websiteId, userId, work.Stamp,
                            new[] { backofficeResult.Page }, backofficeResult.Errors);
                    store.Save(connection, websiteId, userId, latest with { Completed = position + 1 });
                }
                if (publicResult?.StopRun == true) { failureStage = "browser"; throw new InvalidOperationException("Browser diagnostics unavailable."); }
                if (batched && position + 1 < work.Targets.Count)
                {
                    var settings = services.GetRequiredService<IConfiguration>();
                    var pause = Math.Clamp(settings.GetValue("Diagnostics:PublicPageDelaySeconds", 3), 0, 60);
                    var batchSize = Math.Clamp(settings.GetValue("Diagnostics:PublicBatchPages", 100), 1, 1000);
                    if (++batchPages >= batchSize || batchClock.Elapsed > TimeSpan.FromMinutes(35))
                    {
                        failureStage = "next-batch";
                        using var connection = store.Connect();
                        using (store.Lock(connection, websiteId, userId))
                        {
                            var latest = store.Read(connection, websiteId, userId);
                            if (latest == null || latest.Id != runId || !latest.Active || latest.CancelRequested)
                                throw new OperationCanceledException();
                            // Point the work at the next job before this one succeeds, so Load() never sees a finished job.
                            var next = services.GetRequiredService<IBackgroundJobClient>().Schedule<DiagnosticsBackgroundJob>(
                                job => job.ExecuteAsync(websiteId, userId, runId, CancellationToken.None), TimeSpan.FromSeconds(pause));
                            store.Save(connection, websiteId, userId, latest with { JobId = next,
                                Message = $"分批檢測中：已完成 {position + 1} / {work.Targets.Count} 頁，下一批已排入，可離開頁面。" });
                        }
                        return;
                    }
                    if (pause > 0) await Task.Delay(TimeSpan.FromSeconds(pause), lifetime.Token);
                }
            }
            store.Update(websiteId, userId, runId, latest => latest with
            { State = latest.CancelRequested ? "Stopped" : "Completed", Message = latest.CancelRequested
                ? "檢測已停止，已完成結果已儲存。" : "背景檢測完成，結果已儲存；未執行項目不代表通過。" });
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            // Hangfire requeues shutdown-interrupted jobs; Completed allows resuming
            // after the last durably saved page, without relying on the browser page.
            throw;
        }
        catch (OperationCanceledException)
        {
            store.Update(websiteId, userId, runId, latest => latest with
            { State = latest.CancelRequested ? "Stopped" : "Interrupted", Message = latest.CancelRequested
                ? "檢測已停止，已完成結果仍保留。" : "檢測逾時中止，已完成結果仍保留，請重新檢測。" });
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Background diagnostics failed for site {Site}", websiteId);
            store.Update(websiteId, userId, runId, latest => latest with
            { State = "Interrupted", Message = InterruptedMessage(failureStage),
                FailureStage = failureStage, FailurePage = failurePage, InternalError = error.ToString() });
        }
        finally
        {
            polling.Cancel();
            await watcher;
        }

        async Task WatchCancellation()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), polling.Token);
                    var latest = store.Load(websiteId, userId);
                    if (latest == null || latest.Id != runId || !latest.Active || latest.CancelRequested)
                    { lifetime.Cancel(); return; }
                }
            }
            catch (OperationCanceledException) when (polling.IsCancellationRequested) { }
            catch (Exception error)
            {
                logger.LogWarning(error, "Could not monitor diagnostics cancellation");
                lifetime.Cancel(); // Fail closed if work ownership/cancellation cannot be checked.
            }
        }
    }
}
