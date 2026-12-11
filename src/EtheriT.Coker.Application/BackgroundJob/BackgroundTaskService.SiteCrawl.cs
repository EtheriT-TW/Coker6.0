using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.BackgroundJob;

public sealed partial class BackgroundTaskService
{
    internal static string SiteCrawlKey(long websiteId) => $"site-crawl:{websiteId}";

    internal async Task<bool> HasActiveSiteCrawlAsync(long websiteId, CancellationToken token)
    {
        await using var db = CreateDb();
        var key = SiteCrawlKey(websiteId);
        return await db.BackgroundTasks.AnyAsync(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && x.Type == BackgroundTaskTypeEnum.SiteCrawl && x.ActiveKey == key, token);
    }

    // resultJson：建立時先放的結果（偵測任務放 {"mode":"detect"}，畫面才分得出是哪一步）。
    public async Task<BackgroundTaskRecord> CreateSiteCrawlTaskAsync(long websiteId, long userId, string? resultJson = null)
    {
        await using var db = CreateDb();
        var now = DateTime.Now;
        var task = new BackgroundTaskRecord
        {
            FK_WebsiteId = websiteId,
            FK_UserId = userId,
            Type = BackgroundTaskTypeEnum.SiteCrawl,
            Status = BackgroundTaskStatusEnum.Queued,
            ActiveKey = SiteCrawlKey(websiteId),
            Message = "等待伺服器開始處理",
            ResultJson = resultJson,
            CreationTime = now,
            CreatorUserId = userId,
            ExpireTime = now.AddDays(7)
        };
        db.BackgroundTasks.Add(task);
        try
        {
            await db.SaveChangesAsync();
            return task;
        }
        catch (DbUpdateException)
        {
            await using var checkDb = CreateDb();
            if (await checkDb.BackgroundTasks.AnyAsync(x => !x.IsDeleted && x.ActiveKey == task.ActiveKey))
                throw new BackgroundTaskConflictException("目前已有網站爬蟲匯入任務正在執行。");
            throw;
        }
    }

    public async Task<BackgroundTaskRecord?> GetLatestSiteCrawlAsync(long websiteId, long userId)
    {
        await using var db = CreateDb();
        return await db.BackgroundTasks.AsNoTracking()
            .Where(x => !x.IsDeleted && x.Type == BackgroundTaskTypeEnum.SiteCrawl
                && x.FK_WebsiteId == websiteId && x.FK_UserId == userId
                && x.ExpireTime > DateTime.Now)
            .OrderByDescending(x => x.Id)
            .FirstOrDefaultAsync();
    }

    // 站台重啟、Hangfire 任務被刪除等中斷，匯入程式來不及寫入結果，紀錄會停在執行中並擋住新的匯入。
    // 這裡對照 Hangfire 的實際狀態，確定已停止才結束紀錄；正常執行中的任務不受影響。
    public async Task CloseInterruptedSiteCrawlAsync(long websiteId)
    {
        await using var db = CreateDb();
        var key = SiteCrawlKey(websiteId);
        var task = await db.BackgroundTasks.AsNoTracking().FirstOrDefaultAsync(x => x.FK_WebsiteId == websiteId
            && !x.IsDeleted && x.Type == BackgroundTaskTypeEnum.SiteCrawl && x.ActiveKey == key);
        if (task == null || task.AiQuotaSiteCrawlCheckpoint != null || !IsSiteCrawlInterrupted(task)) return;

        var canceled = task.Status == BackgroundTaskStatusEnum.CancelRequested;
        var now = DateTime.Now;
        await SiteCrawlQuery(db, task).Where(x => x.Status == task.Status)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, canceled ? BackgroundTaskStatusEnum.Canceled : BackgroundTaskStatusEnum.Failed)
                .SetProperty(x => x.Message, canceled ? "網站匯入已取消" : "網站匯入已中斷")
                .SetProperty(x => x.Error, canceled ? null : "背景任務意外中斷，請重新偵測後再匯入。")
                .SetProperty(x => x.ResultJson, x => x.ResultJson ?? SiteCrawlBackgroundJob.EmptyResult)
                .SetProperty(x => x.ActiveKey, (string?)null)
                .SetProperty(x => x.CompletionTime, now)
                .SetProperty(x => x.LastModificationTime, now));
    }

    private static readonly TimeSpan ServerHeartbeatTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MissingJobTimeout = TimeSpan.FromMinutes(10);

    private static bool IsSiteCrawlInterrupted(BackgroundTaskRecord task)
    {
        // 剛排程時 JobId 可能還沒存好；很久都沒有才算中斷。
        if (string.IsNullOrEmpty(task.HangfireJobId))
            return (task.LastModificationTime ?? task.CreationTime) < DateTime.Now - MissingJobTimeout;

        using var connection = JobStorage.Current.GetConnection();
        var state = connection.GetStateData(task.HangfireJobId);
        if (state == null || state.Name is "Failed" or "Deleted" or "Succeeded") return true;
        if (state.Name != "Processing") return false;

        // 站台被強制關閉時 Hangfire 仍顯示執行中，要看執行它的伺服器還有沒有心跳。
        if (state.Data == null || !state.Data.TryGetValue("ServerId", out var serverId)) return false;
        var aliveAfter = DateTime.UtcNow - ServerHeartbeatTimeout;
        return !JobStorage.Current.GetMonitoringApi().Servers()
            .Any(server => server.Name == serverId && server.Heartbeat >= aliveAfter);
    }

    internal async Task<bool> StartSiteCrawlAsync(BackgroundTaskRecord task)
    {
        await using var db = CreateDb();
        var now = DateTime.Now;
        return await SiteCrawlQuery(db, task)
            .Where(x => x.Status == BackgroundTaskStatusEnum.Queued || x.Status == BackgroundTaskStatusEnum.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, BackgroundTaskStatusEnum.Running)
                .SetProperty(x => x.Progress, x => x.AiQuotaSiteCrawlCheckpoint == null ? 10 : x.Progress)
                .SetProperty(x => x.Message, "正在準備匯入")
                .SetProperty(x => x.StartTime, x => x.StartTime ?? now)
                .SetProperty(x => x.LastModificationTime, now)) == 1;
    }

    internal async Task<bool> UpdateSiteCrawlProgressAsync(BackgroundTaskRecord task, int progress, string message)
    {
        await using var db = CreateDb();
        return await SiteCrawlQuery(db, task).Where(x => x.Status == BackgroundTaskStatusEnum.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Progress, progress)
                .SetProperty(x => x.Message, message)
                .SetProperty(x => x.LastModificationTime, DateTime.Now)) == 1;
    }

    public async Task RequestSiteCrawlCancellationAsync(BackgroundTaskRecord task)
    {
        if (await FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.Queued,
            BackgroundTaskStatusEnum.Canceled, "網站匯入已取消", SiteCrawlBackgroundJob.EmptyResult))
            return;

        await using var db = CreateDb();
        await SiteCrawlQuery(db, task).Where(x => x.Status == BackgroundTaskStatusEnum.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, BackgroundTaskStatusEnum.CancelRequested)
                .SetProperty(x => x.Message, "正在停止網站匯入")
                .SetProperty(x => x.LastModificationTime, DateTime.Now));
    }

    internal async Task<bool> PauseSiteCrawlForQuotaAsync(BackgroundTaskRecord task, string result, string pending)
    {
        await using var db = CreateDb();
        return await SiteCrawlQuery(db, task).Where(x => x.Status == BackgroundTaskStatusEnum.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, BackgroundTaskStatusEnum.Queued)
                .SetProperty(x => x.ResultJson, result)
                .SetProperty(x => x.AiQuotaSiteCrawlCheckpoint, pending)
                .SetProperty(x => x.AiQuotaResumeQueuedAtUtc, (DateTime?)null)
                .SetProperty(x => x.Message, "使用量到達上限，請聯繫管理者")
                .SetProperty(x => x.LastModificationTime, DateTime.Now)) == 1;
    }

    public async Task<bool> FinishSiteCrawlAsync(BackgroundTaskRecord task, BackgroundTaskStatusEnum expected,
        BackgroundTaskStatusEnum status, string message, string resultJson, string? error = null)
    {
        await using var db = CreateDb();
        var now = DateTime.Now;
        return await SiteCrawlQuery(db, task).Where(x => x.Status == expected)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.AiQuotaSiteCrawlCheckpoint, (string?)null)
                .SetProperty(x => x.AiQuotaResumeQueuedAtUtc, (DateTime?)null)
                .SetProperty(x => x.Progress, x => status == BackgroundTaskStatusEnum.Succeeded ? 100 : x.Progress)
                .SetProperty(x => x.Message, message)
                .SetProperty(x => x.Error, error)
                .SetProperty(x => x.ResultJson, resultJson)
                .SetProperty(x => x.ActiveKey, (string?)null)
                .SetProperty(x => x.CompletionTime, now)
                .SetProperty(x => x.LastModificationTime, now)) == 1;
    }

    private static Task<int> CloseStaleSiteCrawlAsync(
        CokerDbContext db, BackgroundTaskRecord task, DateTime staleBefore, DateTime now)
    {
        var canceled = task.Status == BackgroundTaskStatusEnum.CancelRequested;
        return SiteCrawlQuery(db, task)
            .Where(x => x.Status == task.Status && (x.LastModificationTime ?? x.CreationTime) <= staleBefore)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, canceled ? BackgroundTaskStatusEnum.Canceled : BackgroundTaskStatusEnum.Failed)
                .SetProperty(x => x.Message, canceled ? "網站匯入已取消" : "網站匯入任務逾時")
                .SetProperty(x => x.ActiveKey, (string?)null)
                .SetProperty(x => x.ResultJson, x => x.ResultJson ?? SiteCrawlBackgroundJob.EmptyResult)
                .SetProperty(x => x.CompletionTime, now)
                .SetProperty(x => x.LastModificationTime, now));
    }

    private static IQueryable<BackgroundTaskRecord> SiteCrawlQuery(CokerDbContext db, BackgroundTaskRecord task)
        => db.BackgroundTasks.Where(x => x.Id == task.Id && x.Type == BackgroundTaskTypeEnum.SiteCrawl
            && x.FK_WebsiteId == task.FK_WebsiteId && x.FK_UserId == task.FK_UserId
            && !x.IsDeleted && x.ActiveKey != null);
}
