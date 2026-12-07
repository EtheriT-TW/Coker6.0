using System.Net;
using System.Reflection;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Processor;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Controllers.api;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using HtmlAgilityPack;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task HistoricalMaintenance(BackofficeSandbox box)
    {
        var manager = DispatchProxy.Create<IRecurringJobManager, MaintenanceRecurringJobsFixture>();
        var recurring = (MaintenanceRecurringJobsFixture)(object)manager;
        new BackgroundJobService(manager, Options.Create(new ECPayPaymentReconciliationOptions())).InitializeJobs();
        Require(recurring.Removed.Contains("PageTextBackfill") && !recurring.Added.Contains("PageTextBackfill")
            && recurring.Added.Contains("HtmlLegacyAttributeNormalization") && recurring.Added.Contains("RemoteDailyStatistics"),
            "Only the completed PageText daily schedule should retire; HTML repair and daily analytics must remain.");

        var sanitizer = new HtmlSanitizer();
        const string original = "<div id='video' class='YTmodal_frame' link='https://www.youtube.com/watch?v=test&amp;x=1' yttitle='影片'><button>播放</button><p>&lt;em&gt;文字&lt;/em&gt;</p></div>";
        var encoded = original;
        for (var layer = 0; layer <= 3; layer++)
        {
            var normalized = HtmlLegacyAttributeNormalizationJob.NormalizeStoredAttributes(encoded, sanitizer);
            Require(normalized.HasChanges, "Legacy attributes were not detected through the stored encoding layers.");
            var document = new HtmlDocument(); document.LoadHtml(normalized.Html);
            var video = document.GetElementbyId("video");
            Require(video != null && video.Attributes["link"] == null && video.Attributes["yttitle"] == null
                && HtmlEntity.DeEntitize(video.GetAttributeValue("data-link", "")) == "https://www.youtube.com/watch?v=test&x=1"
                && video.GetAttributeValue("data-yt-title", "") == "影片"
                && video.SelectSingleNode("button")?.InnerText == "播放"
                && video.SelectSingleNode("p/em") == null,
                "Video link/title, editor structure or escaped body text was changed incorrectly.");
            Require(!HtmlLegacyAttributeNormalizationJob.NormalizeStoredAttributes(WebUtility.HtmlEncode(normalized.Html), sanitizer).HasChanges,
                "A second pass must not rewrite already normalized content.");
            encoded = WebUtility.HtmlEncode(encoded);
        }
        Require(!HtmlLegacyAttributeNormalizationJob.NormalizeStoredAttributes(null, sanitizer).HasChanges
            && !HtmlLegacyAttributeNormalizationJob.NormalizeStoredAttributes("<p>原文</p>", sanitizer).HasChanges,
            "Empty and unrelated markup must not become repair candidates.");

        const long site = 999000001;
        var failed = new PageTextBackfillState { FK_WebsiteId = site, ContentType = "Article", Status = "CompletedWithErrors",
            FailedCount = 1, LastProcessedId = 10, TargetMaxId = 20, TotalCount = 10 };
        var pending = new PageTextBackfillState { FK_WebsiteId = site, ContentType = "WebMenu", Status = "Pending", LastProcessedId = 7 };
        var completed = new PageTextBackfillState { FK_WebsiteId = site, ContentType = "Prod", Status = "Completed", LastProcessedId = 20 };
        var other = new PageTextBackfillState { FK_WebsiteId = site + 1, ContentType = "Article", Status = "CompletedWithErrors", FailedCount = 2 };
        box.Db.PageTextBackfillStates.AddRange(failed, pending, completed, other);
        await box.Db.SaveChangesAsync();
        var jobs = new MaintenanceJobsFixture { Fail = true };
        var controller = new PageTextMaintenanceController(box.Db, box.Services.GetRequiredService<LoginUserData>(), jobs,
            NullLogger<PageTextMaintenanceController>.Instance);
        Require(await controller.RetryFailed() is ObjectResult { StatusCode: 503 }, "Enqueue failure must not be reported as success.");
        box.Db.ChangeTracker.Clear();
        Require(await box.Db.PageTextBackfillStates.AnyAsync(row => row.Id == failed.Id && row.Status == "Pending" && row.FailedCount == 0),
            "Reset work must remain eligible after an enqueue failure.");
        jobs.Fail = false;
        Require(await controller.RetryFailed() is OkObjectResult && jobs.LastJob?.Type == typeof(PageTextBackfillJob)
            && jobs.LastJob.Method.Name == nameof(PageTextBackfillJob.RunForWebsite)
            && Convert.ToInt64(jobs.LastJob.Args[0]) == site,
            "A repeated manual request must enqueue the current website after failure.");
        Require(await box.Db.PageTextBackfillStates.AnyAsync(row => row.Id == pending.Id && row.LastProcessedId == 7)
            && await box.Db.PageTextBackfillStates.AnyAsync(row => row.Id == completed.Id && row.Status == "Completed" && row.LastProcessedId == 20)
            && await box.Db.PageTextBackfillStates.AnyAsync(row => row.Id == other.Id && row.Status == "CompletedWithErrors" && row.FailedCount == 2),
            "Manual retry reset progress, completed work or another website's state.");
    }

    public class MaintenanceRecurringJobsFixture : DispatchProxy
    {
        public HashSet<string> Added { get; } = new();
        public HashSet<string> Removed { get; } = new();
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name == "AddOrUpdate") { Added.Add((string)args![0]!); return null; }
            if (method?.Name == "RemoveIfExists") { Removed.Add((string)args![0]!); return null; }
            throw new InvalidOperationException("Unexpected recurring job operation: " + method?.Name);
        }
    }

    private sealed class MaintenanceJobsFixture : IBackgroundJobClient
    {
        public bool Fail { get; set; }
        public Job? LastJob { get; private set; }
        public string Create(Job job, IState state)
        {
            if (Fail) throw new InvalidOperationException("Simulated queue outage.");
            LastJob = job;
            return "maintenance-fixture";
        }
        public bool ChangeState(string jobId, IState state, string? expectedState) => throw new InvalidOperationException("Unexpected job state change.");
    }
}
