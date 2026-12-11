using Hangfire;
using Microsoft.EntityFrameworkCore;
using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

[ApiController, Authorize, Route("api/WebsiteAi"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebsiteAiController(LoginUserData user, NavigationProvider navigation,
    WebsiteAiSettingsService settings, IAntiforgery antiforgery, AiConnectionProbe probe,
    AiModelCatalog modelCatalog, AiQuotaService quota, IBackgroundJobClient jobs, ILogger<WebsiteAiController> logger) : ControllerBase
{
    private async Task<bool> Allowed(bool edit)
    {
        await navigation.BuildAuthorizedSiteAsync(controllerName: "SystemManagement", actionName: "AiSettings");
        var permission = HttpContext.GetPermission();
        return permission.CanVisble && (!edit || permission.CanUpdate);
    }

    [HttpGet("Settings")]
    public async Task<IActionResult> Get(CancellationToken token)
    {
        if (!await Allowed(false)) return Forbid();
        try { return Ok((await settings.GetAsync(token)).Public(await user.GetWebsiteId())); }
        catch (AiSettingsException ex) { return UnprocessableEntity(new { message = ex.Message }); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return StatusCode(503, new { message = "無法讀取 AI 設定，請稍後再試。" }); }
    }

    [HttpGet("Token")]
    public async Task<IActionResult> Token()
    {
        if (!await Allowed(true)) return Forbid();
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { websiteId = await user.GetWebsiteId(), token = tokens.RequestToken, header = tokens.HeaderName });
    }

    [HttpPost("Settings"), ValidateAntiForgeryToken, RequestSizeLimit(16384)]
    public async Task<IActionResult> Save([FromBody] AiSettingsInput input, CancellationToken token)
    {
        if (!await Allowed(true)) return Forbid();
        try { return Ok(await settings.SaveAsync(input, token)); }
        catch (AiSettingsException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return StatusCode(503, new { message = "AI 設定儲存失敗，請重新載入確認後再試。" }); }
    }

    [HttpPost("Models"), ValidateAntiForgeryToken, RequestSizeLimit(16384)]
    public async Task<IActionResult> Models([FromBody] AiSettingsInput input, CancellationToken token)
    {
        if (!await Allowed(true)) return Forbid();
        var site = await user.GetWebsiteId();
        if (site <= 0 || site != input.WebsiteId) return Conflict(new { message = "站台已切換，請重新載入設定。" });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var draft = WebsiteAiSettingsService.Prepare(await settings.GetAsync(timeout.Token), input, requireModel: false);
            var result = await modelCatalog.ListAsync(draft, timeout.Token);
            if (result.Status != 200) return StatusCode(result.Status, new { message = result.Message });
            return Ok(new { websiteId = site, provider = draft.Provider, models = result.Models });
        }
        catch (AiSettingsException ex) { return Conflict(new { message = ex.Message }); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { return StatusCode(504, new { message = "模型清單查詢逾時，請稍後再試。" }); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return StatusCode(503, new { message = "模型清單查詢失敗，請稍後再試。" }); }
    }

    [HttpGet("Quota")]
    public async Task<IActionResult> Quota(CancellationToken token)
    {
        if (!await Allowed(false)) return Forbid();
        return Ok(await quota.ViewAsync(await settings.GetAsync(token), token));
    }

    [HttpPost("Quota"), ValidateAntiForgeryToken, RequestSizeLimit(16384)]
    public async Task<IActionResult> SaveQuota(AiQuotaInput input, CancellationToken token)
    {
        if (!await Allowed(true)) return Forbid();
        try
        {
            var current = await settings.GetAsync(token);
            await quota.SaveCalibrationAsync(current, input, token);
            QueueEvaluation(current.WebsiteId);
            return Ok(await quota.ViewAsync(current, token));
        }
        catch (AiSettingsException ex) { return Conflict(new { message = ex.Message }); }
        catch (DbUpdateException) { return Conflict(new { message = "額度設定已變更，請重新載入。" }); }
    }

    private void QueueEvaluation(long site)
    {
        try { jobs.Enqueue<AiQuotaJob>(job => job.EvaluateAsync(site, CancellationToken.None)); }
        catch (Exception ex) { logger.LogWarning("AI quota evaluation enqueue failed. Site={Site}, Type={Type}", site, ex.GetType().Name); }
    }

    [HttpPost("Test"), ValidateAntiForgeryToken, RequestSizeLimit(16384)]
    public async Task<IActionResult> Test(CancellationToken token)
    {
        if (!await Allowed(true)) return Forbid();
        try
        {
            var current = await settings.GetAsync(token);
            var before = await quota.ReadAsync(current.WebsiteId, token);
            var result = await probe.RunAsync(current, token);
            if (result is AiProviderFailure failure && before?.SuspendedAtUtc is null)
                await quota.ReportAsync(current, failure.ProviderStatus, failure.SafeDetail, token);
            if (result.Status == 200 && current.EffectiveProvider != "self"
                && before is { SuspendedAtUtc: DateTime suspended, CalibratedAtUtc: DateTime calibrated, EstimateInvalid: false }
                && calibrated >= suspended && before.CalibrationAccount == AiQuotaService.Account(current)
                && (await settings.GetAsync(token)).Revision == current.Revision)
            {
                var state = await quota.TrackAsync(current.WebsiteId, token);
                if (state.Version != before.Version) return Conflict(new { message = "額度狀態已變更，請重新載入。" });
                quota.Resume(state, automatic: false);
                await quota.CommitUserChangeAsync(state);
                QueueEvaluation(current.WebsiteId);
            }
            return StatusCode(result.Status, new { message = result.Message });
        }
        catch (AiSettingsException ex) { return Conflict(new { message = ex.Message }); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "額度狀態已變更，請重新載入。" }); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return StatusCode(503, new { message = "AI 連線測試失敗，請檢查設定。" }); }
    }
}
