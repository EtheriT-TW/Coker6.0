using System.Text.Json;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.SiteCrawl;
using Hangfire;
using Hangfire.Storage;
using Microsoft.Extensions.Logging;

namespace EtheriT.Coker.Application.BackgroundJob;

// 清除全站資料、還原全站清除。執行期間持有網站匯入的鎖，匯入、清除匯入資料、套用衝突都會被擋下。
public sealed class SiteDataClearBackgroundJob(
    BackgroundTaskService tasks,
    BackgroundOperationContext operationContext,
    LoginUserData user,
    SiteFullClearService service,
    ILogger<SiteDataClearBackgroundJob> logger)
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(30);

    [AutomaticRetry(Attempts = 0)]
    public Task Clear(long taskId, CancellationToken cancellationToken) =>
        RunAsync(taskId, "清除站台資料", (site, progress) => service.ClearAsync(site, taskId, progress, cancellationToken));

    [AutomaticRetry(Attempts = 0)]
    public Task ClearPartial(long taskId, SiteClearTargets targets, CancellationToken cancellationToken) =>
        RunAsync(taskId, "清除站台資料", (site, progress) => service.ClearPartialAsync(site, targets, taskId, progress, cancellationToken));

    [AutomaticRetry(Attempts = 0)]
    public Task Restore(long taskId, long versionId, string[] selected, CancellationToken cancellationToken) =>
        RunAsync(taskId, "還原站台資料", (site, progress) => service.RestoreAsync(site, versionId,
            selected.ToHashSet(StringComparer.Ordinal), taskId, progress, cancellationToken));

    // 每天清掉超過還原期限的全站清除備份。
    [AutomaticRetry(Attempts = 1)]
    [DisableConcurrentExecution(3600)]
    public Task PurgeExpiredBackups(CancellationToken cancellationToken) => service.PurgeExpiredBackupsAsync(cancellationToken);

    private async Task RunAsync(long taskId, string name, Func<long, Func<int, string, Task>, Task<SiteFullClearResult>> work)
    {
        var task = await tasks.GetAsync(taskId);
        if (task is not { Type: BackgroundTaskTypeEnum.SiteDataClear, ActiveKey: not null }) return;
        operationContext.Set(task.FK_WebsiteId, task.FK_UserId);

        using var connection = JobStorage.Current.GetConnection();
        IDisposable operationLock;
        try
        {
            operationLock = connection.AcquireDistributedLock(BackgroundTaskService.SiteCrawlKey(task.FK_WebsiteId), LockTimeout);
        }
        catch (DistributedLockTimeoutException)
        {
            await tasks.FinishSiteDataClearAsync(taskId, false, name + "失敗", "{}", "網站匯入或另一個操作處理中，請稍後再試。");
            return;
        }
        using (operationLock)
        {
            if (!await tasks.StartSiteDataClearAsync(taskId)) return;
            try
            {
                if (!await user.isSystemUser() || !await user.CheckedWebSiteId(task.FK_UserId, task.FK_WebsiteId))
                    throw new UnauthorizedAccessException("清除站台資料權限已撤銷。");
                var result = await work(task.FK_WebsiteId, (progress, message) =>
                    tasks.UpdateSiteDataClearProgressAsync(taskId, progress, message));
                await tasks.FinishSiteDataClearAsync(taskId, true, name + "完成",
                    JsonSerializer.Serialize(result, JsonSerializerOptions.Web), null);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "{Operation} failed for site {WebsiteId}, task {TaskId}", name, task.FK_WebsiteId, taskId);
                // 只把給使用者看的訊息帶出去，其他錯誤的細節留在系統紀錄。
                var message = ex is BackgroundTaskConflictException or UnauthorizedAccessException
                    ? ex.Message
                    : "處理到一半發生錯誤，請查看系統紀錄。已處理的部分可以從「匯入紀錄」還原或再執行一次。";
                await tasks.FinishSiteDataClearAsync(taskId, false, name + "失敗", "{}", message);
            }
        }
    }
}
