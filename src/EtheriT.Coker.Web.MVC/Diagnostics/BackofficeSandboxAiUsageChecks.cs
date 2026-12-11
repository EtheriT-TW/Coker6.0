using System.Net;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AiQuotaContracts(BackofficeSandbox box)
    {
        Require(AiQuotaError.IsExhausted("openai", 429, """{"error":{"code":"insufficient_quota"}}""")
            && AiQuotaError.IsExhausted("openai", 429, """{"error":{"code":"credit_balance_exhausted"}}""")
            && AiQuotaError.IsExhausted("claude", 400, """{"error":{"type":"invalid_request_error","message":"Your credit balance is too low"}}""")
            && !AiQuotaError.IsExhausted("claude", 400, """{"error":{"type":"invalid_request_error","message":"Invalid model"}}""")
            && !AiQuotaError.IsExhausted("openai", 429, """{"error":{"code":"rate_limit_exceeded"}}""")
            && !AiQuotaError.IsExhausted("gemini", 429, """{"error":{"status":"RESOURCE_EXHAUSTED"}}"""),
            "Only explicit billing exhaustion can suspend a site.");

        const long site = 999000001;
        var at = new DateTime(2030, 1, 10, 0, 0, 0, DateTimeKind.Utc);
        var settings = new WebsiteAiSettings { WebsiteId = site, Provider = "claude", ApiKey = "test-key" };
        var state = new WebsiteAiQuotaState { FK_WebsiteId = site, Balance = 10, CalibratedAtUtc = at,
            CalibrationAccount = AiQuotaService.Account(settings) };
        box.Db.Add(new AiModelPriceVersion
        {
            Provider = "claude", Model = "cost-fixture", EffectiveAtUtc = at,
            Input = 2, Output = 4, CacheRead = 1, CacheWrite = 3
        });
        box.Db.AiUsageLogs.AddRange(Usage(site, "cost-fixture", at.AddDays(1)), Usage(site + 1, "cost-fixture", at.AddDays(1)),
            Usage(site, "cost-fixture", at), Usage(site, "missing-fixture", at.AddDays(1)));
        await box.Db.SaveChangesAsync();
        box.Db.ChangeTracker.Clear();
        var calc = new AiQuotaCalculator(box.Db);
        var underThree = await calc.GetAsync(settings, state, at.AddDays(2.5), default);
        var estimate = await calc.GetAsync(settings, state, at.AddDays(4), default);
        Require(underThree is { Days: null }
            && estimate is { Remaining: 4m, MissingPrices: true, WindowDays: 4m }
            && estimate.Days == 4m / (6m / 4m),
            "Use only this site's post-calibration tokens, exclude missing prices, and count idle days.");
        box.Db.AiUsageLogs.Add(new AiUsageLog
        {
            FK_WebsiteId = site, Provider = "openai", Model = "gpt-5.4-mini", Feature = "fixture",
            CreatedAtUtc = at.AddDays(1), InputTokens = 1_000_000, OutputTokens = 1_000_000
        });
        await box.Db.SaveChangesAsync();
        var openAi = new WebsiteAiSettings { WebsiteId = site, Provider = "openai", ApiKey = "test-key" };
        var openAiState = new WebsiteAiQuotaState { FK_WebsiteId = site, Balance = 10, CalibratedAtUtc = at,
            CalibrationAccount = AiQuotaService.Account(openAi) };
        Require(await calc.GetAsync(openAi, openAiState, at.AddDays(4), default)
            is { Remaining: 4.75m, MissingPrices: false }, "Official pricing must work without saving a custom rate.");
        box.Db.Add(new WebsiteAiModelPrice { FK_WebsiteId = site, Provider = "openai", Model = "gpt-5.4-mini", Input = 1m, Output = 2m });
        await box.Db.SaveChangesAsync();
        Require(await calc.GetAsync(openAi, openAiState, at.AddDays(4), default)
            is { Remaining: 4.75m, MissingPrices: false }, "Legacy tenant prices must not override official rates.");
        state.EstimateInvalid = true;
        Require(await calc.GetAsync(settings, state, at.AddDays(4), default) is null, "Invalidated estimates must be hidden.");

        state.SuspendedAtUtc = at;
        state.SuspensionReason = AiQuotaError.Reported;
        box.Db.Add(state);
        await box.Db.SaveChangesAsync();
        settings.Enabled = true;
        settings.Model = "cost-fixture";
        var http = new AiFixtureClients { Status = HttpStatusCode.TooManyRequests, Body = """{"error":{"type":"rate_limit_error"}}""" };
        var client = new AiClient(http, NullLogger<AiClient>.Instance, box.Services.GetRequiredService<AiUsageRecorder>(),
            box.Services.GetRequiredService<IServiceScopeFactory>());
        var input = new AiChatInput("Reply briefly", [new("user", "Fixture")]);
        var blocked = await client.ChatAsync(settings, input, default);
        Require(blocked.QuotaExhausted && blocked.Message == AiQuotaError.Message && http.Calls == 0,
            "The suspended site must not send a provider request.");
        settings.WebsiteId = site + 1;
        var rateLimited = await client.ChatAsync(settings, input, default);
        Require(rateLimited.Status == 429 && !rateLimited.QuotaExhausted && http.Calls == 1,
            "The other tenant must still call the provider and preserve normal throttling.");

        static AiUsageLog Usage(long website, string model, DateTime time) => new()
        {
            FK_WebsiteId = website, Model = model, Provider = "claude", Feature = "fixture",
            CreatedAtUtc = time, InputTokens = 2_000_000, OutputTokens = 500_000,
            CacheReadTokens = 500_000, CacheWriteTokens = 500_000, ReasoningTokens = 100_000
        };
    }

    private static async Task AiUsageContracts(BackofficeSandbox box)
    {
        const long site = 999000001;
        var http = new AiFixtureClients();
        var client = new AiClient(http, NullLogger<AiClient>.Instance, box.Services.GetRequiredService<AiUsageRecorder>());
        var settings = new WebsiteAiSettings { WebsiteId = site, Enabled = true, Provider = "openai", Model = "fixture-model", ApiKey = "fixture-key" };
        var input = new AiChatInput("Reply briefly", [new("user", "Fixture")]) { Feature = AiUsageFeatures.ConnectionTest };

        var website = await box.Db.Websites.SingleAsync(x => x.Id == site);
        var originalTitle = website.Title;
        website.Title = "Unsaved fixture change";

        http.Body = """
            {"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"ok"}]}],
             "usage":{"input_tokens":20,"output_tokens":10,"input_tokens_details":{"cached_tokens":4},"output_tokens_details":{"reasoning_tokens":3}}}
            """;
        Require((await client.ChatAsync(settings, input, default)).Status == 200, "A metered response must preserve successful content.");
        Require(await box.Db.Websites.AsNoTracking().Where(x => x.Id == site).Select(x => x.Title).SingleAsync() == originalTitle,
            "The usage recorder must not flush pending changes in the caller's context.");

        settings.Provider = "gemini";
        http.Body = """{"candidates":[{"finishReason":"MAX_TOKENS"}],"usageMetadata":{"promptTokenCount":15,"candidatesTokenCount":5,"thoughtsTokenCount":7,"cachedContentTokenCount":2}}""";
        Require((await client.ChatAsync(settings, input, default)).Status == 422, "Gemini truncation must preserve 422.");

        settings.Provider = "claude";
        http.Body = """{"stop_reason":"end_turn","content":false,"usage":{"input_tokens":8,"cache_read_input_tokens":3,"cache_creation_input_tokens":2,"output_tokens":1}}""";
        Require((await client.ChatAsync(settings, input, default)).Status == 502, "Malformed content must preserve the existing 502.");

        http.Body = """{"stop_reason":"max_tokens","usage":{"output_tokens":2}}""";
        http.Status = HttpStatusCode.TooManyRequests;
        Require((await client.ChatAsync(settings, input, default)).Status == 429, "Provider failures must preserve status mapping.");
        http.Status = HttpStatusCode.OK;
        http.Error = HttpRequestError.ConnectionError;
        Require((await client.ChatAsync(settings, input, default)).Status == 502, "Network exceptions must preserve status mapping.");
        http.Error = null;
        http.Body = """{"stop_reason":"max_tokens"}""";
        Require((await client.ChatAsync(settings, input, default)).Status == 422, "Responses without usage must preserve status.");

        using var beforeSend = new CancellationTokenSource();
        beforeSend.Cancel();
        var calls = http.Calls;
        await ExpectCancellation(beforeSend.Token);
        Require(http.Calls == calls, "An already-canceled call must skip the HTTP handler.");
        http.CancelOnSend = true;
        await ExpectCancellation(default);
        http.CancelOnSend = false;

        var records = await box.Db.AiUsageLogs.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Require(records.Count == 4 && records.All(x => x.FK_WebsiteId == site && x.Feature == input.Feature &&
            x.Model == settings.Model && x.DurationMs >= 0), "Only metered responses and post-dispatch cancellation should be recorded.");
        Require(records[0] is { Outcome: AiUsageLog.Completed, HttpStatus: 200, InputTokens: 20, OutputTokens: 10, CacheReadTokens: 4, ReasoningTokens: 3 } &&
            records[1] is { Outcome: AiUsageLog.NoUsableContent, HttpStatus: 200, InputTokens: 15, OutputTokens: 12, CacheReadTokens: 2, ReasoningTokens: 7 } &&
            records[2] is { Outcome: AiUsageLog.NoUsableContent, HttpStatus: 200, InputTokens: 13, OutputTokens: 1, CacheReadTokens: 3, CacheWriteTokens: 2 } &&
            records[3] is { Outcome: AiUsageLog.Canceled, HttpStatus: 0, InputTokens: null, OutputTokens: null, CacheReadTokens: null, CacheWriteTokens: null, ReasoningTokens: null },
            "Usage normalization, outcomes, provider HTTP status and nullable cancellation counts must match the fixtures.");

        using var partial = System.Text.Json.JsonDocument.Parse("""{"usageMetadata":{"thoughtsTokenCount":4,"cachedContentTokenCount":"bad"}}""");
        Require(AiUsageParser.Read("gemini", partial.RootElement) is { Input: null, Output: 4, CacheRead: null },
            "Missing or malformed optional counts must not prevent parsing available counts.");

        var day = new DateOnly(2000, 12, 11);
        var boundary = new DateTime(2000, 12, 10, 16, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 25; i++) Add(site, input.Feature, boundary);
        Add(site, AiUsageFeatures.AssistantChat, boundary.AddMinutes(2));
        Add(site, input.Feature, boundary.AddMinutes(2));
        Add(site + 1, input.Feature, boundary);
        Add(site, input.Feature, boundary.AddTicks(-1));
        Add(site, input.Feature, boundary.AddDays(1));
        Add(site, AiUsageFeatures.AssistantChat, boundary.AddMinutes(1));
        website.Title = originalTitle;
        await box.Db.SaveChangesAsync();

        var reports = box.Services.GetRequiredService<AiUsageQueryService>();
        var first = await reports.ReadAsync(site, day, day, input.Feature, 1, 1, default);
        var second = await reports.ReadAsync(site, day, day, input.Feature, 2, 1, default);
        Require(first.Summary.Items.Count == 1 && first.Total is { Calls: 26, Input: 52, Output: 78, CacheRead: 26 } &&
            first.Details.Items.Count == 25 && second.Details.Items.Count == 1 &&
            first.Details.Items[^1].Id > second.Details.Items[0].Id,
            "Both aggregates and details must honor site, feature and inclusive dates with stable 25-row pages.");
        var unfiltered = await reports.ReadAsync(site, day, day, null, 1, 1, default);
        Require(unfiltered.Summary.Items.Count == 2 && unfiltered.Summary.Items.All(x => x.LatestCallUtc == boundary.AddMinutes(2)) &&
            unfiltered.Summary.Items.Select(x => x.LatestCallId)
                .SequenceEqual(unfiltered.Details.Items.Take(2).Select(x => (long?)x.Id)),
            "Summary groups must follow the detail order when their latest in-range calls share a timestamp.");
        var capped = await reports.ReadAsync(site, day, day.AddYears(2), input.Feature, 1, 1, default);
        Require(capped.To == day.AddYears(1).AddDays(-1), "The inclusive date range must be capped at one calendar year.");

        const string pagedFeature = AiUsageFeatures.SiteRouteNaming;
        for (var i = 0; i < 26; i++)
            Add(site, pagedFeature, boundary.AddSeconds(i), $"paged-model-{i:D2}");
        Add(site + 1, pagedFeature, boundary, "other-site");
        Add(site, pagedFeature, boundary.AddDays(1), "outside-date");
        await box.Db.SaveChangesAsync();

        var summaryFirst = await reports.ReadAsync(site, day, day, pagedFeature, 2, 1, default);
        var summarySecond = await reports.ReadAsync(site, day, day, pagedFeature, 2, 2, default);
        var detailsFirst = await reports.ReadAsync(site, day, day, pagedFeature, 1, 2, default);
        Require(summaryFirst.Summary.Items.Count == 25 && summarySecond.Summary.Items is [{ Model: "paged-model-00" }] &&
            summaryFirst.Summary.Total == 26 && summarySecond.Summary.Total == 26 &&
            summaryFirst.Details.Page == 2 && summaryFirst.Details.Items.Select(x => x.Id).SequenceEqual(summarySecond.Details.Items.Select(x => x.Id)) &&
            detailsFirst.Details.Page == 1 && detailsFirst.Summary.Page == 2 &&
            detailsFirst.Summary.Items.SequenceEqual(summarySecond.Summary.Items) &&
            summaryFirst.Total is { Calls: 26, Input: 52, Output: 78, CacheRead: 26 } &&
            summaryFirst.Total == summarySecond.Total && summarySecond.Total == detailsFirst.Total,
            "Summary and detail pages must be independent while totals include all filtered groups.");

        void Add(long websiteId, string feature, DateTime timestamp, string model = "aggregated-fixture")
        {
            box.Db.AiUsageLogs.Add(new AiUsageLog
            {
                FK_WebsiteId = websiteId, Feature = feature, Provider = "openai", Model = model,
                HttpStatus = 200, Outcome = AiUsageLog.Completed, CreatedAtUtc = timestamp, InputTokens = 2,
                OutputTokens = 3, CacheReadTokens = 1
            });
        }

        async Task ExpectCancellation(CancellationToken token)
        {
            try { await client.ChatAsync(settings, input, token); }
            catch (OperationCanceledException) { return; }
            throw new InvalidOperationException("Cancellation must propagate to the original caller.");
        }
    }
}
