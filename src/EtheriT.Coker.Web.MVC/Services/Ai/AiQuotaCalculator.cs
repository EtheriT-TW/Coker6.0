using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AiQuotaEstimate(decimal Remaining, decimal? Days, decimal WindowDays, bool MissingPrices);

public sealed class AiQuotaCalculator(CokerDbContext db)
{
    internal async Task<AiQuotaEstimate?> GetAsync(WebsiteAiSettings settings, WebsiteAiQuotaState? state,
        DateTime now, CancellationToken token)
    {
        if (settings.EffectiveProvider == "self" || state is not { EstimateInvalid: false, Balance: decimal balance, CalibratedAtUtc: DateTime calibrated }
            || state.CalibrationAccount != AiQuotaService.Account(settings))
            return null;

        var start = now.AddDays(-7) > calibrated ? now.AddDays(-7) : calibrated;
        var days = (decimal)(now - start).TotalDays;
        var provider = settings.EffectiveProvider;
        var official = AiOfficialPriceCatalog.Prices.Where(x => x.Provider == provider)
            .ToDictionary(x => x.Model, StringComparer.OrdinalIgnoreCase);
        var versions = db.Set<AiModelPriceVersion>().AsNoTracking()
            .Where(x => x.Provider == provider && x.FK_WebsiteId == null && x.EffectiveAtUtc <= now);
        var history = await versions.Where(x => x.EffectiveAtUtc > calibrated)
            .Concat(versions.Where(x => x.EffectiveAtUtc <= calibrated
                && !versions.Any(newer => newer.Model == x.Model && newer.EffectiveAtUtc <= calibrated
                    && newer.EffectiveAtUtc > x.EffectiveAtUtc)))
            .ToListAsync(token);
        var officialHistory = history.OrderByDescending(x => x.EffectiveAtUtc)
            .ToLookup(x => x.Model, StringComparer.OrdinalIgnoreCase);
        var totals = db.AiUsageLogs.AsNoTracking()
            .Where(x => x.FK_WebsiteId == settings.WebsiteId && x.Provider == provider && x.CreatedAtUtc > calibrated && x.CreatedAtUtc <= now
                && (x.InputTokens != null || x.OutputTokens != null || x.CacheReadTokens != null || x.CacheWriteTokens != null))
            .Select(x => new
            {
                x.Model, x.CreatedAtUtc, Input = x.InputTokens ?? 0, Output = x.OutputTokens ?? 0,
                Read = x.CacheReadTokens ?? 0, Write = x.CacheWriteTokens ?? 0
            }).AsAsyncEnumerable();
        decimal spent = 0, recent = 0;
        var missing = false;
        await foreach (var usage in totals.WithCancellation(token))
        {
            var model = AiOfficialPriceCatalog.NormalizeModel(provider, usage.Model);
            decimal cost;
            if (officialHistory[model].FirstOrDefault(x => x.EffectiveAtUtc <= usage.CreatedAtUtc) is { } version)
                cost = Cost(version.Input, version.Output, version.CacheRead, version.CacheWrite, usage.Input, usage.Output, usage.Read, usage.Write);
            else if (official.TryGetValue(model, out var standard))
                cost = Cost(standard.Input, standard.Output, standard.CacheRead, standard.CacheWrite, usage.Input, usage.Output, usage.Read, usage.Write);
            else
            {
                missing = true;
                continue;
            }
            spent += cost;
            if (usage.CreatedAtUtc >= start) recent += cost;
        }
        var remaining = balance - spent;
        return new(remaining, days >= 3 && recent > 0 ? Math.Max(0, remaining) / (recent / days) : null, days, missing);
    }

    private static decimal Cost(decimal inputRate, decimal outputRate, decimal readRate, decimal writeRate,
        long input, long output, long read, long write)
    {
        // OpenAI/Gemini report cached reads within input. The parser also adds Claude cache
        // reads and writes into its stored input total. Charge all cached tokens separately.
        // OpenAI output already includes reasoning; the Gemini parser adds thoughts to output.
        // Claude output is stored as reported. Never bill ReasoningTokens again.
        var uncached = Math.Max(0, input - read - write);
        return (uncached * inputRate + output * outputRate + read * readRate + write * writeRate) / 1_000_000m;
    }
}
