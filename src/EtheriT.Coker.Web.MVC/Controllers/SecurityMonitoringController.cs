using EtheriT.Coker.Application;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.MVC.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SecurityMonitoringController(LoginUserData user, CokerDbContext db, SecurityMonitoringJob job) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? pageNumber = null, CancellationToken token = default, bool showClosed = false, int? page = null)
    {
        if (!await user.isSystemUser()) return Forbid();
        ViewData["Title"] = "SecurityMonitoring";
        var inventories = await db.SecurityInventories.AsNoTracking().ToListAsync(token);
        var hosts = await db.ProvisioningAgentStatuses.AsNoTracking().Select(x => x.ServerId).ToListAsync(token);
        var listing = await SecurityFindingQuery.LoadAsync(db, pageNumber ?? page ?? 1, showClosed, token);
        return View(new SecurityMonitoringPage(
            inventories.GroupBy(x => x.ServerId).Select(x => x.OrderByDescending(r => r.CollectedAtUtc).ThenByDescending(r => r.Id).First()).ToArray(),
            hosts, await db.SecurityScans.AsNoTracking().OrderByDescending(x => x.Id).Take(30).ToListAsync(token),
            listing, showClosed));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Check(CancellationToken token)
    {
        if (!await user.isSystemUser()) return Forbid();
        try
        {
            await job.RequestAsync(await user.GetUserId(), token);
            TempData["SecurityMessage"] = "檢查已排入佇列；若已有工作進行中，會沿用該工作。請稍後重新整理查看結果。";
        }
        catch (Exception) when (!token.IsCancellationRequested)
        { TempData["SecurityMessage"] = "目前無法派送檢查，請確認排程服務與資料庫狀態。"; }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> InventoryHistory(string serverId, CancellationToken token)
    {
        if (!await user.isSystemUser()) return Forbid();
        ViewData["Title"] = "SecurityMonitoring";
        return View(await db.SecurityInventories.AsNoTracking().Where(x => x.ServerId == serverId)
            .OrderByDescending(x => x.CollectedAtUtc).ThenByDescending(x => x.Id).Take(100).ToListAsync(token));
    }

    [HttpGet]
    public async Task<IActionResult> FindingHistory(long id, CancellationToken token)
    {
        if (!await user.isSystemUser()) return Forbid();
        ViewData["Title"] = "SecurityMonitoring";
        var finding = await db.SecurityFindings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
        if (finding == null) return NotFound();
        return View(new SecurityFindingHistory(finding, await db.SecurityFindingEvents.AsNoTracking().Where(x => x.FindingId == id)
            .OrderByDescending(x => x.Id).Take(100).ToListAsync(token)));
    }
}
