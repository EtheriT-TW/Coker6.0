using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed record SecurityFindingList(IReadOnlyList<SecurityFinding> Items, int Page, int Total,
    int DistinctCves, int OpenCount, int ClosedCount, int ExcludedCount)
{
    public const int PageSize = 50;
    public int TotalPages => Math.Max(1, (Total + PageSize - 1) / PageSize);
    public int FirstItem => Items.Count == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int LastItem => Items.Count == 0 ? 0 : FirstItem + Items.Count - 1;
}

public static class SecurityFindingQuery
{
    public static async Task<SecurityFindingList> LoadAsync(CokerDbContext db, int page, bool showClosed, CancellationToken token)
    {
        var excluded = await db.SecurityFindings.AsNoTracking()
            .CountAsync(x => x.IsClosed && x.AssessmentKind == "NotApplicable", token);
        // Retain the identity and audit trail to prevent rediscovery; excluded products are not risk history.
        var all = db.SecurityFindings.AsNoTracking().Where(x => !x.IsClosed || x.AssessmentKind != "NotApplicable");
        var closed = await all.CountAsync(x => x.IsClosed, token);
        var open = await all.CountAsync(x => !x.IsClosed, token);
        var query = all.Where(x => showClosed || !x.IsClosed);
        var total = showClosed ? open + closed : open;
        var current = Math.Clamp(page, 1, Math.Max(1, (total + SecurityFindingList.PageSize - 1) / SecurityFindingList.PageSize));
        var cves = await query.Select(x => x.Cve).Distinct().CountAsync(token);
        // Re-evaluating a finding must not move it between pages just because its timestamp changed.
        var rows = await query.OrderByDescending(x => x.Id).Skip((current - 1) * SecurityFindingList.PageSize)
            .Take(SecurityFindingList.PageSize).ToListAsync(token);
        return new(rows, current, total, cves, open, closed, excluded);
    }
}
