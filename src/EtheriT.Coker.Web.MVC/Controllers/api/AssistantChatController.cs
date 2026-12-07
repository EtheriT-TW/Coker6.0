using System.Net.Http.Json;
using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Web.MVC.Common;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

[ApiController, Authorize, Route("api/AssistantChat"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantChatController(LoginUserData user, NavigationProvider navigation,
    WebsiteAiSettingsService settings, IAiMemoryStore memory, IAiClient client,
    IAntiforgery antiforgery, CanvasAiAvailability gateway, IHttpClientFactory clients,
    ILogger<AssistantChatController> logger, AiObservationService observations, AssistantConversationStore history) : ControllerBase
{
    private async Task<bool> CanConfigure(bool edit)
    {
        await navigation.BuildAuthorizedSiteAsync(controllerName: "SystemManagement", actionName: "AiSettings");
        var permission = HttpContext.GetPermission();
        return permission.CanVisble && (!edit || permission.CanUpdate);
    }

    private async Task<bool> CanChat()
    {
        await navigation.BuildAuthorizedSiteAsync(controllerName: "Welcome", actionName: "Index");
        return await user.GetWebsiteId() > 0 && HttpContext.HasPermission(CokerContextKeys.AiAssistant);
    }

    private async Task<AiMemoryDocument?> ReadStyle(CancellationToken token) =>
        await memory.ReadAsync(AssistantConversationStyle.Scope(await user.GetWebsiteId()), AssistantConversationStyle.MemoryKey, token);

    private async Task<bool> CanManagePreference(bool system, bool edit)
    {
        if (system && !await user.IsPlatformAdministrator()) return false;
        await navigation.BuildAuthorizedSiteAsync(controllerName: "AiManagement", actionName: system ? "Knowledge" : "Personal");
        var permission = HttpContext.GetPermission();
        return permission.CanVisble && (!edit || permission.CanUpdate);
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
        if (!await CanChat()) return Forbid();
        var style = AssistantConversationStyle.Read(await ReadStyle(token));
        if (!style.Enabled) return StatusCode(403, new { message = "本站尚未啟用後台 AI 助理。" });
        var csrf = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { websiteId = await user.GetWebsiteId(), userId = await user.GetUserId(),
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
    public async Task<IActionResult> Conversation(Guid id, CancellationToken token)
    {
        if (!await HistoryEnabled(token)) return Forbid();
        try
        {
            var saved = await history.Get(await user.GetWebsiteId(), await user.GetUserId(), id, token);
            return Ok(new { id, saved.Row.Title, version = saved.Row.ConcurrencyToken,
                saved.Row.ExpiresAtUtc, responding = saved.Row.ActiveUntilUtc > DateTime.UtcNow,
                turns = saved.Turns.Select(turn => new { turn.RequestId, turn.DisplayText, turn.Reply, turn.CreatedAtUtc,
                    attachments = turn.Files.Select((file, index) => new { index, file.Name, file.MediaType,
                        size = file.Base64Data.Length * 3L / 4 - (file.Base64Data.EndsWith("==") ? 2 : file.Base64Data.EndsWith("=") ? 1 : 0) }),
                    // Only an unfinished message needs its original draft restored to the composer.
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
        if (!await CanChat()) return Forbid();
        if (input.WebsiteId != await user.GetWebsiteId()) return Conflict(new { message = "站台已切換，請重新開啟聊天室。" });
        if (input.Messages is not { Count: 1 } || !ValidMessages(input.Messages) || input.Messages[0].Text.Length > 4000 || input.ConversationId == null || input.RequestId == null) return BadRequest(new { message = "對話內容不完整或過長，請開始新對話。" });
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
        var runStatus = 503;
        AssistantSystemContext? systemContext = null;
        IActionResult Failure(int status, string message) { runStatus = status; return StatusCode(status, new { message, conversationId = lease?.ConversationId, requestId = lease?.RequestId }); }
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
            if (!ValidMessages(chatMessages)) throw new AiInputException("附件與對話文字過長，請節錄或開始新對話。");
            var systemPreference = AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.SystemScope, AssistantPreference.Key, timeout.Token), true);
            var personalPreference = AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.PersonalScope(input.WebsiteId, person), AssistantPreference.Key, timeout.Token));
            style = AssistantPreference.Resolve(systemPreference, style, personalPreference);
            chosenStyle = style;
            styleVersion = styleDocument?.Version ?? 0;
            var authorizedSite = await navigation.BuildAuthorizedSiteAsync(controllerName: "Welcome", actionName: "Index");
            var profile = await observations.Profile(input.WebsiteId, timeout.Token);
            systemContext = SystemAiKnowledge.Context(authorizedSite.Jobs, input.PageController, input.PageAction, profile);
            var instructions = SystemAiKnowledge.Instructions(style, systemContext);
            var current = await settings.GetAsync(timeout.Token);
            activeSettings = current;
            observedModel = current.EffectiveProvider == "self" ? "" : current.Model;
            // Import/canvas enablement is a separate switch. This path has its own authorization above.
            current.Enabled = true;
            AiChatResult result;
            if (current.EffectiveProvider == "self")
            {
                if (!gateway.TryGetConnection(out var uri, out var key))
                    return Failure(503, "系統預設 AI 尚未設定完成。");
                using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(uri, "api/ai/chat"));
                request.Headers.Add("X-Api-Key", key);
                request.Content = JsonContent.Create(new { messages = new[] { new AiMessage("system", instructions) }.Concat(chatMessages)
                    .Select(m => new { role = m.Role, content = m.Text, images = m.Images }) });
                using var response = await clients.CreateClient("ParallelAi").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    if ((int)response.StatusCode == 422 && chatMessages.Any(m => (m.Images?.Count ?? 0) > 0))
                        return Failure(422, "目前 AI 服務無法處理圖片，請管理者確認所選模型具備圖片理解能力。");
                    return Failure((int)response.StatusCode == 429 ? 429 : 502, "本機 AI 暫時無法回覆，請稍後再試。");
                }
                if (chatMessages.Any(m => (m.Images?.Count ?? 0) > 0) &&
                    (!response.Headers.TryGetValues("X-Assistant-Images-Contract", out var imageContracts) || !imageContracts.Contains("1")))
                    return Failure(503, "圖片服務尚未更新，請管理者更新 AI 服務後再重新送出附件。");
                using var json = JsonDocument.Parse(await AiClient.ReadBoundedAsync(response, timeout.Token));
                if (json.RootElement.TryGetProperty("model", out var model) && model.ValueKind == JsonValueKind.String &&
                    System.Text.RegularExpressions.Regex.IsMatch(model.GetString() ?? "", @"\A[a-zA-Z0-9._:-]{1,150}\z"))
                    observedModel = model.GetString()!;
                var content = json.RootElement.GetProperty("content").GetString();
                result = string.IsNullOrWhiteSpace(content) ? new(422, null, "AI 沒有回傳完整內容。") : new(200, content, "");
            }
            else result = await client.ChatAsync(current, new(instructions, chatMessages) { MaxOutputTokens = 2048 }, timeout.Token);
            runStatus = result.Status;
            if (result.Status != 200) return Failure(result.Status, result.Message);
            if (string.IsNullOrWhiteSpace(result.Content) || result.Content.Length > 12000) return Failure(422, "AI 回覆過長或不完整，請縮小問題範圍。");
            var savedVersion = await history.Finish(input.WebsiteId, person, lease, result.Content, timeout.Token);
            finished = true;
            return Ok(new { websiteId = input.WebsiteId, content = result.Content,
                conversationId = lease.ConversationId, requestId = lease.RequestId, version = savedVersion,
                userMessage = prepared.Message, attachmentNames = prepared.Names });
        }
        catch (AssistantHistoryException ex) { return Failure(ex.Status, ex.Message); }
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
                            styleVersion, chosenStyle.Tone, chosenStyle.Detail, systemContext?.Version, systemContext?.CurrentFeature), observationTimeout.Token);
                }
                catch (Exception) { logger.LogWarning("AI assistant execution metadata was not recorded."); }
            }
        }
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
    IReadOnlyList<AssistantAttachment>? Attachments = null, Guid? ConversationId = null, Guid? RequestId = null, Guid? Version = null);
public sealed record AssistantConversationInput(long WebsiteId, Guid Id, string Title);
public sealed record AssistantPreferenceInput(long WebsiteId, AssistantPreference? Preference, Guid? Revision);
