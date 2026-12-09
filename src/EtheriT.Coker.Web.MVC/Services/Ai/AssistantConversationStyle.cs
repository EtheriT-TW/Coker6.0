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

    /// <summary>新版小助手（有工具）使用的語氣指示：只描述語言與風格，不含舊版「沒有工具」的限制。</summary>
    [System.Text.Json.Serialization.JsonIgnore, Newtonsoft.Json.JsonIgnore]
    public string ToneInstructions => "回覆風格（後台設定，每則回覆都要遵守）：使用台灣繁體中文（zh-TW），不要使用簡體字。" + (Tone switch
    {
        "professional" => "語氣專業正式：稱呼「您」，用完整句子，不用口語語助詞（啦、喔、囉）與表情符號。",
        "direct" => "語氣直接：第一句就給結論或結果，不寒暄、不客套、不重述問題。",
        _ => "語氣親切自然：像熟悉後台的同事，口語、有溫度，可以用「好的」「沒問題」開頭。"
    }) + (Detail switch
    {
        "brief" => "回覆精簡：最多三句話或三點條列，除非使用者要求細節。",
        "detailed" => "回覆詳細：需要時列出步驟、原因與注意事項。",
        _ => "回覆長度適中：先給重點，必要時補一兩句說明。"
    }) + "使用者本次明確要求的表達方式優先。對話風格不等於文章或商品文案風格。";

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
