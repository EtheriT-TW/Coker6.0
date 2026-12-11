using EtheriT.Assistant.Core;
using EtheriT.Coker.Application.Shared.Ai;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>
/// 依站台 AI 設定（付費 Claude／OpenAI／Gemini，或系統預設的 Parallel）呼叫模型。
/// 第一階段統一使用「JSON 物件輸出」的工具協定，不依賴各家的原生 tool calling。
/// </summary>
public sealed class CokerAssistantModel(AssistantModelTransport transport, WebsiteAiSettings settings) : IAssistantModel
{
    public string Provider => settings.EffectiveProvider;

    public async Task<AssistantCompletion> CompleteJsonAsync(string instructions, IReadOnlyList<AssistantModelMessage> messages, CancellationToken token)
    {
        // 原始對話訊息帶著圖片附件，直接沿用；工具結果等新增訊息則只有文字。
        var mapped = messages.Select(m => m.Attachment as AiMessage ?? new AiMessage(m.Role, m.Text)).ToArray();
        var reply = await transport.Chat(settings, AiUsageFeatures.AssistantChat, instructions, mapped, token, structured: true);
        return new(reply.Result.Status, reply.Result.Content, reply.Model, reply.Result.Message);
    }
}
