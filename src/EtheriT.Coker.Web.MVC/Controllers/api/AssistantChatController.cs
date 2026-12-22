using System.Text.Json;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Web.MVC.Common;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Services.Ai.Assistant;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

[ApiController, Authorize, Route("api/AssistantChat"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantChatController(LoginUserData user, NavigationProvider navigation,
    WebsiteAiSettingsService settings, IAiMemoryStore memory,
    IAntiforgery antiforgery,
    ILogger<AssistantChatController> logger, AiObservationService observations, AssistantConversationStore history, AssistantEngine engine, AssistantModelTransport models, AssistantProductWorkflow productWorkflow,
    CokerAssistantToolbox toolbox, AssistantRuntime runtime, AssistantRequestContext requestContext,
    IMemoryCache progressCache, AiQuotaService quota) : ControllerBase
{
    // 回覆進度（只存在記憶體幾分鐘）：前端等待時輪詢，顯示目前在做什麼。
    private static string ProgressKey(long site, long person, Guid requestId) => "assistant-progress:" + site + ":" + person + ":" + requestId;

    [HttpGet("Progress")]
    public async Task<IActionResult> Progress(Guid requestId)
    {
        var key = ProgressKey(await user.GetWebsiteId(), await user.GetUserId(), requestId);
        return Ok(new { text = progressCache.TryGetValue<string>(key, out var text) ? text : null });
    }

    private async Task<bool> CanConfigure(bool edit)
    {
        var site = await navigation.BuildAuthorizedSiteAsync(false, "SystemManagement", "AiSettings");
        var permission = navigation.FindJob(site.Jobs, "SystemManagement", "AiSettings");
        return permission is { CanVisble: true } && (!edit || permission.CanUpdate);
    }

    private async Task<bool> CanChat()
    {
        var site = await navigation.BuildAuthorizedSiteAsync(false, "Welcome", "Index");
        return await user.GetWebsiteId() > 0 && AssistantEngine.HasAssistantUse(site.Jobs);
    }

    private async Task<AiMemoryDocument?> ReadStyle(CancellationToken token) =>
        await memory.ReadAsync(AssistantConversationStyle.Scope(await user.GetWebsiteId()), AssistantConversationStyle.MemoryKey, token);

    private async Task<bool> CanManagePreference(bool system, bool edit)
    {
        if (system && !await user.IsPlatformAdministrator()) return false;
        var action = system ? "Knowledge" : "Personal";
        var site = await navigation.BuildAuthorizedSiteAsync(false, "AiManagement", action);
        var permission = navigation.FindJob(site.Jobs, "AiManagement", action);
        return permission is { CanVisble: true } && (!edit || permission.CanUpdate);
    }

    private async Task<IActionResult> GetPreference(bool system, CancellationToken token)
    {
        if (!await CanManagePreference(system, false)) return Forbid();
        var scope = system ? AssistantPreference.SystemScope : AssistantPreference.PersonalScope(await user.GetWebsiteId(), await user.GetUserId());
        var document = await memory.ReadAsync(scope, AssistantPreference.Key, token);
        var csrf = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { websiteId = await user.GetWebsiteId(), preference = AssistantPreference.Read(document, system),
            revision = document?.Token, token = csrf.RequestToken, header = csrf.HeaderName });
    }

    private async Task<IActionResult> SavePreference(bool system, AssistantPreferenceInput input, CancellationToken token)
    {
        if (!await CanManagePreference(system, true)) return Forbid();
        var site = await user.GetWebsiteId();
        if (site <= 0 || site != input.WebsiteId) return Conflict(new { message = "站台已切換，請重新載入。" });
        if (input.Preference == null || !input.Preference.IsValid || system && (input.Preference.Tone == "inherit" || input.Preference.Detail == "inherit"))
            return BadRequest(new { message = "請選擇有效的偏好。" });
        var person = await user.GetUserId();
        var scope = system ? AssistantPreference.SystemScope : AssistantPreference.PersonalScope(site, person);
        var saved = await memory.WriteAsync(scope, AssistantPreference.Key, JsonSerializer.Serialize(input.Preference), input.Revision, person, token);
        return saved.Applied ? Ok(new { revision = saved.Token }) : Conflict(new { message = "偏好已變更，請重新載入。" });
    }

    [HttpGet("SystemPreference")]
    public Task<IActionResult> SystemPreference(CancellationToken token) => GetPreference(true, token);
    [HttpPost("SystemPreference"), ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public Task<IActionResult> SaveSystemPreference([FromBody] AssistantPreferenceInput input, CancellationToken token) => SavePreference(true, input, token);
    [HttpGet("PersonalPreference")]
    public Task<IActionResult> PersonalPreference(CancellationToken token) => GetPreference(false, token);
    [HttpPost("PersonalPreference"), ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public Task<IActionResult> SavePersonalPreference([FromBody] AssistantPreferenceInput input, CancellationToken token) => SavePreference(false, input, token);

    [HttpGet("Style")]
    public async Task<IActionResult> Style(CancellationToken token)
    {
        if (!await CanConfigure(false)) return Forbid();
        var document = await ReadStyle(token);
        var csrf = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { websiteId = await user.GetWebsiteId(), style = AssistantConversationStyle.Read(document),
            revision = document?.Token, token = csrf.RequestToken, header = csrf.HeaderName });
    }

    [HttpPost("Style"), ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public async Task<IActionResult> SaveStyle([FromBody] AssistantStyleInput input, CancellationToken token)
    {
        if (!await CanConfigure(true)) return Forbid();
        var site = await user.GetWebsiteId();
        if (site <= 0 || input.WebsiteId != site) return Conflict(new { message = "站台已切換，請重新載入。" });
        if (input.Style == null || !input.Style.IsValid) return BadRequest(new { message = "請選擇有效的聊天語氣與詳細程度。" });
        var saved = await memory.WriteAsync(AssistantConversationStyle.Scope(site), AssistantConversationStyle.MemoryKey,
            JsonSerializer.Serialize(input.Style), input.Revision, await user.GetUserId(), token);
        return saved.Applied ? Ok(new { revision = saved.Token }) : Conflict(new { message = "設定已由其他人修改，請重新載入。" });
    }

    [HttpGet("Session")]
    public async Task<IActionResult> Session(CancellationToken token)
    {
        if (!await CanChat()) return StatusCode(403, new { message = "目前帳號沒有本站AI助理使用權，請管理者確認權限。" });
        var style = AssistantConversationStyle.Read(await ReadStyle(token));
        if (!style.Enabled) return StatusCode(403, new { message = "本站尚未啟用後台 AI 助理。" });
        var csrf = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { websiteId = await user.GetWebsiteId(), userId = await user.GetUserId(),
            quotaMessage = await quota.IsSuspendedAsync(await user.GetWebsiteId(), token) ? AiQuotaError.Message : null,
            retentionDays = history.RetentionDays, knowledgeVersion = SystemAiKnowledge.Version, token = csrf.RequestToken, header = csrf.HeaderName });
    }

    private async Task<bool> HistoryEnabled(CancellationToken token) =>
        await CanChat() && AssistantConversationStyle.Read(await ReadStyle(token)).Enabled;

    [HttpGet("Conversations")]
    public async Task<IActionResult> Conversations(int page = 1, CancellationToken token = default, string? keyword = null)
    {
        if (!await HistoryEnabled(token)) return Forbid();
        try { return Ok(await history.List(await user.GetWebsiteId(), await user.GetUserId(), page, token, keyword)); }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpPost("Conversations"), ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public async Task<IActionResult> CreateConversation([FromBody] AssistantConversationInput input, CancellationToken token)
    {
        if (!await HistoryEnabled(token)) return Forbid();
        var site = await user.GetWebsiteId(); var person = await user.GetUserId();
        if (input.WebsiteId != site) return Conflict(new { message = "站台已切換，請重新整理。" });
        if (input.Title == null || input.Title.Length > 4000) return BadRequest();
        try
        {
            await history.Create(site, person, input.Id, input.Title, token);
            var saved = await history.Get(site, person, input.Id, token);
            return Ok(new { id = input.Id, version = saved.Row.ConcurrencyToken });
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpGet("Conversations/{id:guid}")]
    public async Task<IActionResult> Conversation(Guid id, CancellationToken token, int? take = null, int? before = null)
    {
        if (!await HistoryEnabled(token)) return Forbid();
        try
        {
            var saved = await history.Get(await user.GetWebsiteId(), await user.GetUserId(), id, token);
            // 分頁：預設只回最近的對話，往上捲動時再以 before 載入較早的部分。
            var total = saved.Turns.Length;
            var end = Math.Clamp(before ?? total, 0, total);
            var start = take is int size ? Math.Max(0, end - Math.Clamp(size, 1, 50)) : 0;
            return Ok(new { id, saved.Row.Title, version = saved.Row.ConcurrencyToken,
                saved.Row.ExpiresAtUtc, responding = saved.Row.ActiveUntilUtc > DateTime.UtcNow, start, total,
                turns = saved.Turns.Skip(start).Take(end - start).Select(turn => new { turn.RequestId, turn.DisplayText, turn.Reply, turn.CreatedAtUtc,
                    attachments = turn.Files.Select((file, index) => new { index, file.Name, file.MediaType,
                        size = file.Base64Data.Length * 3L / 4 - (file.Base64Data.EndsWith("==") ? 2 : file.Base64Data.EndsWith("=") ? 1 : 0) }),
                    // Only an unfinished message needs its original draft restored to the composer.
                    actions = turn.Actions,
                    draftFiles = turn.Reply == null ? turn.Files : null }) });
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpGet("Conversations/{id:guid}/Attachments/{requestId:guid}/{index:int}")]
    public async Task<IActionResult> Attachment(Guid id, Guid requestId, int index, CancellationToken token)
    {
        if (!await HistoryEnabled(token)) return Forbid();
        try
        {
            var saved = await history.Get(await user.GetWebsiteId(), await user.GetUserId(), id, token);
            var turn = saved.Turns.SingleOrDefault(x => x.RequestId == requestId);
            if (turn == null || index < 0 || index >= turn.Files.Length) return NotFound();
            var file = turn.Files[index];
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            var bytes = Convert.FromBase64String(file.Base64Data);
            return file.MediaType.StartsWith("image/", StringComparison.Ordinal)
                ? File(bytes, file.MediaType) : File(bytes, file.MediaType, file.Name);
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpDelete("Conversations/{id:guid}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConversation(Guid id, long websiteId, CancellationToken token)
    {
        if (!await HistoryEnabled(token)) return Forbid();
        var site = await user.GetWebsiteId();
        if (site != websiteId) return Conflict(new { message = "站台已切換，請重新整理。" });
        try { await history.Delete(site, await user.GetUserId(), id, token); return NoContent(); }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpPost("Chat"), ValidateAntiForgeryToken, RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<IActionResult> Chat([FromBody] AssistantChatInput input, CancellationToken token)
    {
        if (!await CanChat()) return StatusCode(403, new { message = "本站AI助理使用權已變更，請管理者確認後再試。" });
        if (input.WebsiteId != await user.GetWebsiteId()) return Conflict(new { message = "站台已切換，請重新開啟聊天室。" });
        if (await quota.IsSuspendedAsync(input.WebsiteId, token)) return StatusCode(429, new { message = AiQuotaError.Message, quotaExhausted = true });
        if (input.Messages is not { Count: 1 } || !ValidMessages(input.Messages) || input.Messages[0].Text.Length > 4000 || input.ConversationId == null || input.RequestId == null) return BadRequest(new { message = "訊息內容不完整或超過 4000 字，請縮短後再送出。" });
        // 頁面編輯器附上的目前畫面（只供本次工具使用，不寫入對話紀錄）。
        if (input.Canvas?.Validate() is string canvasError) return BadRequest(new { message = canvasError });
        requestContext.PageController = input.PageController; requestContext.PageAction = input.PageAction; requestContext.Canvas = input.Canvas;
        AssistantConversationLease? lease = null;
        bool finished = false;
        PreparedAssistantMessage prepared;
        IReadOnlyList<AiMessage> chatMessages;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var person = await user.GetUserId();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        WebsiteAiSettings? activeSettings = null;
        AssistantConversationStyle? chosenStyle = null;
        long styleVersion = 0;
        var observedModel = "";
        string? engineVersion = null, engineTool = null, engineStatus = null;
        var runStatus = 503;
        AssistantSystemContext? systemContext = null;
        // 執行過程：回傳給聊天視窗的「查看過程」，方便管理者截圖回報為什麼答錯或沒完成。
        object? trace = null;
        IActionResult Failure(int status, string message, bool newConversation = false) { runStatus = status; return StatusCode(status, new { message, conversationId = lease?.ConversationId, requestId = lease?.RequestId, newConversation, trace }); }
        try
        {
            var styleDocument = await ReadStyle(timeout.Token);
            var style = AssistantConversationStyle.Read(styleDocument);
            if (!style.Enabled) return Failure(403, "本站尚未啟用後台 AI 助理。");
            prepared = AssistantAttachments.Prepare(input.Messages![^1], input.Attachments);
            lease = await history.Begin(input.WebsiteId, person, input.ConversationId!.Value, input.RequestId!.Value,
                input.Messages[^1].Text, prepared, input.Attachments, input.Version, timeout.Token);
            if (lease.CachedReply != null)
            {
                finished = true;
                return Ok(new { websiteId = input.WebsiteId, content = lease.CachedReply,
                    conversationId = lease.ConversationId, version = lease.Version, requestId = lease.RequestId });
            }
            chatMessages = lease.Messages;
            if (!ValidMessages(chatMessages)) throw new AiInputException("這則訊息太長或附件太大，AI 無法讀取。請把文字縮短、或減少圖片後再送出。");
            var systemPreference = AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.SystemScope, AssistantPreference.Key, timeout.Token), true);
            var personalPreference = AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.PersonalScope(input.WebsiteId, person), AssistantPreference.Key, timeout.Token));
            style = AssistantPreference.Resolve(systemPreference, style, personalPreference);
            chosenStyle = style;
            styleVersion = styleDocument?.Version ?? 0;
            var authorizedSite = await navigation.BuildAuthorizedSiteAsync(false, "Welcome", "Index");
            var profile = await observations.Profile(input.WebsiteId, timeout.Token);
            systemContext = SystemAiKnowledge.Context(authorizedSite.Jobs, input.PageController, input.PageAction, profile);
            var engineContext = await engine.Context(systemContext, timeout.Token);
            systemContext = engineContext.Context;
            var instructions = SystemAiKnowledge.Instructions(style, systemContext);
            var current = await settings.GetAsync(timeout.Token);
            activeSettings = current;
            observedModel = current.EffectiveProvider == "self" ? "" : current.Model;
            // Import/canvas enablement is a separate switch. This path has its own authorization above.
            current.Enabled = true;
            engineVersion = AssistantCapabilityCatalog.Version;
            AiChatResult result = new(503, null, "AI 暫時無法使用。");
            AssistantEngineAction[] actions = [];
            // 進行中的商品草稿直接交回商品流程，不重新選工具。
            var handoff = await productWorkflow.Resume(lease.ConversationId, input.WebsiteId, person, chatMessages, timeout.Token) ? "product.draft" : null;
            if (handoff == null)
            {
                var tools = await toolbox.ForCurrentUser(timeout.Token);
                var caller = new AssistantCaller(input.WebsiteId, person, "backoffice", lease.ConversationId, lease.RequestId, input.Messages![0].Text);
                var assistantInstructions = CokerAssistantInstructions.Build(style, systemContext, input.Canvas);
                // 在商品頁編輯時先取好商品資料放進指示，省下模型自己查詢的步數（也避免它改用搜尋）。
                if (input.Canvas?.ContentId is { } contentId && long.TryParse(contentId, out var productId) &&
                    (input.PageController ?? "").Contains("Product", StringComparison.OrdinalIgnoreCase) &&
                    tools.FirstOrDefault(t => t.Definition.Name == "products.get") is { } productTool)
                {
                    try
                    {
                        using var productArgs = System.Text.Json.JsonDocument.Parse("{\"id\":" + productId + "}");
                        var facts = await productTool.InvokeAsync(productArgs.RootElement, new(caller, current.EffectiveProvider, "", []), timeout.Token);
                        if (facts.Status == "read")
                        {
                            var factsJson = System.Text.Json.JsonSerializer.Serialize(new { facts.Summary, facts.Data }, CokerAssistantInstructions.Json);
                            assistantInstructions += "目前編輯的商品資料（已取得，不需要再呼叫 products.get 或搜尋）：" + (factsJson.Length <= 6000 ? factsJson : factsJson[..6000]) + "\n";
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Assistant product prefetch failed. Product={Product}", productId); }
                }
                var assistantModel = new CokerAssistantModel(models, current);
                var progressKey = ProgressKey(input.WebsiteId, person, input.RequestId!.Value);
                void Report(string text) => progressCache.Set(progressKey, text, TimeSpan.FromMinutes(3));
                var titles = tools.OfType<ICokerAssistantTool>().GroupBy(t => t.Definition.Name).ToDictionary(g => g.Key, g => g.First().Title);
                void Stage(string stage) => Report(stage switch
                {
                    "thinking" => "正在理解你的需求…",
                    "composing" => "正在整理結果…",
                    "verifying" => "正在確認結果是否正確…",
                    "retrying" => "結果不完整，正在重新調整…",
                    _ when stage.StartsWith("tool:") => "正在" + (titles.GetValueOrDefault(stage[5..]) ?? "處理") + "…",
                    _ => "正在處理你的訊息…"
                });
                // 頁面編輯器的工作通常要「讀資料 → 插入／修改」多步，步數放寬。
                // 一般問答也要能「瀏覽主題 → 搜尋 → 看功能說明」再回答，本機模型不再少給；防無限迴圈靠 AssistantRuntime 的步數上限與重複呼叫檢查。
                var maxSteps = input.Canvas != null ? (current.EffectiveProvider == "self" ? 6 : 8) : 5;
                var run = await runtime.RunAsync(assistantModel, assistantInstructions,
                    chatMessages.Select(m => new AssistantModelMessage(m.Role, m.Text, m)).ToArray(), tools, caller,
                    maxSteps, timeout.Token, Stage);
                // 驗證層判定在編輯器裡「說要做卻沒做到」時，不叫使用者換說法：直接再要一次版型與文案，由後端建立卡片。
                if (run.UnfulfilledClaim && input.Canvas != null && !run.Actions.Any(a => a.Operation == "canvas") &&
                    tools.FirstOrDefault(t => t.Definition.Name == "canvas.insert") is { } insertTool &&
                    Reported("正在幫你排一版…", Report) &&
                    await CanvasFallback(assistantModel, assistantInstructions, chatMessages, insertTool, caller, current.EffectiveProvider, timeout.Token) is { } fallback)
                {
                    run = run with { Status = 200, Reply = fallback.Summary, Actions = fallback.Actions ?? [],
                        Steps = run.Steps.Append(new AssistantStep(run.Steps.Count + 1, "canvas.insert(fallback)", "", fallback.Status, fallback.Summary, 0)).ToArray() };
                }
                if (run.Model.Length > 0) observedModel = run.Model;
                trace = new
                {
                    provider = current.EffectiveProvider, model = observedModel, maxSteps, durationMs = clock.ElapsedMilliseconds,
                    unfinished = run.UnfulfilledClaim, verifierIssue = run.VerifierIssue, message = run.Status == 200 ? null : run.Message,
                    invalidOutput = run.InvalidOutput,
                    // 送給模型的大約字數：系統指示＋工具說明、對話內容。本機模型 context 有限，太長時前段會被截掉。
                    promptChars = assistantInstructions.Length + AssistantJsonProtocol.Describe(tools.Select(t => t.Definition).ToArray()).Length,
                    historyChars = chatMessages.Sum(m => m.Text?.Length ?? 0),
                    steps = run.Steps.Select(step => new
                    {
                        index = step.Index, tool = step.Tool, title = titles.GetValueOrDefault(step.Tool.Replace("(fallback)", "")),
                        arguments = step.ArgumentsJson, status = step.Status, summary = step.Summary, durationMs = step.DurationMs
                    }).ToArray()
                };
                engineTool = CokerAssistantToolbox.Trace(run.Steps);
                engineStatus = run.Steps.Count == 0 ? "no-tool" : run.Steps[^1].Status;
                // 每一步工具呼叫都寫入應用程式紀錄，方便追蹤小助手在什麼對話中做了什麼。
                logger.LogInformation("Assistant run. Site={Site} User={User} Conversation={Conversation} Request={Request} Provider={Provider} Model={Model} Status={Status} Steps={Steps}",
                    input.WebsiteId, person, lease.ConversationId, lease.RequestId, current.EffectiveProvider, observedModel, run.Status,
                    JsonSerializer.Serialize(run.Steps));
                if (run.Status != 200) return Failure(run.Status, run.Message);
                handoff = run.HandoffTool;
                result = new(200, run.Reply, "");
                actions = CokerAssistantToolbox.ToActions(run.Actions);
            }
            if (handoff == "product.draft")
            {
                var workflowReply = await productWorkflow.Respond(lease, input.WebsiteId, person, current, instructions, input.Messages![0].Text, timeout.Token);
                result = workflowReply.Result; observedModel = workflowReply.Model;
                actions = workflowReply.Actions;
                engineTool ??= "runtime:product.draft";
                engineStatus = "product-" + workflowReply.State;
            }
            runStatus = result.Status;
            if (result.Status != 200) return Failure(result.Status, result.Message);
            if (string.IsNullOrWhiteSpace(result.Content) || result.Content.Length > 12000) return Failure(422, "AI 回覆過長或不完整，請縮小問題範圍。");
            var savedVersion = await history.Finish(input.WebsiteId, person, lease, result.Content, timeout.Token, actions);
            finished = true;
            return Ok(new { websiteId = input.WebsiteId, content = result.Content,
                conversationId = lease.ConversationId, requestId = lease.RequestId, version = savedVersion,
                userMessage = prepared.Message, attachmentNames = prepared.Names, actions, trace });
        }
        catch (AssistantHistoryException ex) { return Failure(ex.Status, ex.Message, ex.NewConversation); }
        catch (AiInputException ex) { return Failure(400, ex.Message); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { return Failure(504, "AI 回覆逾時，請稍後再試。"); }
        catch (OperationCanceledException) { runStatus = 499; throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return Failure(503, "AI 暫時無法使用，請確認設定或稍後再試。"); }
        finally
        {
            if (lease != null && lease.CachedReply == null && !finished)
            {
                using var releaseTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await history.Finish(input.WebsiteId, person, lease, null, releaseTimeout.Token); }
                catch (Exception) { logger.LogWarning("AI conversation pending state could not be released."); }
            }
            if (activeSettings != null && chosenStyle != null)
            {
                // Best-effort metadata only. A failed observation must not discard a valid model reply.
                using var observationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await AiObservationService.RecordRun(memory, input.WebsiteId, person,
                        new(activeSettings.EffectiveProvider, observedModel, runStatus, clock.ElapsedMilliseconds,
                            styleVersion, chosenStyle.Tone, chosenStyle.Detail, systemContext?.Version, systemContext?.CurrentFeature, engineVersion, engineTool, engineStatus), observationTimeout.Token);
                }
                catch (Exception) { logger.LogWarning("AI assistant execution metadata was not recorded."); }
            }
        }
    }

    // ===== 批次測試（系統認知頁）：固定題目逐題執行，不存對話、提案立即作廢 =====
    private async Task<bool> CanEvaluate() => await CanManagePreference(true, true) && await CanChat();

    [HttpGet("EvalCases")]
    public async Task<IActionResult> EvalCases()
    {
        if (!await CanEvaluate()) return Forbid();
        var csrf = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new
        {
            websiteId = await user.GetWebsiteId(), token = csrf.RequestToken, header = csrf.HeaderName,
            cases = AssistantEvalCases.All.Select(c => new { c.Id, c.Group, c.Question, page = c.PageController + "/" + c.PageAction, c.Note })
        });
    }

    [HttpPost("Eval"), ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public async Task<IActionResult> Eval([FromBody] AssistantEvalInput input, [FromServices] AssistantProposalService proposals, CancellationToken token)
    {
        if (!await CanEvaluate()) return Forbid();
        var site = await user.GetWebsiteId();
        if (site <= 0 || input.WebsiteId != site) return Conflict(new { message = "站台已切換，請重新整理。" });
        var test = AssistantEvalCases.Find(input.CaseId);
        if (test == null) return NotFound(new { message = "找不到這個測試題。" });
        if (await quota.IsSuspendedAsync(site, token)) return StatusCode(429, new { message = AiQuotaError.Message });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var person = await user.GetUserId();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var requestId = Guid.NewGuid();
        requestContext.PageController = test.PageController; requestContext.PageAction = test.PageAction; requestContext.Canvas = null;
        try
        {
            // 與 Chat 相同的語氣、權限、系統認知與工具組合，只是沒有對話紀錄（每題都是新對話的第一句）。
            var style = AssistantPreference.Resolve(
                AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.SystemScope, AssistantPreference.Key, timeout.Token), true),
                AssistantConversationStyle.Read(await ReadStyle(timeout.Token)),
                AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.PersonalScope(site, person), AssistantPreference.Key, timeout.Token)));
            var authorizedSite = await navigation.BuildAuthorizedSiteAsync(false, "Welcome", "Index");
            var profile = await observations.Profile(site, timeout.Token);
            var systemContext = (await engine.Context(SystemAiKnowledge.Context(authorizedSite.Jobs, test.PageController, test.PageAction, profile), timeout.Token)).Context;
            var current = await settings.GetAsync(timeout.Token);
            current.Enabled = true;
            var tools = await toolbox.ForCurrentUser(timeout.Token);
            var caller = new AssistantCaller(site, person, "eval", Guid.NewGuid(), requestId, test.Question);
            var instructions = CokerAssistantInstructions.Build(style, systemContext, null);
            var maxSteps = 5;
            AssistantRunResult run;
            try
            {
                run = await runtime.RunAsync(new CokerAssistantModel(models, current), instructions,
                    [new AssistantModelMessage("user", test.Question, new AiMessage("user", test.Question))], tools, caller, maxSteps, timeout.Token);
            }
            finally
            {
                using var discardTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try { await proposals.DiscardForRequest(site, person, requestId, discardTimeout.Token); }
                catch (Exception ex) { logger.LogWarning(ex, "Assistant eval proposals were not discarded. Request={Request}", requestId); }
            }
            var reasons = AssistantEvalCases.Grade(test, run);
            var titles = tools.OfType<ICokerAssistantTool>().GroupBy(t => t.Definition.Name).ToDictionary(g => g.Key, g => g.First().Title);
            logger.LogInformation("Assistant eval. Site={Site} Case={Case} Passed={Passed} Model={Model} Steps={Steps}",
                site, test.Id, reasons.Count == 0, run.Model, CokerAssistantToolbox.Trace(run.Steps));
            return Ok(new
            {
                caseId = test.Id, passed = reasons.Count == 0, reasons, durationMs = clock.ElapsedMilliseconds,
                provider = current.EffectiveProvider, model = run.Model, maxSteps, reply = run.Reply ?? run.Message,
                verifierIssue = run.VerifierIssue, invalidOutput = run.InvalidOutput,
                promptChars = instructions.Length + AssistantJsonProtocol.Describe(tools.Select(t => t.Definition).ToArray()).Length,
                actions = run.Actions.Select(a => a.Title).Distinct().ToArray(),
                steps = run.Steps.Select(step => new
                {
                    index = step.Index, tool = step.Tool, title = titles.GetValueOrDefault(step.Tool), arguments = step.ArgumentsJson,
                    status = step.Status, summary = step.Summary, durationMs = step.DurationMs
                }).ToArray()
            });
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { return Ok(new { caseId = test.Id, passed = false, reasons = new[] { "逾時（超過 5 分鐘）" }, durationMs = clock.ElapsedMilliseconds }); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Assistant eval failed. Case={Case}", test.Id);
            return Ok(new { caseId = test.Id, passed = false, reasons = new[] { "執行錯誤：" + ex.Message }, durationMs = clock.ElapsedMilliseconds });
        }
    }

    private static bool Reported(string text, Action<string> report) { report(text); return true; }

    private static async Task<AssistantToolOutcome?> CanvasFallback(IAssistantModel model, string instructions, IReadOnlyList<AiMessage> history,
        IAssistantTool insert, AssistantCaller caller, string provider, CancellationToken token)
    {
        var prompt = instructions + "\n這一步只做一件事：依使用者最後一則需求，填好 canvas.insert 的參數，直接回傳一個 JSON 物件，不要包 action、不要回覆文字：" +
            "{\"layout\":\"版型 id\",\"anchorId\":\"區塊 id（不確定就省略）\",\"position\":\"before 或 after\",\"placement\":\"放在哪裡與原因\",\"content\":{…完整文案…}}。版型自己挑最適合的。";
        var messages = history.Select(m => new AssistantModelMessage(m.Role, m.Text, m)).ToArray();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var completion = await model.CompleteJsonAsync(prompt, messages, token);
            if (!completion.Success) continue;
            try
            {
                using var document = JsonDocument.Parse(completion.Content!);
                var args = document.RootElement;
                if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("arguments", out var inner) && inner.ValueKind == JsonValueKind.Object) args = inner;
                if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("content", out _)) continue;
                var outcome = await insert.InvokeAsync(args.Clone(), new(caller, provider, "", []), token);
                if (outcome.Status == "proposed") return outcome;
            }
            catch (JsonException) { }
            catch (AssistantToolException) { }
        }
        return null;
    }

    internal static bool ValidMessages(IReadOnlyList<AiMessage>? messages)
    {
        if (messages is not { Count: > 0 and <= 21 } || messages.Count % 2 != 1 ||
            !messages.Select((m, i) => m != null && m.Role == (i % 2 == 0 ? "user" : "assistant") &&
                !string.IsNullOrWhiteSpace(m.Text) && m.Text.Length <= 24000).All(valid => valid) || messages.Sum(m => m.Text.Length) > 64000) return false;
        try { AiInputValidation.Validate(new("", messages)); return true; }
        catch (AiInputException) { return false; }
    }
}

public sealed record AssistantStyleInput(long WebsiteId, AssistantConversationStyle? Style, Guid? Revision);
public sealed record AssistantChatInput(long WebsiteId, IReadOnlyList<AiMessage>? Messages, string? PageController = null, string? PageAction = null,
    IReadOnlyList<AssistantAttachment>? Attachments = null, Guid? ConversationId = null, Guid? RequestId = null, Guid? Version = null,
    AssistantCanvasInput? Canvas = null);
public sealed record AssistantEvalInput(long WebsiteId, string? CaseId);
public sealed record AssistantConversationInput(long WebsiteId, Guid Id, string Title);
public sealed record AssistantPreferenceInput(long WebsiteId, AssistantPreference? Preference, Guid? Revision);
