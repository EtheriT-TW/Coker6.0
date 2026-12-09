using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EtheriT.Coker.Application.ImportLogs;

public sealed class ImportLogFilter
{
    public BackgroundTaskTypeEnum? Type { get; set; }
    public ImportLogLevelEnum? Level { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public sealed class ImportLogGroup
{
    public long TaskId { get; set; }
    public BackgroundTaskTypeEnum Type { get; set; }
    public string SourceName { get; set; } = "";
    public DateTime LastTime { get; set; }
    public string? FatalMessage { get; set; }
    public int Errors { get; set; }
    public int Warnings { get; set; }
    // 有「開始匯入」紀錄；舊資料、偵測與文章匯入沒有
    public bool HasRecord { get; set; }
    public string? ResultMessage { get; set; }
    public bool IsDetect { get; set; }
    public bool IsRunning { get; set; }
}

public sealed record ImportLogPage(
    IReadOnlyList<ImportLogGroup> Groups,
    IReadOnlyList<ImportLog> Items,
    ImportLogFilter Filter,
    long? TaskId,
    int Page,
    int Total,
    int PageSize);

public sealed class ImportLogService(DbContextOptions<CokerDbContext> dbOptions, ILogger<ImportLogService> logger)
{
    public const int PageSize = 20;

    // 用獨立的 DbContext：匯入失敗時原本的 DbContext 可能帶著存不進去的資料。
    // 寫紀錄失敗只記 log，不能中斷匯入。
    public async Task WriteAsync(BackgroundTaskRecord task, string sourceName, ImportLogBuffer buffer)
    {
        var entries = buffer.Drain();
        if (entries.Count == 0) return;
        try
        {
            await using var db = new CokerDbContext(dbOptions);
            var now = DateTime.Now;
            db.ImportLogs.AddRange(entries.Select(entry => new ImportLog
            {
                FK_WebsiteId = task.FK_WebsiteId,
                FK_UserId = task.FK_UserId,
                FK_BackgroundTaskId = task.Id,
                Type = task.Type,
                Level = entry.Level,
                SourceName = Cut(sourceName, 255)!,
                Stage = Cut(entry.Stage, 50)!,
                Subject = Cut(entry.Subject, 255),
                PageUrl = Cut(entry.PageUrl, 1000),
                Message = Cut(entry.Message, 1000)!,
                Detail = Cut(entry.Detail, 8000),
                CreationTime = now,
                CreatorUserId = task.FK_UserId
            }));
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not write {Count} import logs for task {TaskId}", entries.Count, task.Id);
        }
    }

    public async Task<ImportLogPage> ListAsync(long websiteId, ImportLogFilter filter, int page, CancellationToken token)
    {
        page = Math.Clamp(page, 1, 10000);
        await using var db = new CokerDbContext(dbOptions);
        var query = db.ImportLogs.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted);
        if (filter.Type is { } type) query = query.Where(x => x.Type == type);
        if (filter.Level == ImportLogLevelEnum.Info)
            query = query.Where(x => !db.ImportLogs.Any(y => y.FK_BackgroundTaskId == x.FK_BackgroundTaskId
                && !y.IsDeleted && y.Level != ImportLogLevelEnum.Info));
        else if (filter.Level is { } level)
            query = query.Where(x => db.ImportLogs.Any(y => y.FK_BackgroundTaskId == x.FK_BackgroundTaskId
                && !y.IsDeleted && y.Level == level));
        if (filter.From is { } from) query = query.Where(x => x.CreationTime >= from.Date);
        if (filter.To is { } to) query = query.Where(x => x.CreationTime.Date <= to.Date);

        var total = await query.Select(x => x.FK_BackgroundTaskId).Distinct().CountAsync(token);
        var groups = await query
            .GroupBy(x => new { x.FK_BackgroundTaskId, x.Type })
            .OrderByDescending(g => g.Key.FK_BackgroundTaskId)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(g => new ImportLogGroup
            {
                TaskId = g.Key.FK_BackgroundTaskId,
                Type = g.Key.Type,
                SourceName = g.Max(x => x.SourceName) ?? "",
                LastTime = g.Max(x => x.CreationTime),
                FatalMessage = g.Max(x => x.Level == ImportLogLevelEnum.Fatal ? x.Message : null),
                Errors = g.Count(x => x.Level == ImportLogLevelEnum.Error),
                Warnings = g.Count(x => x.Level == ImportLogLevelEnum.Warning),
                HasRecord = g.Count(x => x.Level == ImportLogLevelEnum.Info) > 0,
                ResultMessage = g.Max(x => x.Level == ImportLogLevelEnum.Info
                    && x.Stage == ImportLogBuffer.ResultStage ? x.Message : null),
                IsDetect = g.Count(x => x.Stage != "偵測") == 0
            })
            .ToListAsync(token);

        // ActiveKey 還在＝背景任務還沒結束。
        var taskIds = groups.Select(x => x.TaskId).ToList();
        var activeIds = await db.BackgroundTasks.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && taskIds.Contains(x.Id) && x.ActiveKey != null)
            .Select(x => x.Id)
            .ToListAsync(token);
        foreach (var group in groups) group.IsRunning = activeIds.Contains(group.TaskId);
        return new(groups, [], filter, null, page, total, PageSize);
    }

    // includeDetail：只有系統人員才從資料庫取出完整例外。
    public async Task<ImportLogPage> DetailAsync(long websiteId, long taskId, bool includeDetail, CancellationToken token)
    {
        await using var db = new CokerDbContext(dbOptions);
        var items = await db.ImportLogs.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && x.FK_BackgroundTaskId == taskId && !x.IsDeleted)
            .OrderByDescending(x => x.Level).ThenBy(x => x.Id)
            .Select(x => new ImportLog
            {
                Id = x.Id,
                Type = x.Type,
                Level = x.Level,
                SourceName = x.SourceName,
                Stage = x.Stage,
                Subject = x.Subject,
                PageUrl = x.PageUrl,
                Message = x.Message,
                CreationTime = x.CreationTime,
                Detail = includeDetail ? x.Detail : null
            })
            .ToListAsync(token);
        return new([], items, new(), taskId, 1, items.Count, PageSize);
    }

    private static string? Cut(string? value, int max) => value?.Length > max ? value[..max] : value;
}
