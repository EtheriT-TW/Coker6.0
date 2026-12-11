using EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

internal sealed record AiOfficialPrice(string Provider, string Model, decimal Input, decimal Output, decimal CacheRead, decimal CacheWrite);

internal static class AiOfficialPriceCatalog
{
    // Checked against provider documentation on 2026-12-11. USD per million tokens,
    // standard first-party rates, excluding Batch, priority, audio and storage per hour.
    // Include only named models or explicitly verified snapshots. Do not guess by prefix.
    internal static IReadOnlyList<AiOfficialPrice> Prices { get; } =
    [
        // https://developers.openai.com/api/docs/pricing
        new("openai", "gpt-6.2-astra", 8m, 40m, .40m, 10m),
        new("openai", "gpt-6.2-sol", 2m, 10m, .10m, 2.50m),
        new("openai", "gpt-6-astra", 10m, 50m, 1m, 12.50m),
        new("openai", "gpt-6.1-sol", 2m, 10m, .10m, 2.50m),
        // The model pages list historical text-token prices for these exact IDs.
        new("openai", "gpt-5.4-mini", .75m, 4.50m, .075m, 0m),
        new("openai", "gpt-5.4-mini-2026-03-17", .75m, 4.50m, .075m, 0m),
        new("openai", "gpt-5-mini", .25m, 2m, .025m, 0m),
        new("openai", "gpt-5-mini-2025-08-07", .25m, 2m, .025m, 0m),
        // https://platform.claude.com/docs/en/about-claude/pricing
        // Use the 5-minute cache-write tier; the request does not opt into 1-hour cache writes.
        new("claude", "claude-fable-5-2", 8m, 40m, .20m, 10m),
        new("claude", "claude-opus-5-5", 4m, 20m, .20m, 5m),
        new("claude", "claude-sonnet-5-5", 2m, 10m, .10m, 2.50m),
        new("claude", "claude-opus-4-6", 5m, 25m, .50m, 6.25m),
        new("claude", "claude-sonnet-4-6", 3m, 15m, .30m, 3.75m),
        new("claude", "claude-haiku-4-5", 1m, 5m, .10m, 1.25m),
        new("claude", "claude-haiku-4-5-20251001", 1m, 5m, .10m, 1.25m),
        // https://ai.google.dev/gemini-api/docs/pricing
        new("gemini", "gemini-3.1-flash-lite", .25m, 1.50m, .025m, 0m),
        new("gemini", "gemini-3-flash-preview", .50m, 3m, .05m, 0m),
        new("gemini", "gemini-2.5-flash-lite", .10m, .40m, .01m, 0m)
    ];

    internal static AiOfficialPrice RateOf(AiModelPriceVersion version) =>
        new(version.Provider, version.Model, version.Input, version.Output, version.CacheRead, version.CacheWrite);

    internal static string NormalizeModel(string provider, string model) =>
        provider == "gemini" && model.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? model[7..] : model;
}
