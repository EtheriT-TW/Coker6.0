using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.Mail;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed class AiQuotaJob(IServiceScopeFactory scopes, ILogger<AiQuotaJob> logger)
{
    [DisableConcurrentExecution(90)]
    public async Task RecoverAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        // Cross-site enumeration returns IDs only; each recovery uses its own scoped tenant queries.
        var sites = await db.Set<WebsiteAiQuotaState>().AsNoTracking().Where(x => x.SuspendedAtUtc != null)
            .Select(x => x.FK_WebsiteId).ToListAsync(token);
        foreach (var site in sites)
        {
            try { await RecoverSiteAsync(site, token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogWarning("AI quota recovery failed. Site={Site}, ErrorType={Type}", site, ex.GetType().Name); }
        }
    }

    [DisableConcurrentExecution(90)]
    public async Task RetryEstimatesAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var now = DateTime.UtcNow;
        var sites = await db.Set<WebsiteAiQuotaState>().AsNoTracking()
            .Where(x => x.Balance != null && !x.EstimateInvalid && x.SuspendedAtUtc == null
                && (x.NextProbeAtUtc == null || x.NextProbeAtUtc <= now))
            .Select(x => x.FK_WebsiteId).ToListAsync(token);
        var jobs = scope.ServiceProvider.GetRequiredService<IBackgroundJobClient>();
        foreach (var site in sites)
            jobs.Enqueue<AiQuotaJob>(job => job.EvaluateAsync(site, CancellationToken.None));
    }

    private async Task RecoverSiteAsync(long site, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var quota = services.GetRequiredService<AiQuotaService>();
        var settings = services.GetRequiredService<WebsiteAiSettingsService>();
        var current = await settings.GetForWebsiteAsync(site, token);
        var before = await quota.ReadAsync(site, token);
        if (current.EffectiveProvider == "self" || before?.SuspendedAtUtc == null) return;
        var result = await services.GetRequiredService<AiConnectionProbe>().RunAsync(current, token);
        if (result.Status != 200 || (await settings.GetForWebsiteAsync(site, token)).Revision != current.Revision) return;
        var state = await quota.TrackAsync(site, token);
        if (state.Version != before.Version) return;
        quota.Resume(state, automatic: true);
        await quota.CommitAsync(state, token);
    }

    public async Task EvaluateAsync(long site, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var quota = services.GetRequiredService<AiQuotaService>();
        var calculator = services.GetRequiredService<AiQuotaCalculator>();
        var settings = services.GetRequiredService<WebsiteAiSettingsService>();
        var current = await settings.GetForWebsiteAsync(site, token);
        var snapshot = await quota.ReadAsync(site, token);
        if (snapshot is null || snapshot.SuspendedAtUtc != null) return;
        var now = DateTime.UtcNow;
        var estimate = await calculator.GetAsync(current, snapshot, now, token);
        if (estimate is null) return;
        var warn = snapshot.WarningThreshold is decimal threshold && estimate.Remaining < threshold
            && snapshot.WarnedForCalibrationUtc != snapshot.CalibratedAtUtc;
        var probe = estimate.Remaining <= 0 && (snapshot.NextProbeAtUtc is null || snapshot.NextProbeAtUtc <= now);
        if (!warn && !probe) return;

        var state = await quota.TrackAsync(site, token);
        if (snapshot.Version != state.Version || (await settings.GetForWebsiteAsync(site, token)).Revision != current.Revision) return;
        if (warn)
        {
            state.WarnedForCalibrationUtc = state.CalibratedAtUtc;
            quota.Notify(state, "估算餘額低於警示門檻", $"供應商：{current.EffectiveProvider}\n估算餘額：US$ {estimate.Remaining:F2}");
        }
        if (probe) state.NextProbeAtUtc = now.AddHours(1);
        try { await quota.CommitAsync(state, token); }
        catch (DbUpdateConcurrencyException) { return; }
        if (!probe) return;

        var version = state.Version;
        var result = await services.GetRequiredService<AiConnectionProbe>().RunAsync(current, token);
        if ((await settings.GetForWebsiteAsync(site, token)).Revision != current.Revision) return;
        var after = await quota.ReadAsync(site, token);
        if (after?.Version != version) return;
        if (result.Status == 200)
        {
            state.EstimateInvalid = true;
            quota.Notify(state, "請重新填寫目前餘額", "站台仍可使用 AI。估算餘額已失準，請重新填寫目前餘額。");
        }
        else if (result is AiProviderFailure { QuotaExhausted: true } failure)
        {
            quota.Suspend(state, AiQuotaError.Estimated, current, failure.ProviderStatus, failure.SafeDetail);
        }
        else return;
        await quota.CommitAsync(state, token);
    }

    [DisableConcurrentExecution(90)]
    public async Task DispatchAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var now = DateTime.UtcNow;
        var pending = await db.Set<WebsiteAiQuotaNotification>().AsNoTracking()
            .Where(x => x.SentAtUtc == null && (x.RetryAfterUtc == null || x.RetryAfterUtc <= now))
            .OrderBy(x => x.CreatedAtUtc).Select(x => new { x.FK_WebsiteId, x.Id }).Take(50).ToListAsync(token);
        await QueuePausedBatchesAsync(scope.ServiceProvider, db, now, token);
        foreach (var item in pending)
        {
            try { await SendAsync(item.FK_WebsiteId, item.Id, token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { logger.LogWarning("AI quota mail failed. Site={Site}, ErrorType={Type}", item.FK_WebsiteId, ex.GetType().Name); }
        }
    }

    internal async Task QueuePausedBatchesAsync(IServiceProvider services, CokerDbContext db, DateTime now, CancellationToken token)
    {
        var retryBefore = now.AddMinutes(-10);
        var waiting = await (from task in db.BackgroundTasks.AsNoTracking()
            join state in db.Set<WebsiteAiQuotaState>().AsNoTracking() on task.FK_WebsiteId equals state.FK_WebsiteId
            where task.Status == BackgroundTaskStatusEnum.Queued && !task.IsDeleted && state.SuspendedAtUtc == null
                && (task.Type == BackgroundTaskTypeEnum.ArticleImport || task.Type == BackgroundTaskTypeEnum.SiteCrawl)
                && (task.AiQuotaPausedBatchId != null || task.AiQuotaSiteCrawlCheckpoint != null)
                && (task.AiQuotaResumeQueuedAtUtc == null || task.AiQuotaResumeQueuedAtUtc <= retryBefore)
            select new { task.Id, task.FK_WebsiteId, Batch = task.AiQuotaPausedBatchId }).OrderBy(x => x.Id).Take(50).ToListAsync(token);
        var jobs = services.GetRequiredService<IBackgroundJobClient>();
        foreach (var item in waiting)
        {
            var claim = db.BackgroundTasks.Where(x => x.FK_WebsiteId == item.FK_WebsiteId && x.Id == item.Id
                    && x.Status == BackgroundTaskStatusEnum.Queued && !x.IsDeleted
                    && (x.AiQuotaPausedBatchId != null || x.AiQuotaSiteCrawlCheckpoint != null)
                    && (x.AiQuotaResumeQueuedAtUtc == null || x.AiQuotaResumeQueuedAtUtc <= retryBefore));
            var claimed = db.Database.IsRelational()
                ? await claim.ExecuteUpdateAsync(set => set.SetProperty(x => x.AiQuotaResumeQueuedAtUtc, now), token)
                : await ClaimInMemoryAsync(claim, db, now, token);
            if (claimed == 0) continue;
            try
            {
                if (item.Batch is long batch)
                    jobs.Enqueue<ArticleImportBackgroundJob>(job => job.Scan(item.Id, batch));
                else
                    jobs.Enqueue<SiteCrawlBackgroundJob>(job => job.ResumeQuotaWork(item.Id, CancellationToken.None));
            }
            catch (Exception ex)
            { logger.LogWarning("Paused AI batch enqueue failed. Site={Site}, ErrorType={Type}", item.FK_WebsiteId, ex.GetType().Name); }
        }
    }

    private static async Task<int> ClaimInMemoryAsync(IQueryable<BackgroundTaskRecord> claim, CokerDbContext db, DateTime now, CancellationToken token)
    {
        var record = await claim.SingleOrDefaultAsync(token);
        if (record is null) return 0;
        record.AiQuotaResumeQueuedAtUtc = now;
        return await db.SaveChangesAsync(token);
    }

    private async Task SendAsync(long site, Guid id, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var notice = await db.Set<WebsiteAiQuotaNotification>().SingleOrDefaultAsync(x => x.FK_WebsiteId == site && x.Id == id, token);
        if (notice is null || notice.SentAtUtc != null) return;
        notice.RetryAfterUtc = DateTime.UtcNow.AddHours(1);
        await db.SaveChangesAsync(token);
        if (!await db.Websites.AnyAsync(x => x.Id == site && !x.IsDeleted, token)) return;
        // As in LoginUserData.CheckedWebSiteId, an active system-maintenance role has access to active sites.
        var recipients = await (from person in db.Users
            join mapping in db.MappingUserAndRoles on person.Id equals mapping.UserId
            join role in db.Roles on mapping.RoleId equals role.Id
            where !person.IsDeleted && !mapping.IsDeleted && !role.IsDeleted
                && role.Type == RoleTypeEnum.系統維護 && person.Email != null && person.Email != ""
            select new { person.Name, person.Email }).Distinct().ToListAsync(token);
        if (recipients.Count == 0) return;
        var message = new SenderDto { Subject = notice.Subject, TextBody = notice.Body };
        message.Recipients.AddRange(recipients.Select(x => new MailUserDataDto { Name = x.Name, Email = x.Email! }));
        if (!(await scope.ServiceProvider.GetRequiredService<MailAppService>().sendSystemMail(message)).Success) return;
        notice.SentAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(token);
    }
}
