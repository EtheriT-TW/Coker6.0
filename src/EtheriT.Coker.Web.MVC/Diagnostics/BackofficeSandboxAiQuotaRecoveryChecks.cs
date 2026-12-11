using System.Net;
using EtheriT.Coker.Application.ArticleImports;
using EtheriT.Coker.Application.ArticleTemplates;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AiQuotaRecoveryContracts(BackofficeSandbox box, QuotaFixtureJobs jobs, AiFixtureClients provider)
    {
        const long site = 999000001;
        var settings = box.Services.GetRequiredService<WebsiteAiSettingsService>();
        await settings.SaveAsync(new() { WebsiteId = site, Enabled = true, Provider = "openai", Model = "fixture",
            KeyAction = "replace", ApiKey = "fake-quota-key" }, default);
        var current = await settings.GetAsync(default);
        var quota = box.Services.GetRequiredService<AiQuotaService>();
        var state = await quota.TrackAsync(site, default);
        state.SuspendedAtUtc = null;
        await quota.SaveCalibrationAsync(current, new(site, current.Revision, 5, 10), default);
        var view = await quota.ViewAsync(current, default);
        var otherView = await quota.ViewAsync(new WebsiteAiSettings
        {
            WebsiteId = site + 1, Provider = current.Provider, ApiKey = current.ApiKey
        }, default);
        Require(view.Estimate is { Remaining: 5m } && otherView is { Balance: null, Estimate: null },
            "The usage-page balance must come only from the selected site's calibration.");
        var worker = box.Services.GetRequiredService<AiQuotaJob>();
        await Task.WhenAll(worker.EvaluateAsync(site, default), worker.EvaluateAsync(site, default));
        await worker.EvaluateAsync(site, default);
        Require(await box.Db.Set<WebsiteAiQuotaNotification>().CountAsync(x => x.FK_WebsiteId == site) == 1,
            "One calibration must produce only one warning across overlapping evaluations.");
        box.Db.ChangeTracker.Clear();
        await quota.SaveCalibrationAsync(current, new(site, current.Revision, 6, 10), default);
        await worker.EvaluateAsync(site, default);
        Require(await box.Db.Set<WebsiteAiQuotaNotification>().CountAsync(x => x.FK_WebsiteId == site) == 2,
            "A new calibration can produce one new warning.");

        box.Db.ChangeTracker.Clear();
        var client = box.Services.GetRequiredService<IAiClient>();
        var input = new AiChatInput("Reply briefly", [new("user", "Fixture")]);
        provider.Status = HttpStatusCode.TooManyRequests;
        provider.Body = """{"error":{"code":"rate_limit_exceeded","message":"Try again later"}}""";
        Require(await client.ChatAsync(current, input, default) is { Status: 429, QuotaExhausted: false }
            && !await quota.IsSuspendedAsync(site, default),
            "A temporary provider 429 must preserve availability.");

        provider.Body = """{"error":{"code":"insufficient_quota","message":"No credits remaining; fake-quota-key"}}""";
        Require(await client.ChatAsync(current, input, default) is { QuotaExhausted: true, Message: AiQuotaError.Message }
            && await quota.ReadAsync(site, default) is { SuspensionReason: AiQuotaError.Reported, SuspendedAtUtc: not null },
            "A real AiClient call receiving the offline quota payload must persist the site's suspension.");
        var callsBeforeBlock = provider.Calls;
        Require(await client.ChatAsync(current, input, default) is { QuotaExhausted: true, ModelCalls: 0 }
            && provider.Calls == callsBeforeBlock, "A suspended site must not send another model request.");
        Require(!await box.Db.Set<WebsiteAiQuotaNotification>().AnyAsync(x => x.FK_WebsiteId == site && x.Body.Contains("fake-quota-key")),
            "The provider payload stored for the administrator must redact the fixture key.");
        var tasks = box.Services.GetRequiredService<BackgroundTaskService>();
        var task = await tasks.CreateArticleImportTaskAsync(site, site);
        var batch = new ArticleImportBatch { FK_WebsiteId = site, FK_BackgroundTaskId = task.Id, TemplateKey = "vendor-profile" };
        box.Db.Add(batch);
        await box.Db.SaveChangesAsync();
        var completed = new ArticleImportRow { FK_ArticleImportBatchId = batch.Id, RowNumber = 2,
            Status = ArticleImportRowStatusEnum.Ready, FieldDataJson = "{}" };
        var pending = new ArticleImportRow { FK_ArticleImportBatchId = batch.Id, RowNumber = 3,
            Status = ArticleImportRowStatusEnum.Pending, SourceJson = """{"標題":"待處理"}""" };
        box.Db.AddRange(completed, pending);
        await box.Db.SaveChangesAsync();
        Require(await tasks.TryStartArticleImportScanAsync(task.Id, site)
            && await tasks.PauseArticleImportForQuotaAsync(task.Id, site, batch.Id, AiQuotaError.Message),
            "Quota exhaustion must park the running import.");

        box.Db.ChangeTracker.Clear();
        await worker.QueuePausedBatchesAsync(box.Services, box.Db, DateTime.UtcNow, default);
        Require(jobs.Enqueued.Count == 0, "A suspended site's import must stay paused.");
        await worker.RecoverAsync(default);
        Require(provider.Calls == callsBeforeBlock + 1 && await quota.IsSuspendedAsync(site, default),
            "The Hangfire recovery entry point must probe a suspended site and leave it paused while credits are exhausted.");
        provider.Status = HttpStatusCode.OK;
        provider.Body = """
            {"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"{\"ok\":true}"}]}]}
            """;
        await worker.RecoverAsync(default);
        Require(provider.Calls == callsBeforeBlock + 2, "A funded provider should receive one recovery probe.");
        await worker.RecoverAsync(default);
        Require(provider.Calls == callsBeforeBlock + 2, "Recovery must skip a reopened site.");
        Require(await quota.ReadAsync(site, default) is { EstimateInvalid: true, SuspendedAtUtc: null },
            "A successful probe must reopen the site and invalidate the estimate.");
        Require(await quota.ViewAsync(current, default) is { EstimateInvalid: true, Estimate: null },
            "The usage-page balance must hide the invalidated estimate.");
        Require(await client.ChatAsync(current, input, default) is { Status: 200, QuotaExhausted: false },
            "A normal generation request must work after the recovery job reopens the site.");
        await worker.QueuePausedBatchesAsync(box.Services, box.Db, DateTime.UtcNow, default);
        await worker.QueuePausedBatchesAsync(box.Services, box.Db, DateTime.UtcNow, default);
        var queued = jobs.Enqueued.Single();
        Require(queued.Type == typeof(ArticleImportBackgroundJob) && queued.Method.Name == nameof(ArticleImportBackgroundJob.Scan)
            && (long)queued.Args[0] == task.Id && (long)queued.Args[1] == batch.Id,
            "Recovery must enqueue the original task and batch exactly once.");
        Require(await tasks.TryStartArticleImportScanAsync(task.Id, site) && !await tasks.TryStartArticleImportScanAsync(task.Id, site),
            "Only one worker may claim the resumed task.");
        box.Db.ChangeTracker.Clear();
        var responder = new QuotaArticleFixture();
        var processor = new ArticleImportProcessor(box.Db, null!, new ArticleImportAiFiller(responder));
        var result = await processor.ProcessAsync(site, site, batch.Id, (_, _) => Task.CompletedTask, () => Task.FromResult(false), default);
        Require(result.ReadyCount == 2 && responder.Calls == 1
            && await box.Db.ArticleImportRows.Where(x => x.Id == completed.Id).Select(x => x.FieldDataJson).SingleAsync() == "{}",
            "Resume must process only the pending row and preserve completed data.");
    }

    private sealed class QuotaFixtureJobs : IBackgroundJobClient
    {
        internal List<Job> Enqueued { get; } = [];
        public string Create(Job job, IState state)
        {
            Enqueued.Add(job);
            return Enqueued.Count.ToString();
        }
        public bool ChangeState(string jobId, IState state, string? expectedState) => false;
    }

    private sealed class QuotaArticleFixture : IWebsiteAiService
    {
        internal int Calls { get; private set; }
        public Task<AiChatResult> ChatAsync(AiChatInput input, CancellationToken token = default)
        {
            Calls++;
            var title = ArticleTemplateCatalog.Get("vendor-profile").PageTitleKey;
            return Task.FromResult(new AiChatResult(200, System.Text.Json.JsonSerializer.Serialize(new
            {
                rows = new[] { new { row = 3, fields = new Dictionary<string, string[]> { [title] = ["待處理"] } } }
            }), ""));
        }
    }
}
