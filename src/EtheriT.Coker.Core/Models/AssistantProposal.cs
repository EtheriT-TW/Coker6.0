namespace EtheriT.Coker.Core.Models;

// AI 小助手產生的修改提案。管理者在確認卡按確認後才寫入業務資料；
// 這筆紀錄同時保存「當時的對話與工具呼叫過程」，作為修改的來由追蹤。
public sealed class AssistantProposal
{
    public Guid Id { get; set; }
    public long WebsiteId { get; set; }
    public long UserId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid RequestId { get; set; }
    public Guid Revision { get; set; }
    /// <summary>寫入動作，例如 tags.setBrand。</summary>
    public string Tool { get; set; } = "";
    /// <summary>對應的後台功能 Key（JobMenu.PageName），確認時重新檢查此功能的修改權。</summary>
    public string Feature { get; set; } = "";
    /// <summary>pending、applied、partial、rejected、expired。</summary>
    public string State { get; set; } = "pending";
    public string Title { get; set; } = "";
    /// <summary>觸發這次提案的使用者訊息（節錄）。</summary>
    public string UserMessage { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>每筆修改的修改前／修改後與理由。</summary>
    public string ItemsJson { get; set; } = "[]";
    /// <summary>產生提案前的工具呼叫過程。</summary>
    public string TraceJson { get; set; } = "[]";
    /// <summary>確認後每筆的實際結果。</summary>
    public string? ResultJson { get; set; }
    public long? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}
