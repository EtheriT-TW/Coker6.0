using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.BackgroundJob;

// 清除全站資料、還原全站清除的背景任務。和網站爬蟲匯入用同一個 ActiveKey，資料庫的唯一索引保證兩者不會同時執行。
public sealed partial class BackgroundTaskService
{
    public async Task<BackgroundTaskRecord> CreateSiteDataClearTaskAsync(long websiteId, long userId, string resultJson)
    {
        await using var db = CreateDb();
        var now = DateTime.Now;
        var task = new BackgroundTaskRecord
        {
            FK_WebsiteId = websiteId,
            FK_UserId = userId,
            Type = BackgroundTaskTypeEnum.SiteDataClear,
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
                throw new BackgroundTaskConflictException("網站匯入或清除站台資料任務處理中，請等任務完成後再試。");
            throw;
        }
    }

    internal async Task<bool> StartSiteDataClearAsync(long taskId)
    {
        await using var db = CreateDb();
        var now = DateTime.Now;
        return await SiteDataClearQuery(db, taskId).Where(x => x.Status == BackgroundTaskStatusEnum.Queued)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, BackgroundTaskStatusEnum.Running)
                .SetProperty(x => x.Progress, 1)
                .SetProperty(x => x.Message, "正在準備")
                .SetProperty(x => x.StartTime, now)
                .SetProperty(x => x.LastModificationTime, now)) == 1;
    }

    internal async Task UpdateSiteDataClearProgressAsync(long taskId, int progress, string message)
    {
        await using var db = CreateDb();
        await SiteDataClearQuery(db, taskId).Where(x => x.Status == BackgroundTaskStatusEnum.Running)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Progress, Math.Clamp(progress, 1, 99))
                .SetProperty(x => x.Message, message)
                .SetProperty(x => x.LastModificationTime, DateTime.Now));
    }

    public async Task FinishSiteDataClearAsync(long taskId, bool succeeded, string message, string resultJson, string? error)
    {
        await using var db = CreateDb();
        var now = DateTime.Now;
        await SiteDataClearQuery(db, taskId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, succeeded ? BackgroundTaskStatusEnum.Succeeded : BackgroundTaskStatusEnum.Failed)
                .SetProperty(x => x.Progress, 100)
                .SetProperty(x => x.Message, message)
                .SetProperty(x => x.Error, error)
                .SetProperty(x => x.ResultJson, resultJson)
                .SetProperty(x => x.ActiveKey, (string?)null)
                .SetProperty(x => x.CompletionTime, now)
                .SetProperty(x => x.LastModificationTime, now));
    }

    // 站台重啟等中斷時任務來不及寫結果，紀錄會停在執行中並擋住匯入與清除；對照 Hangfire 確定已停止才結束。
    public async Task CloseInterruptedSiteDataClearAsync(long websiteId)
    {
        await using var db = CreateDb();
        var key = SiteCrawlKey(websiteId);
        var task = await db.BackgroundTasks.AsNoTracking().FirstOrDefaultAsync(x => x.FK_WebsiteId == websiteId
            && !x.IsDeleted && x.Type == BackgroundTaskTypeEnum.SiteDataClear && x.ActiveKey == key);
        if (task == null || !IsSiteCrawlInterrupted(task)) return;
        var now = DateTime.Now;
        await SiteDataClearQuery(db, task.Id).Where(x => x.Status == task.Status)
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.Status, BackgroundTaskStatusEnum.Failed)
                .SetProperty(x => x.Message, "清除站台資料已中斷")
                .SetProperty(x => x.Error, "背景任務意外中斷。已處理的部分可以從「匯入紀錄」還原。")
                .SetProperty(x => x.ActiveKey, (string?)null)
                .SetProperty(x => x.CompletionTime, now)
                .SetProperty(x => x.LastModificationTime, now));
    }

    public async Task<BackgroundTaskRecord?> GetLatestSiteDataClearAsync(long websiteId, long userId)
    {
        await using var db = CreateDb();
        return await db.BackgroundTasks.AsNoTracking()
            .Where(x => !x.IsDeleted && x.Type == BackgroundTaskTypeEnum.SiteDataClear
                && x.FK_WebsiteId == websiteId && x.FK_UserId == userId && x.ExpireTime > DateTime.Now)
            .OrderByDescending(x => x.Id)
            .FirstOrDefaultAsync();
    }

    private static IQueryable<BackgroundTaskRecord> SiteDataClearQuery(CokerDbContext db, long taskId)
        => db.BackgroundTasks.Where(x => x.Id == taskId && x.Type == BackgroundTaskTypeEnum.SiteDataClear
            && !x.IsDeleted && x.ActiveKey != null);
}
