using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Services.Ai.Assistant;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

/// <summary>小助手修改提案的確認卡：讀取、確認套用、取消。</summary>
[ApiController, Authorize, Route("api/AssistantProposals"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantProposalsController(LoginUserData user, AssistantProposalService proposals,
    ILogger<AssistantProposalsController> logger, IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken token)
    {
        try { return Ok(await proposals.Get(id, token)); }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpPost("{id:guid}/Confirm"), ValidateAntiForgeryToken, RequestSizeLimit(16384)]
    public Task<IActionResult> Confirm(Guid id, [FromBody] AssistantProposalDecisionInput input, CancellationToken token) => Decide(id, input, true, token);

    [HttpPost("{id:guid}/Reject"), ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public Task<IActionResult> Reject(Guid id, [FromBody] AssistantProposalDecisionInput input, CancellationToken token) => Decide(id, input, false, token);

    /// <summary>畫面修改提案：回報瀏覽器端的套用結果（applied／rejected／failed／undone），寫入操作紀錄。</summary>
    [HttpPost("{id:guid}/CanvasResult"), ValidateAntiForgeryToken, RequestSizeLimit(8192)]
    public async Task<IActionResult> CanvasResult(Guid id, [FromBody] AssistantCanvasResultInput input, CancellationToken token)
    {
        if (input.WebsiteId != await user.GetWebsiteId()) return Conflict(new { message = "站台已切換，請重新整理後再操作。" });
        if (input.Outcome is not ("applied" or "rejected" or "failed" or "undone")) return BadRequest(new { message = "操作結果不正確。" });
        try
        {
            var client = new AssistantProposalClient(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
            return Ok(await proposals.ReportCanvas(id, input.Revision, input.Outcome, input.Detail, client, token));
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 畫面已在瀏覽器端套用，只是結果沒記錄成功；回傳可讀的 JSON，開發環境附上原因方便排查。
            logger.LogError(ex, "Assistant canvas result failed. Proposal={Proposal} Outcome={Outcome}", id, input.Outcome);
            var message = "畫面已處理，但套用結果沒有記錄成功，請重新整理後再試。";
            if (!environment.IsProduction()) message += "（" + (ex.InnerException ?? ex).GetType().Name + "：" + (ex.InnerException ?? ex).Message + "）";
            return StatusCode(500, new { message });
        }
    }

    private async Task<IActionResult> Decide(Guid id, AssistantProposalDecisionInput input, bool confirm, CancellationToken token)
    {
        if (input.WebsiteId != await user.GetWebsiteId()) return Conflict(new { message = "站台已切換，請重新整理後再確認。" });
        if (input.Selected is { Length: > 200 }) return BadRequest(new { message = "勾選項目過多。" });
        try
        {
            var client = new AssistantProposalClient(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
            return Ok(await proposals.Decide(id, input.Revision, confirm, input.Selected ?? [], client, token));
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }
}

public sealed record AssistantProposalDecisionInput(long WebsiteId, Guid Revision, long[]? Selected);
public sealed record AssistantCanvasResultInput(long WebsiteId, Guid Revision, string Outcome, string? Detail);
