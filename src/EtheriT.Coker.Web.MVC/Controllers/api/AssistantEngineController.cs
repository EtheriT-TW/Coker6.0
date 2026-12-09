using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Web.MVC.Common;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

[ApiController, Authorize, Route("api/AssistantEngine"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantEngineController(LoginUserData user, NavigationProvider navigation, IAiMemoryStore memory, AssistantEngine engine) : ControllerBase
{
    [HttpGet("Navigate")]
    public async Task<IActionResult> Navigate(string feature, long websiteId, CancellationToken token, string operation = "view")
    {
        var authorized = await navigation.BuildAuthorizedSiteAsync(false, "Welcome", "Index");
        var site = await user.GetWebsiteId();
        if (site <= 0 || site != websiteId) return Conflict(new { message = "站台已切換，請重新開啟對話。" });
        if (!AssistantEngine.HasAssistantUse(authorized.Jobs) ||
            !AssistantConversationStyle.Read(await memory.ReadAsync(AssistantConversationStyle.Scope(site), AssistantConversationStyle.MemoryKey, token)).Enabled) return Forbid();
        EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar.JobMenu? target;
        try { target = (await engine.Available(token)).SingleOrDefault(x => x.PageName == feature); }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
        if (target == null) return StatusCode(403, new { message = "這個入口已不可用，請重新詢問助理。" });
        if (operation is not ("view" or "create")) return BadRequest(new { message = "無效的操作。" });
        if (operation == "create" && !AssistantEngine.CanOpenCreate(target))
            return StatusCode(403, new { message = "新增權限或功能狀態已變更，無法開啟新增表單。" });
        // URLs are generated from current authorized definitions, never from model/client input.
        var url = Url.Action(target.Action, target.Controller, new { _site = site });
        return url == null ? NotFound() : Redirect(operation == "create" ? url + "#0" : url);
    }
}
