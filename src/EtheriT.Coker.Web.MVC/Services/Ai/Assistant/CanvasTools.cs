using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Startup;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>畫布修改提案的內容：瀏覽器依 CaptureId 找回當時選取的區塊，驗證後套用到編輯器（存檔仍由編輯器原本的儲存處理）。</summary>
public sealed record CanvasProposalPayload(string CaptureId, string SelectedId, string? SelectedName, string Page, string Instruction, string Mode,
    string? Html, bool HtmlChanged, bool PreserveContent, IReadOnlyList<CanvasAiStyle> Styles, IReadOnlyList<CanvasAiRuntimeAssertion> RuntimeAssertions,
    IReadOnlyList<CanvasAiSettingsAction> SettingsActions, string Message, string BeforeHtml, string BeforeCss)
{
    /// <summary>replace＝修改選取區塊；insert＝在錨點前後插入新區段（不動原內容）。</summary>
    public string Operation { get; init; } = "replace";
    public string? Position { get; init; }
    public string? AnchorId { get; init; }
    public string? Layout { get; init; }
}

/// <summary>讀取目前在頁面編輯器選取的區塊（文字、標題、圖片），供撰稿或討論排版時參考。</summary>
public sealed class CanvasInspectTool(AssistantRequestContext request) : ICokerAssistantTool, IContextualAssistantTool
{
    public string? Feature => null;
    public bool RequiresUpdate => false;
    public string Title => "讀取目前編輯中的區塊";
    public bool Applicable(AssistantRequestContext context) => context.Canvas != null;
    public AssistantToolDefinition Definition { get; } = new("canvas.inspect",
        "讀取使用者目前在頁面編輯器選取的區塊：文字內容、標題、圖片與連結。要討論或改寫畫面內容前先用這個了解現況。", "{}", AssistantToolKind.Read);

    private static string Short(string value, int max) => value.Length <= max ? value : value[..max] + "…";

    /// <summary>頁面（或選取區塊）的第一層區塊：id、順序、文字摘要、第一張圖片，供選擇插入位置。</summary>
    public static IReadOnlyList<object> Outline(AssistantCanvasInput canvas, int max = 40)
    {
        if (!canvas.HasSelection) return [];
        var document = new HtmlAgilityPack.HtmlDocument();
        document.LoadHtml(canvas.Html);
        static string Clean(string? text) => Regex.Replace(System.Net.WebUtility.HtmlDecode(text ?? ""), @"\s+", " ").Trim();
        var root = document.DocumentNode;
        // 只有一個外層容器時往下展開，最多三層。
        for (var depth = 0; depth < 3; depth++)
        {
            var elements = root.ChildNodes.Where(n => n.NodeType == HtmlAgilityPack.HtmlNodeType.Element).ToArray();
            if (elements.Length != 1 || elements[0].ChildNodes.Count(n => n.NodeType == HtmlAgilityPack.HtmlNodeType.Element) == 0) break;
            root = elements[0];
        }
        return root.ChildNodes.Where(n => n.NodeType == HtmlAgilityPack.HtmlNodeType.Element && n.GetAttributeValue("id", "").Length > 0)
            .Take(max).Select((n, index) => (object)new
            {
                順序 = index + 1, id = n.GetAttributeValue("id", ""), tag = n.Name,
                文字 = Short(Clean(n.InnerText), 50),
                圖片 = (n.Name == "img" ? n : n.Descendants("img").FirstOrDefault()) is { } img
                    ? Short(img.GetAttributeValue("alt", "") is { Length: > 0 } alt ? "圖：" + alt : "圖：" + img.GetAttributeValue("src", ""), 80) : null
            }).ToArray();
    }

    public Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var canvas = request.Canvas;
        if (canvas == null || !canvas.HasSelection)
            return Task.FromResult(new AssistantToolOutcome("needs-selection", CanvasEditTool.SelectionProblem(canvas), null, null));
        var document = new HtmlAgilityPack.HtmlDocument();
        document.LoadHtml(canvas.Html);
        string Clean(string? text) => Regex.Replace(System.Net.WebUtility.HtmlDecode(text ?? ""), @"\s+", " ").Trim();
        var root = document.DocumentNode;
        var headings = (root.SelectNodes("//h1|//h2|//h3|//h4|//h5|//h6") ?? Enumerable.Empty<HtmlAgilityPack.HtmlNode>())
            .Select(h => new { level = h.Name, text = Clean(h.InnerText) }).Where(h => h.text.Length > 0).Take(20).ToArray();
        var images = (root.SelectNodes("//img") ?? Enumerable.Empty<HtmlAgilityPack.HtmlNode>())
            .Select(i => new { src = i.GetAttributeValue("src", ""), alt = i.GetAttributeValue("alt", "") }).Take(20).ToArray();
        var links = (root.SelectNodes("//a") ?? Enumerable.Empty<HtmlAgilityPack.HtmlNode>())
            .Select(a => new { text = Clean(a.InnerText), href = a.GetAttributeValue("href", "") }).Take(20).ToArray();
        var text = Clean(root.InnerText);
        // 第一層區塊（含 id），供 canvas.insert 選擇插入位置。
        var blocks = Outline(canvas);
        var data = new
        {
            selected = canvas.SelectedName ?? "選取的區塊",
            scope = canvas.Scope == "canvas" ? "整個頁面" : "選取的區塊",
            text = text.Length <= 4000 ? text : text[..4000] + "…（以下省略）",
            blocks, headings, images, links,
            elementCount = root.Descendants().Count(n => n.NodeType == HtmlAgilityPack.HtmlNodeType.Element)
        };
        return Task.FromResult(new AssistantToolOutcome("read", "已讀取「" + data.selected + "」的內容。", data, null));
    }
}

/// <summary>
/// 依使用者需求產生目前選取區塊的修改（樣式、文字、排版）。沿用原畫布 AI 的生成與安全驗證，
/// 結果存成修改提案；使用者在對話中按「預覽並套用」才改變編輯器畫面，按頁面原本的儲存才寫入。
/// </summary>
public sealed class CanvasEditTool(AssistantRequestContext request, CanvasAiService canvas, AssistantProposalService proposals,
    NavigationProvider navigation, IHttpContextAccessor http, LoginUserData user) : ICokerAssistantTool, IContextualAssistantTool
{
    public const string Action = "canvas.edit";
    public string? Feature => null;
    public bool RequiresUpdate => true;
    public string Title => "修改編輯中的區塊（樣式、文字、排版，需按鈕套用）";
    public IReadOnlyList<string> Covers => [];
    public bool Applicable(AssistantRequestContext context) => context.Canvas != null;
    public AssistantToolDefinition Definition { get; } = new(Action,
        "修改使用者在頁面編輯器選取的區塊。instruction 寫清楚要怎麼改（可包含要換上的完整文案）；mode：style＝只改樣式不動文字，content＝改文字或結構，layout＝重新排版，auto＝自動判斷。" +
        "結果會變成一張「預覽並套用」卡片，使用者按下才會改變畫面，存檔仍要使用者自己按儲存；不要宣稱已經修改完成。",
        "{\"instruction\":\"標題改成深藍色並放大一級\",\"mode\":\"auto\"}", AssistantToolKind.Propose);

    /// <summary>沒有可用的選取內容時，告訴模型確切原因（沒選取或內容太大），讓它正確轉告使用者。</summary>
    internal static string SelectionProblem(AssistantCanvasInput? input) =>
        input?.SelectedName is { Length: > 0 } name
            ? "選取的是「" + name + "」，內容超過可處理的大小，請使用者改點選要修改的那一個區塊（例如那張圖片所在的區塊）再說一次需求。"
            : "使用者目前沒有開啟可編輯的畫面，請他在頁面編輯器點選要處理的區塊再說一次需求。";

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var input = request.Canvas;
        if (input == null || !input.HasSelection) return new("needs-selection", SelectionProblem(input), null, null);
        var instruction = CokerAssistantToolbox.Text(args, "instruction", 4000) ?? throw new AssistantToolException("請在 instruction 說明要怎麼修改。");
        var mode = CokerAssistantToolbox.Text(args, "mode", 10) ?? "auto";
        if (mode is not ("auto" or "style" or "content" or "layout")) mode = "auto";
        var controller = request.PageController ?? ""; var action = request.PageAction ?? "";
        if (!Regex.IsMatch(controller, @"\A[A-Za-z0-9_]{1,80}\z") || !Regex.IsMatch(action, @"\A[A-Za-z0-9_]{1,80}\z"))
            throw new AssistantToolException("無法辨識目前的編輯頁面，請重新整理頁面後再試。");
        // 以目前編輯頁面的權限為準：要能檢視與修改這一頁，才產生修改。
        await navigation.BuildAuthorizedSiteAsync(controllerName: controller, actionName: action);
        var permission = http.HttpContext!.GetPermission();
        if (!permission.CanVisble || !permission.CanUpdate)
            throw new AssistantToolException("目前帳號沒有這個頁面的修改權，無法產生修改。");

        var locale = (await user.GetWebsiteLocal())?.Trim() ?? "";
        if (locale.Length == 0) throw new AssistantToolException("目前網站尚未設定語系，請先到網站資料設定語系。");
        var canvasRequest = new CanvasAiRequest
        {
            WebsiteId = context.Caller.SiteId, Controller = controller, Action = action, Scope = input.Scope == "canvas" ? "canvas" : "selected",
            Prompt = instruction, SelectedId = input.Scope == "canvas" ? "" : input.SelectedId!, Html = input.Html!, Css = input.Css ?? "",
            StyleContext = input.StyleContext ?? "[]", RuntimeContext = input.RuntimeContext ?? "[]", History = "[]",
            Resources = input.Resources ?? [], AvailableSettings = input.AvailableSettings ?? [],
            AutoDetect = mode == "auto", PreserveContent = mode == "style",
            WebsiteLocale = locale, ReplyLocale = locale, ConversationLocale = "", BrowserLocale = "",
            MemoryUserId = context.Caller.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            PermissionScope = controller + "/" + action, ViaAssistant = true
        };
        var invalid = Controllers.api.CanvasAiController.ValidatePayload(canvasRequest);
        if (invalid != null) throw new AssistantToolException(invalid);
        var result = await canvas.Generate(canvasRequest, token);
        if (result.Status != 200)
            return new(result.NeedsClarification ? "needs-input" : "failed",
                (result.NeedsClarification ? "需要使用者補充：" : "沒有產生修改：") + result.Message, null, null);

        var page = controller + "/" + action;
        var payload = new CanvasProposalPayload(input.CaptureId, input.SelectedId!, input.SelectedName, page, instruction, mode,
            result.Html, result.HtmlChanged, canvasRequest.PreserveContent, result.Styles, result.RuntimeAssertions, result.SettingsActions,
            result.Message, input.Html!, input.Css ?? "");
        var title = "修改「" + (input.SelectedName ?? "選取的區塊") + "」：" + (instruction.Length <= 60 ? instruction : instruction[..60] + "…");
        var proposal = await proposals.Create(context, Action, page, title, payload, token);
        var summary = string.IsNullOrWhiteSpace(result.Message) ? "已依你的需求準備好修改。" : result.Message.Trim();
        return new("proposed", summary, null, [new AssistantUiAction("canvas", "預覽並套用到畫面", "canvas", proposal.Id, proposal.Revision)])
        { EndsTurn = true };
    }
}
