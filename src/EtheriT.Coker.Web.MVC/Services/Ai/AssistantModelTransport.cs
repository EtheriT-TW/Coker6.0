using System.Net.Http.Json;
using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AssistantModelReply(AiChatResult Result, string Model, string? FailureCode = null);

// Same transport for routing and answers; no dependency on provider-specific tool calling.
public sealed class AssistantModelTransport(IAiClient client, CanvasAiAvailability gateway, IHttpClientFactory clients)
{
    public async Task<AssistantModelReply> Chat(WebsiteAiSettings current, string feature, string instructions, IReadOnlyList<AiMessage> messages, CancellationToken token, bool structured = false, int? maxOutputTokens = null, int? contextWindowTokens = null)
    {
        if (maxOutputTokens is < 128 or > 8192 || contextWindowTokens is < 1024 or > 32768) throw new AiInputException("AI輸出或上下文預算不正確。");
        if (current.EffectiveProvider != "self")
            return new(await client.ChatAsync(current, new(instructions, messages) { Feature = feature, MaxOutputTokens = maxOutputTokens ?? 2048, ResponseFormat = structured ? AiResponseFormat.JsonObject : AiResponseFormat.Text }, token), current.Model);
        if (!gateway.TryGetConnection(out var uri, out var key)) return new(new(503, null, "系統預設 AI 尚未設定完成。"), "");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(uri, "api/ai/chat"));
        request.Headers.Add("X-Api-Key", key);
        request.Content = JsonContent.Create(new { jsonOutput = structured, maxOutputTokens, contextWindowTokens, messages = new[] { new AiMessage("system", instructions) }.Concat(messages)
            .Select(m => new { role = m.Role, content = m.Text, images = m.Images }) });
        using var response = await clients.CreateClient("ParallelAi").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        var hasImages = messages.Any(m => (m.Images?.Count ?? 0) > 0);
        if (!response.IsSuccessStatusCode)
            return new(new((int)response.StatusCode is 400 or 401 or 403 or 422 or 429 or 503 or 504 ? (int)response.StatusCode : 502, null,
                hasImages && (int)response.StatusCode == 422 ? "目前 AI 服務無法處理圖片，請確認模型具備圖片理解能力。" : "AI 服務暫時無法回覆。"), "");
        if (hasImages && (!response.Headers.TryGetValues("X-Assistant-Images-Contract", out var contract) || !contract.Contains("1")))
            return new(new(503, null, "圖片服務尚未更新，請管理者更新 AI 服務後再送出附件。"), "");
        if (structured && (!response.Headers.TryGetValues("X-Assistant-Json-Contract", out var jsonContract) || !jsonContract.Contains("1")))
            return new(new(503, null, "本機AI Gateway尚未更新JSON輸出契約，請更新並重新啟動Parallel。"), "", "json-contract");
        using var json = JsonDocument.Parse(await AiClient.ReadBoundedAsync(response, token));
        var content = json.RootElement.GetProperty("content").GetString();
        var model = json.RootElement.TryGetProperty("model", out var value) && value.ValueKind == JsonValueKind.String &&
            System.Text.RegularExpressions.Regex.IsMatch(value.GetString() ?? "", @"\A[a-zA-Z0-9._:-]{1,150}\z") ? value.GetString()! : "";
        return new(string.IsNullOrWhiteSpace(content) ? new(422, null, "AI 沒有回傳完整內容。") : new(200, content, ""), model);
    }
}
