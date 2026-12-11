using EtheriT.Coker.Application;
using EtheriT.Coker.Application.ImportLogs;
using EtheriT.Coker.Web.MVC.Startup;
using Hangfire;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AiManagementController(LoginUserData user, AiObservationService observations, ImportLogService importLogs,
    AssistantKnowledgeRegistry registry, NavigationProvider navigation, IBackgroundJobClient jobs,
    EtheriT.Coker.Web.MVC.Services.Ai.Assistant.AssistantCoverageService coverage) : Controller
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
    public async Task<IActionResult> Knowledge(CancellationToken token)
    {
        if (!await user.IsPlatformAdministrator() || !HttpContext.GetPermission().CanVisble) return Forbid();
        try { jobs.Enqueue<AssistantGapVerification>(job => job.Scan()); } catch (Exception) { /* Recurring scanner recovers queued gaps. */ }
        ViewData["Title"] = "AiSystemKnowledge";
        ViewData["CanReviewKnowledge"] = HttpContext.GetPermission().CanUpdate;
        ViewData["WebsiteId"] = await user.GetWebsiteId();
        ViewData["KnowledgeGaps"] = await registry.OwnGaps(await user.GetWebsiteId(), await user.GetUserId(), token);
        // 依工具註冊表推導每個功能「可代操作／可查詢／可說明／只認得名稱」。
        ViewData["Coverage"] = await coverage.Build(token);
        // 取得工具可用性時會以首頁重新建立權限，這裡還原成本頁權限，避免影響版面與選單。
        await navigation.BuildAuthorizedSiteAsync(controllerName: "AiManagement", actionName: "Knowledge");
        return View("Knowledge", await registry.Page(token));
    }

    private async Task<bool> CanReview()
    {
        if (!await user.IsPlatformAdministrator()) return false;
        await navigation.BuildAuthorizedSiteAsync(controllerName: "AiManagement", actionName: "Knowledge");
        var permission = HttpContext.GetPermission();
        return permission.CanVisble && permission.CanUpdate;
    }
    [HttpGet]
    public async Task<IActionResult> KnowledgeFormToken(long websiteId,
        [FromServices] Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery)
    {
        if (!await CanReview()) return StatusCode(403, new { message = "你目前沒有整理需求的權限。" });
        if (websiteId <= 0 || websiteId != await user.GetWebsiteId())
            return Conflict(new { message = "網站已切換，請保留內容並重新整理。" });
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Json(new { websiteId, token = tokens.RequestToken, field = tokens.FormFieldName, header = tokens.HeaderName });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(8192)]
    [TypeFilter(typeof(KnowledgeAntiforgeryResultFilter))]
    public async Task<IActionResult> SuggestKnowledgeGap(long websiteId, string key, Guid revision,
        [FromServices] WebsiteAiSettingsService settings, [FromServices] AssistantModelTransport models, CancellationToken token)
    {
        if (!await CanReview()) return StatusCode(403, new { message = "你目前沒有整理認知需求的權限。" });
        var person = await user.GetUserId();
        if (websiteId != await user.GetWebsiteId()) return Conflict(new { message = "網站或帳號已切換，請重新整理。" });
        try
        {
            var gap = (await registry.OwnGaps(websiteId, person, token)).SingleOrDefault(x => x.Key == key && x.Token == revision);
            if (gap == null) throw new AssistantHistoryException(409, "需求已變更或不在目前清單，請重新整理。");
            var candidates = AssistantCapabilityCatalog.Build().Where(x => !string.IsNullOrWhiteSpace(x.Action)).ToArray();
            var knowledge = await registry.Describe(gap.FeatureKey, token);
            var blocker = await registry.Blocker(gap.FeatureKey, token);
            var current = await settings.GetAsync(token);
            // Knowledge authoring is authorized separately from import and assistant-use switches.
            current.Enabled = true;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var reply = await models.Chat(current, AiUsageFeatures.AssistantGapSuggest, AssistantGapSuggestions.Instructions,
                [new("user", AssistantGapSuggestions.Input(gap.Topic, gap.Note, candidates, gap.FeatureKey, knowledge?.KnowledgeState, blocker?.Code))], timeout.Token, structured: true);
            if (reply.Result.Status != 200) throw new AssistantHistoryException(reply.Result.Status, "AI服務未能產生建議，原紀錄未變更，請稍後再試。");
            var suggestion = AssistantGapSuggestions.Parse(reply.Result.Content, candidates);
            if (!await CanReview()) return StatusCode(403, new { message = "整理需求的權限已變更，原內容已保留。" });
            if (websiteId != await user.GetWebsiteId() || person != await user.GetUserId()) return Conflict(new { message = "網站或帳號已切換，請重新整理。" });
            if (!(await registry.OwnGaps(websiteId, person, token)).Any(x => x.Key == key && x.Token == revision))
                throw new AssistantHistoryException(409, "生成期間需求已變更，請重新整理後再產生建議。");
            var basis = candidates.SingleOrDefault(x => x.Key == suggestion.Feature);
            var workflow = basis == null ? null : EtheriT.Coker.Web.MVC.Diagnostics.BackofficeWorkflowCatalog.For(basis.Key);
            return Json(new { key, revision, feature = suggestion.Feature, topic = suggestion.Topic, note = suggestion.Note,
                reference = basis == null ? "尚未找到合適的功能分類，請協助確認。" : $"參考功能：{basis.Name}。" + (basis.Key != gap.FeatureKey ? "分類建議已變更，請確認分類後再產生建議以比對該功能來源。" : workflow?.Linked == true ? "已提供目前部署的來源流程與規則；不代表已執行操作驗證。" : "目前來源鏈尚未完整，建議可能仍有待確認內容。") });
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return StatusCode(504, new { message = "AI建議等待逾時，原內容已保留。" }); }
        catch (HttpRequestException) { return StatusCode(502, new { message = "AI服務暫時無法連線，原內容已保留。" }); }
        catch (System.Text.Json.JsonException) { return StatusCode(422, new { message = "AI回應無法解析，原內容已保留。" }); }
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(8192)]
    [TypeFilter(typeof(KnowledgeAntiforgeryResultFilter))]
    public async Task<IActionResult> UpdateKnowledgeGap(long websiteId, string key, Guid revision, string feature,
        string? topic, string? command, string? note, CancellationToken token)
    {
        if (!await CanReview()) return StatusCode(403, new { message = "你目前沒有修改需求待辦的權限。" });
        if (websiteId != await user.GetWebsiteId()) return Conflict(new { message = "網站已切換，請重新整理。" });
        try
        {
            if (command is not (null or "verify" or "ignore")) return StatusCode(410, new { message = "認知已改為自動更新，不需人工核准。請重新整理。" });
            var person = await user.GetUserId();
            var savedRevision = command == "ignore"
                ? await registry.IgnoreOwnGap(websiteId, person, key ?? "", revision, token)
                : await registry.UpdateOwnGap(websiteId, person, key ?? "", revision, feature ?? "", topic ?? "", "", note ?? "", token);
            var saved = (await registry.OwnGaps(websiteId, person, token)).Single(x => x.Key == key);
            if (command is null or "verify")
            {
                try { jobs.Enqueue<AssistantGapVerification>(job => job.Scan()); }
                catch (Exception) { /* Durable queued row will be recovered by the recurring scanner. */ }
            }
            var title = saved.Feature;
            return Json(new { key, revision = saved.Token, feature = saved.FeatureKey, topic = saved.Topic, note = saved.Note,
                status = saved.Status, title, featureName = saved.Feature, featureKey = saved.FeatureKey, statusTitle = saved.State, validation = saved.Validation, confirmation = saved.ConfirmationId, message = command == "ignore" ? "已忽略此需求" : "已安排系統比對，稍後確認結果" });
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }
    [HttpGet]
    public async Task<IActionResult> KnowledgeGapStatus(long websiteId, string key, CancellationToken token)
    {
        if (!await CanReview()) return StatusCode(403, new { message = "你目前沒有查看驗證結果的權限。" });
        if (websiteId != await user.GetWebsiteId()) return Conflict();
        var row = (await registry.OwnGaps(websiteId, await user.GetUserId(), token)).SingleOrDefault(x => x.Key == key);
        return row == null ? NotFound() : Json(new { key, revision = row.Token, status = row.Status, statusTitle = row.State, validation = row.Validation, confirmation = row.ConfirmationId, featureName = row.Feature, featureKey = row.FeatureKey, topic = row.Topic });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearInvalidKnowledgeGaps(long websiteId, CancellationToken token)
    {
        if (!await CanReview()) return Forbid();
        if (websiteId != await user.GetWebsiteId()) return Conflict();
        try
        {
            var count = await registry.DeleteInvalidGaps(token);
            TempData["KnowledgeMessage"] = $"已清除{count}筆沒有分類與需求內容的無效紀錄。";
            return RedirectToAction(nameof(Knowledge), new { _site = websiteId });
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, ex.Message); }
    }
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(8192)]
    public async Task<IActionResult> RefreshKnowledge(long websiteId)
    {
        if (!await CanReview()) return Forbid();
        if (websiteId != await user.GetWebsiteId()) return Conflict();
        jobs.Enqueue<AssistantKnowledgeWorking>(job => job.SynchronizeAsync());
        TempData["KnowledgeMessage"] = "已安排背景更新，稍後重新整理查看結果。";
        return RedirectToAction(nameof(Knowledge), new { _site = websiteId });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewKnowledge(long websiteId)
    {
        if (!await CanReview()) return Forbid();
        if (websiteId != await user.GetWebsiteId()) return Conflict();
        return StatusCode(410, new { message = "功能認知已由部署來源自動更新，不需逐項審核或設定替代功能。" });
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
    public async Task<IActionResult> Usage([FromServices] AiUsageQueryService usage,
        [FromServices] WebsiteAiSettingsService aiSettings, [FromServices] AiQuotaService quota,
        DateOnly? from, DateOnly? to, string? feature, int page = 1, int summaryPage = 1, CancellationToken token = default)
    {
        if (!HttpContext.GetPermission().CanVisble || !await user.isSystemUser()) return Forbid();
        var websiteId = await user.GetWebsiteId();
        if (websiteId <= 0) return Forbid();
        ViewData["Title"] = "AiUsage";
        var report = await usage.ReadAsync(websiteId, from, to, feature, page, summaryPage, token);
        try
        {
            var current = await aiSettings.GetForWebsiteAsync(websiteId, token);
            if (current.EffectiveProvider != "self")
                report = report with { Quota = await quota.ViewAsync(current, token) };
        }
        catch (AiSettingsException)
        {
            // Usage history remains available when the site's AI settings cannot be read.
        }
        return View(report);
    }

    [HttpGet]
    public async Task<IActionResult> Activity(int page = 1, CancellationToken token = default)
    {
        if (!HttpContext.GetPermission().CanVisble) return Forbid();
        ViewData["Title"] = "AiActivity";
        ViewData["KnowledgeGaps"] = await registry.OwnGaps(await user.GetWebsiteId(), await user.GetUserId(), token);
        return View(await observations.Runs(await user.GetWebsiteId(), await user.GetUserId(), page, token));
    }
}
