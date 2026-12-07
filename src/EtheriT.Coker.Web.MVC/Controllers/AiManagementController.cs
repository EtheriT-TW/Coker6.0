using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AiManagementController(LoginUserData user, AiObservationService observations) : Controller
{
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
