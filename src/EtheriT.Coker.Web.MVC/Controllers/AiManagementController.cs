using EtheriT.Coker.Application;
using EtheriT.Coker.Application.ImportLogs;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AiManagementController(LoginUserData user, AiObservationService observations, ImportLogService importLogs) : Controller
{
    // 沒帶 taskId＝每次匯入的清單；有帶＝那一次的明細。共用同一個 Action 才吃得到選單權限。
    [HttpGet]
    public async Task<IActionResult> ImportLogs(ImportLogFilter filter, long? taskId, int page = 1, CancellationToken token = default)
    {
        if (!HttpContext.GetPermission().CanVisble) return Forbid();
        ViewData["Title"] = "AiImportLog";
        var websiteId = await user.GetWebsiteId();
        return View(taskId is { } id
            ? await importLogs.DetailAsync(websiteId, id, await user.isSystemUser(), token)
            : await importLogs.ListAsync(websiteId, filter, page, token));
    }

    [HttpGet]
    public async Task<IActionResult> Memory(int page = 1, CancellationToken token = default, string kind = "preferences")
    {
        if (!HttpContext.GetPermission().CanVisble) return Forbid();
        ViewData["Title"] = "AiMemory";
        return View(await observations.Memories(await user.GetWebsiteId(), await user.GetUserId(), page, token, "site"));
    }

    [HttpGet]
    public async Task<IActionResult> Knowledge()
    {
        if (!await user.IsPlatformAdministrator() || !HttpContext.GetPermission().CanVisble) return Forbid();
        ViewData["Title"] = "AiSystemKnowledge";
        return View(SystemAiKnowledge.Features);
    }

    [HttpGet]
    public async Task<IActionResult> Personal(int page = 1, CancellationToken token = default)
    {
        if (!HttpContext.GetPermission().CanVisble) return Forbid();
        ViewData["Title"] = "AiPersonal";
        ViewData["CanEditPreference"] = HttpContext.GetPermission().CanUpdate;
        ViewData["PreferenceEndpoint"] = "PersonalPreference";
        return View(await observations.Memories(await user.GetWebsiteId(), await user.GetUserId(), page, token, "person"));
    }

    [HttpGet]
    public async Task<IActionResult> Activity(int page = 1, CancellationToken token = default)
    {
        if (!HttpContext.GetPermission().CanVisble) return Forbid();
        ViewData["Title"] = "AiActivity";
        return View(await observations.Runs(await user.GetWebsiteId(), await user.GetUserId(), page, token));
    }
}
