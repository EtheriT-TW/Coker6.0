using System.Text.Json;

namespace EtheriT.Assistant.Core;

// 通用小助手核心：只放流程與介面，不引用任何特定系統（Coker、ERP…）的資料或權限類別。

/// <summary>工具種類：Read 只讀；Propose 只產生待確認的修改提案；Handoff 交給系統既有的專屬流程處理本次回覆。</summary>
public enum AssistantToolKind { Read, Propose, Handoff }

/// <summary>提供給模型看的工具說明。ArgumentsHint 是參數 JSON 範例，由程式維護。</summary>
public sealed record AssistantToolDefinition(string Name, string Description, string ArgumentsHint, AssistantToolKind Kind);

/// <summary>回覆附帶的介面動作（導頁按鈕、提案確認卡等），由各通道自行呈現。</summary>
/// <summary>TargetId：要開啟的單筆資料（例如商品 Id）；Keyword：開啟列表時帶入的搜尋字。</summary>
public sealed record AssistantUiAction(string Key, string Title, string Operation = "view", Guid? ReferenceId = null, Guid? Revision = null,
    long? TargetId = null, string? Keyword = null);

public sealed record AssistantToolOutcome(string Status, string Summary, object? Data = null, IReadOnlyList<AssistantUiAction>? Actions = null)
{
    /// <summary>true 表示交由系統的專屬流程產生本次回覆，迴圈結束。</summary>
    public bool EndsTurn { get; init; }
}

/// <summary>這次對話是誰、在哪個站台、從哪個通道發出的。由後端決定，模型不能提供。</summary>
public sealed record AssistantCaller(long SiteId, long UserId, string Channel, Guid ConversationId, Guid RequestId, string UserMessage);

public sealed record AssistantToolContext(AssistantCaller Caller, string Provider, string Model, IReadOnlyList<AssistantStep> PriorSteps);

public interface IAssistantTool
{
    AssistantToolDefinition Definition { get; }
    Task<AssistantToolOutcome> InvokeAsync(JsonElement arguments, AssistantToolContext context, CancellationToken token);
}

/// <summary>工具可預期的失敗（參數錯誤、資料不存在、權限變更），訊息會回給模型與使用者。</summary>
public sealed class AssistantToolException(string message) : Exception(message) { }

/// <summary>送給模型的訊息。Attachment 讓各系統的轉接器帶入圖片等原始資料。</summary>
public sealed record AssistantModelMessage(string Role, string Text, object? Attachment = null);

public sealed record AssistantCompletion(int Status, string? Content, string Model, string Message = "")
{
    public bool Success => Status == 200 && !string.IsNullOrWhiteSpace(Content);
}

/// <summary>模型轉接器：各供應商（Claude、OpenAI、Gemini、Parallel）各自實作，回傳一個 JSON 物件字串。</summary>
public interface IAssistantModel
{
    string Provider { get; }
    Task<AssistantCompletion> CompleteJsonAsync(string instructions, IReadOnlyList<AssistantModelMessage> messages, CancellationToken token);
}

/// <summary>每一步工具呼叫的紀錄，用來追蹤「在什麼情況下做了什麼」。</summary>
public sealed record AssistantStep(int Index, string Tool, string ArgumentsJson, string Status, string Summary, long DurationMs);

public sealed record AssistantRunResult(int Status, string? Reply, string Message, IReadOnlyList<AssistantStep> Steps,
    IReadOnlyList<AssistantUiAction> Actions, string Model, string? HandoffTool = null)
{
    /// <summary>模型聲稱已做／將做某個動作，但這一輪沒有對應的工具結果（呼叫端可自動補做）。</summary>
    public bool UnfulfilledClaim { get; init; }
    /// <summary>驗證層說明缺了什麼（寫入紀錄用）。</summary>
    public string? VerifierIssue { get; init; }
    /// <summary>格式不正確時模型最後一次的原始輸出（截斷，查看過程用）。</summary>
    public string? InvalidOutput { get; init; }
}
