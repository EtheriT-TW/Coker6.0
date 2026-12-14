using Hangfire;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Application.BackgroundJob;

namespace EtheriT.Coker.Web.MVC.Startup;

public sealed class RecurringJobInitializationService(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    ILogger<RecurringJobInitializationService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        InitializeWithRetryAsync(
            lifetime.ApplicationStarted,
            () =>
            {
                // 解析相依服務也可能觸發 SQL 初始化，必須納入每次重試的保護範圍。
                using var scope = scopeFactory.CreateScope();
                scope.ServiceProvider.GetRequiredService<BackgroundJobService>().InitializeJobs();
                scope.ServiceProvider.GetRequiredService<IRecurringJobManager>().AddOrUpdate<AssistantKnowledgeWorking>(
                    "AssistantKnowledgeSync", job => job.SynchronizeAsync(), Cron.Daily(2, 10),
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Local });
                scope.ServiceProvider.GetRequiredService<IRecurringJobManager>().AddOrUpdate<AssistantGapVerification>(
                    "AssistantGapVerification", job => job.Scan(), Cron.Minutely(), new RecurringJobOptions { TimeZone = TimeZoneInfo.Local });
                var recurring = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
                recurring.AddOrUpdate<EtheriT.Coker.Web.MVC.Services.Security.SecurityMonitoringJob>("SecurityAdvisoryDaily",
                    job => job.ScheduledAsync(CancellationToken.None), Cron.Daily(18),
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                recurring.AddOrUpdate<AiQuotaJob>("WebsiteAiQuotaRecovery", job => job.RecoverAsync(CancellationToken.None), Cron.Hourly());
                recurring.AddOrUpdate<AiQuotaJob>("WebsiteAiQuotaMail", job => job.DispatchAsync(CancellationToken.None), Cron.Minutely());
                recurring.AddOrUpdate<AiQuotaJob>("WebsiteAiQuotaEstimateRetry", job => job.RetryEstimatesAsync(CancellationToken.None), Cron.Hourly());
                recurring.AddOrUpdate<AiOfficialPriceSyncJob>("AiOfficialPriceDailySync",
                    job => job.RunAsync(CancellationToken.None), Cron.Daily(19),
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                scope.ServiceProvider.GetRequiredService<IBackgroundJobClient>().Enqueue<AssistantKnowledgeWorking>(job => job.SynchronizeAsync());
            },
            (delay, token) => Task.Delay(delay, token),
            logger,
            stoppingToken);

    internal static async Task InitializeWithRetryAsync(
        CancellationToken applicationStarted,
        Action initialize,
        Func<TimeSpan, CancellationToken, Task> delay,
        ILogger logger,
        CancellationToken stoppingToken)
    {
        try
        {
            // 不阻塞 HTTP 伺服器啟動，也不在 ApplicationStarted 回呼內執行 SQL。
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = applicationStarted.Register(() => started.TrySetResult());
            await started.Task.WaitAsync(stoppingToken);

            var attempt = 0;
            while (!stoppingToken.IsCancellationRequested)
            {
                attempt++;
                var retryDelay = attempt switch
                {
                    1 => TimeSpan.FromSeconds(5),
                    2 => TimeSpan.FromSeconds(30),
                    _ => TimeSpan.FromMinutes(5)
                };

                try
                {
                    // InitializeJobs 使用固定 ID 的 AddOrUpdate／RemoveIfExists；
                    // 部分成功後重試會補齊同一批排程，不另外建立新 ID。
                    initialize();
                    logger.LogInformation("Recurring job registration completed. Attempt={Attempt}", attempt);
                    return;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (attempt < 3)
                    {
                        logger.LogWarning(ex,
                            "Recurring job registration failed. Attempt={Attempt}, RetryDelaySeconds={RetryDelaySeconds}",
                            attempt, retryDelay.TotalSeconds);
                    }
                    else
                    {
                        logger.LogError(ex,
                            "Recurring job registration remains incomplete after {Attempt} attempts. Website startup continues; registration will retry in {RetryDelaySeconds} seconds.",
                            attempt, retryDelay.TotalSeconds);
                    }
                }

                await delay(retryDelay, stoppingToken);
                if (attempt == 3)
                    attempt = 0;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 關站時取消等待，不再補註冊，也不把正常關站當成背景服務失敗。
        }
    }
}
