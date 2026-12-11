using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AiUsageSummary(string Feature, string Model, long Calls, long Input, long Output, long CacheRead, DateTime? LatestCallUtc, long? LatestCallId);

public sealed record AiUsageReport(long WebsiteId, DateOnly From, DateOnly To, string? Feature,
    AiObservationPage<AiUsageSummary> Summary, AiUsageSummary Total, AiObservationPage<AiUsageLog> Details)
{
    public AiQuotaView? Quota { get; init; }
}

public sealed class AiUsageQueryService(CokerDbContext db)
{
    internal static readonly TimeSpan DisplayOffset = TimeSpan.FromHours(8);

    public async Task<AiUsageReport> ReadAsync(long websiteId, DateOnly? from, DateOnly? to, string? feature, int page, int summaryPage,
        CancellationToken token)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Add(DisplayOffset));
        var start = from ?? new DateOnly(today.Year, today.Month, 1);
        var end = to ?? new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
        // Keep date math inside the UTC DateTime range and at most one calendar year inclusive.
        var firstDate = DateOnly.MinValue.AddDays(1);
        var lastDate = DateOnly.MaxValue.AddDays(-1);
        start = start < firstDate ? firstDate : start > lastDate ? lastDate : start;
        var latestEnd = start.Year == DateOnly.MaxValue.Year ? lastDate : start.AddYears(1).AddDays(-1);
        end = end < start ? start : end > latestEnd ? latestEnd : end;
        var fromUtc = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), DisplayOffset).UtcDateTime;
        var toUtc = new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue), DisplayOffset).UtcDateTime;
        feature = feature?.Trim();
        if (string.IsNullOrEmpty(feature)) feature = null;

        var query = db.AiUsageLogs.AsNoTracking()
            .Where(x => websiteId > 0 && x.FK_WebsiteId == websiteId && x.CreatedAtUtc >= fromUtc && x.CreatedAtUtc < toUtc);
        if (feature is not null) query = query.Where(x => x.Feature == feature);

        var summary = await query.GroupBy(x => new { x.Feature, x.Model })
            .Select(g => new AiUsageSummary(g.Key.Feature, g.Key.Model, g.LongCount(),
                g.Sum(x => (long)(x.InputTokens ?? 0)), g.Sum(x => (long)(x.OutputTokens ?? 0)),
                g.Sum(x => (long)(x.CacheReadTokens ?? 0)), g.Max(x => x.CreatedAtUtc),
                g.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Select(x => (long?)x.Id).FirstOrDefault()))
            .ToListAsync(token);
        var sorted = summary.OrderByDescending(x => x.LatestCallUtc)
            .ThenByDescending(x => x.LatestCallId).ToArray();
        var total = new AiUsageSummary("", "", summary.Sum(x => x.Calls), summary.Sum(x => x.Input),
            summary.Sum(x => x.Output), summary.Sum(x => x.CacheRead), null, null);

        const int pageSize = 25;
        summaryPage = Math.Clamp(summaryPage, 1, Math.Max(1, (sorted.Length - 1) / pageSize + 1));
        var summaryItems = sorted.Skip((summaryPage - 1) * pageSize).Take(pageSize).ToArray();

        var count = await query.CountAsync(token);
        page = Math.Clamp(page, 1, Math.Max(1, (count - 1) / pageSize + 1));
        var details = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new(websiteId, start, end, feature, new(summaryItems, summaryPage, sorted.Length, pageSize),
            total, new(details, page, count, pageSize));
    }
}
