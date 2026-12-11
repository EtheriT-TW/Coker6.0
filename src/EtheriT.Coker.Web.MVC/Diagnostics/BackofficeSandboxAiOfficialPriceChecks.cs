using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AiOfficialPriceContracts(BackofficeSandbox box)
    {
        const string openAi = """
            Prices per 1M tokens.
            ### Standard pricing data
            | Model | Input | Output | Cached input |
            | --- | --- | --- | --- |
            | gpt-5.4-mini | $0.75 | $4.50 | $0.075 |
            ### Batch pricing data
            | Model | Input | Output | Cached input |
            | gpt-5.4-mini | $0.375 | $2.25 | $0.0375 |
            """;
        const string claude = """
            ## Model pricing
            | Model | Base input tokens | 5m cache writes | 1h cache writes | Cache hits and refreshes | Output tokens |
            | Claude Sonnet Test | $2 / MTok | $2.50 / MTok | $4 / MTok | $0.10 / MTok<sup>1</sup> | $10 / MTok |
            ## Cloud platform pricing
            """;
        const string ids = """
            | Model page | [Claude Sonnet Test](https://platform.claude.com/docs/) |
            | Claude API ID | `claude-sonnet-test` |
            | Claude API alias | `claude-sonnet-test` |
            """;
        const string gemini = """
            # Gemini
            ## Gemini Test  {% id="gemini-test" %}
            {% tab title="Standard" %}
              * Feature
              * Free Tier
              * Paid Tier, per 1M tokens in USD

              ---
              * Input price
              * Free of charge
              * $0.25 (text / image / video)
              $0.50 (audio)

              ---
              * Output price (including thinking tokens)
              * Free of charge
              * $1.50

              ---
              * Context caching price
              * Not available
              * $0.025 (text / image / video)
              $1.00 / 1,000,000 tokens per hour (storage price)
            {% /tab %}
            """;
        var standard = AiOfficialPriceParser.OpenAi(openAi).Single();
        Require(standard is { Input: .75m, Output: 4.50m, CacheRead: .075m }
            && AiOfficialPriceParser.Claude(claude, ids).Single() is { Model: "claude-sonnet-test", CacheWrite: 2.50m, CacheRead: .10m }
            && AiOfficialPriceParser.Gemini(gemini).Single() is { Input: .25m, Output: 1.50m, CacheRead: .025m, CacheWrite: 0 },
            "Use the standard tier and token-based cache prices from each official document.");

        const long site = 999000001;
        const string source = "https://developers.openai.com/api/docs/pricing.md";
        var at = new DateTime(2040, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        // Use a model with no preexisting site override.
        var price = standard with { Model = "official-version-fixture" };
        await AiOfficialPriceSyncJob.SaveAsync(box.Db, "openai", source, [price], at, default);
        await AiOfficialPriceSyncJob.SaveAsync(box.Db, "openai", source, [price], at.AddDays(1), default);
        await AiOfficialPriceSyncJob.SaveAsync(box.Db, "openai", source, [price with { Input = 2m }], at.AddDays(2), default);
        var rejected = false;
        try { await AiOfficialPriceSyncJob.SaveAsync(box.Db, "openai", source, [], at.AddDays(3), default); }
        catch (InvalidDataException) { rejected = true; }
        Require(rejected, "An empty official response must fail validation.");
        Require(await box.Db.Set<AiModelPriceVersion>().CountAsync(x => x.Model == price.Model) == 2,
            "An unchanged fetch and a failed fetch must not create new versions.");

        box.Db.AiUsageLogs.AddRange(Usage(at.AddDays(1)), Usage(at.AddDays(2)), Usage(at.AddDays(3)));
        box.Db.Add(new AiModelPriceVersion
        {
            FK_WebsiteId = site, Provider = "openai", Model = price.Model, Input = 7m,
            EffectiveAtUtc = at.AddDays(3), FetchedAtUtc = at.AddDays(3), LastVerifiedAtUtc = at.AddDays(3)
        });
        box.Db.Add(new AiModelPriceVersion
        {
            FK_WebsiteId = site + 1, Provider = "openai", Model = price.Model, Input = 50m,
            EffectiveAtUtc = at, FetchedAtUtc = at, LastVerifiedAtUtc = at
        });
        await box.Db.SaveChangesAsync();

        var settings = new WebsiteAiSettings { WebsiteId = site, Provider = "openai", ApiKey = "fixture-version-key" };
        var state = new WebsiteAiQuotaState { FK_WebsiteId = site, Balance = 20, CalibratedAtUtc = at,
            CalibrationAccount = AiQuotaService.Account(settings) };
        var estimate = await new AiQuotaCalculator(box.Db).GetAsync(settings, state, at.AddDays(4), default);
        Require(estimate is { Remaining: 15.25m, MissingPrices: false },
            "Bill at the official rate effective for each row and ignore legacy site override versions.");

        AiUsageLog Usage(DateTime timestamp) => new()
        {
            FK_WebsiteId = site, Provider = "openai", Model = price.Model, Feature = "fixture",
            CreatedAtUtc = timestamp, InputTokens = 1_000_000
        };
    }
}
