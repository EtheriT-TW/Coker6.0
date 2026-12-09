using System.Text.RegularExpressions;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>
/// 頁面編輯器（GrapesJS）在送出對話時附上的「目前畫面」：選取的區塊 HTML／CSS 與樣式參考。
/// 只用於本次請求，不寫入對話紀錄。CaptureId 讓瀏覽器把之後的修改提案套回同一次擷取的畫面。
/// </summary>
public sealed record AssistantCanvasInput(string CaptureId, string? SelectedId, string? SelectedName, string? Html, string? Css,
    string? StyleContext, string? RuntimeContext, string[]? Resources, string[]? AvailableSettings, string? ContentId = null, string? Scope = null)
{
    public bool HasSelection => !string.IsNullOrEmpty(SelectedId) && !string.IsNullOrEmpty(Html);

    /// <summary>回傳錯誤訊息；null 表示格式正確。</summary>
    public string? Validate()
    {
        if (!Regex.IsMatch(CaptureId ?? "", @"\A[A-Za-z0-9-]{8,64}\z")) return "編輯器資訊不完整，請重新整理編輯頁面。";
        if (Scope is not (null or "selected" or "canvas")) return "修改範圍資訊不正確，請重新選取區塊。";
        if (ContentId != null && !Regex.IsMatch(ContentId, @"\A[0-9]{1,19}\z")) return "編輯中內容的識別資訊不正確，請重新整理頁面。";
        if (SelectedId is { Length: > 200 } || SelectedName is { Length: > 100 }) return "選取區塊資訊不正確，請重新選取。";
        if (Html is { Length: > 64000 }) return "選取區塊的內容太長，請選取較小的區塊後重試。";
        if (Css is { Length: > 32000 }) return "選取區塊的樣式太多，請選取較小的區塊後重試。";
        if (StyleContext is { Length: > 16000 } || RuntimeContext is { Length: > 12000 }) return "區塊樣式參考資料太多，請選取較小的區塊後重試。";
        if (Resources is { Length: > 32 } || Resources?.Any(x => x == null || x.Length > 500) == true) return "畫布資源資訊不正確。";
        if (AvailableSettings is { Length: > 2 } || AvailableSettings?.Any(x => x is not ("link" or "directory")) == true) return "設定功能資訊不正確。";
        return null;
    }
}

/// <summary>單次對話請求的附帶資訊（目前頁面、編輯器畫面），由 AssistantChatController 設定，工具讀取。</summary>
public sealed class AssistantRequestContext
{
    public string? PageController { get; set; }
    public string? PageAction { get; set; }
    public AssistantCanvasInput? Canvas { get; set; }
}

/// <summary>只在特定情境（例如開著頁面編輯器）才提供給模型的工具。</summary>
public interface IContextualAssistantTool
{
    bool Applicable(AssistantRequestContext context);
}
