using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

// Explicit site preferences, separate from inferred source knowledge and business facts.
public sealed record AssistantConversationStyle(string Tone = "friendly", string Detail = "normal", bool Enabled = false)
{
    public static AiMemoryScope Scope(long websiteId) => new(1, websiteId, null, "assistant", "conversation-style");
    public static string MemoryKey => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes("assistant-conversation-style-v1"))).ToLowerInvariant();

    [System.Text.Json.Serialization.JsonIgnore, Newtonsoft.Json.JsonIgnore]
    public bool IsValid => (Tone is "inherit" or "friendly" or "professional" or "direct") && (Detail is "inherit" or "brief" or "normal" or "detailed");

    public static AssistantConversationStyle Read(AiMemoryDocument? document)
    {
        if (document == null) return new();
        var style = JsonSerializer.Deserialize<AssistantConversationStyle>(document.Payload);
        if (style == null || !style.IsValid) throw new AiSettingsException("聊天語氣設定不完整，請重新儲存。");
        return style;
    }

    [System.Text.Json.Serialization.JsonIgnore, Newtonsoft.Json.JsonIgnore]
    public string Instructions => "你是網站後台助理，所有回覆使用台灣繁體中文（zh-TW），不要使用簡體字；即使歷史訊息或附件是簡體，也以繁體回覆，除非使用者本次明確要求其他語言。" + (Tone switch
    {
        "professional" => "語氣專業正式。",
        "direct" => "語氣直接，先說重點。",
        _ => "語氣親切自然。"
    }) + (Detail switch
    {
        "brief" => "回覆精簡，避免冗長說明。",
        "detailed" => "需要時提供清楚的步驟與解釋。",
        _ => "回覆長度適中。"
    }) + "本次明確的表達偏好優先，但不得改變權限與事實。對話風格不等於文章或商品文案風格。" +
    "目前僅提供文字建議，沒有查詢站台業務資料、修改商品、文章、畫布、導頁或發布的工具。" +
    "不得宣稱已查詢、修改或完成操作；未提供的網站資訊、價格、認證、庫存、優惠與運費均不得編造。";
}
