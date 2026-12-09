using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Startup;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>內建版型：程式產生 Bootstrap 5 結構，文字一律編碼，模型只能填內容、不能寫 HTML。</summary>
public sealed record CanvasLayout(string Id, string Name, string UseFor, string Slots);

public static class CanvasLayoutCatalog
{
    public static readonly IReadOnlyList<CanvasLayout> All =
    [
        new("text", "文字段落", "商品或內容的描述段落，可加小標題", "title?, text"),
        new("bullets", "重點條列", "賣點、特色、注意事項", "title?, text?, items[].title"),
        new("features-3", "三欄特色", "三到六個賣點，每個有小標與說明", "title?, items[].title + items[].text（3～6 個）"),
        new("image-left", "左圖右文", "搭配既有圖片介紹一個重點", "title?, text, image.src（頁面上已有的圖片）, image.alt"),
        new("image-right", "右圖左文", "同左圖右文，圖片在右", "title?, text, image.src, image.alt"),
        new("spec-table", "規格表", "商品規格、尺寸、配件", "title?, rows[].label + rows[].value"),
        new("faq", "常見問答", "購買前常見問題", "title?, items[].title（問題）+ items[].text（回答）"),
        new("notice", "提示框", "保固、出貨、注意事項等提醒", "title?, text"),
        new("cta", "行動呼籲", "引導前往購買、聯絡或其他頁面", "title, text?, button.text, button.href（站內路徑或 https）")
    ];

    public static CanvasLayout? Find(string? id) => All.FirstOrDefault(x => x.Id == id);

    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All);
    private static string E(string value) => Encoder.Encode(value);

    /// <summary>依版型與內容產生 HTML。images 為目前畫面已有的圖片網址，圖片只能從中挑選。</summary>
    public static string Render(CanvasLayout layout, JsonElement content, IReadOnlyCollection<string> images)
    {
        string? Text(string name, int max) => CokerAssistantToolbox.Text(content, name, max);
        var title = Text("title", 120);
        var text = Text("text", 3000);
        var items = Items(content, "items", 8);
        var html = new StringBuilder("<section class=\"py-4\">");
        void Title(string tag = "h2") { if (title != null) html.Append($"<{tag} class=\"h4 mb-3\">{E(title)}</{tag}>"); }
        void Paragraphs(string? value)
        {
            if (value == null) return;
            foreach (var part in Regex.Split(value, @"\n\s*\n").Select(x => x.Trim()).Where(x => x.Length > 0))
                html.Append("<p>").Append(string.Join("<br>", part.Split('\n').Select(line => E(line.Trim())))).Append("</p>");
        }
        switch (layout.Id)
        {
            case "text": Title(); Paragraphs(text ?? throw Need("text")); break;
            case "notice":
                html.Append("<div class=\"border rounded p-3 bg-light\">"); Title("h3"); Paragraphs(text ?? throw Need("text")); html.Append("</div>"); break;
            case "bullets":
                Title(); Paragraphs(text);
                if (items.Count == 0) throw Need("items");
                // 頁面常是置中排版：條列固定靠左並留縮排，項目符號才會跟文字在一起。
                html.Append("<ul class=\"text-start ps-4 mb-0\">"); foreach (var item in items) html.Append("<li>").Append(E(item.Title)).Append(item.Text is { } t ? "：" + E(t) : "").Append("</li>"); html.Append("</ul>");
                break;
            case "features-3":
            case "faq":
                Title();
                if (items.Count == 0) throw Need("items");
                if (layout.Id == "faq")
                    foreach (var item in items) html.Append("<div class=\"mb-3\"><h3 class=\"h6 fw-bold\">").Append(E(item.Title)).Append("</h3><p>").Append(E(item.Text ?? "")).Append("</p></div>");
                else
                {
                    html.Append("<div class=\"row g-3\">");
                    foreach (var item in items)
                        html.Append("<div class=\"col-12 col-md-4\"><div class=\"h-100 border rounded p-3\"><h3 class=\"h6 fw-bold\">").Append(E(item.Title))
                            .Append("</h3><p class=\"mb-0\">").Append(E(item.Text ?? "")).Append("</p></div></div>");
                    html.Append("</div>");
                }
                break;
            case "image-left":
            case "image-right":
            {
                var image = content.ValueKind == JsonValueKind.Object && content.TryGetProperty("image", out var i) ? i : default;
                var src = image.ValueKind == JsonValueKind.Object ? CokerAssistantToolbox.Text(image, "src", 1000) : null;
                var alt = image.ValueKind == JsonValueKind.Object ? CokerAssistantToolbox.Text(image, "alt", 200) ?? title ?? "" : title ?? "";
                if (src == null || !images.Contains(src)) throw new AssistantToolException("image.src 必須是目前畫面上已有的圖片網址（可先用 canvas.inspect 查看）。");
                var picture = $"<div class=\"col-12 col-md-6\"><img src=\"{E(src)}\" alt=\"{E(alt)}\" class=\"img-fluid rounded\" loading=\"lazy\"></div>";
                html.Append("<div class=\"row g-4 align-items-center\">");
                if (layout.Id == "image-left") html.Append(picture);
                html.Append("<div class=\"col-12 col-md-6\">"); Title(); Paragraphs(text ?? throw Need("text")); html.Append("</div>");
                if (layout.Id == "image-right") html.Append(picture);
                html.Append("</div>");
                break;
            }
            case "spec-table":
            {
                Title();
                var rows = new List<(string, string)>();
                if (content.ValueKind == JsonValueKind.Object && content.TryGetProperty("rows", out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var row in list.EnumerateArray().Take(30))
                        if (CokerAssistantToolbox.Text(row, "label", 100) is { } label) rows.Add((label, CokerAssistantToolbox.Text(row, "value", 300) ?? ""));
                if (rows.Count == 0) throw Need("rows");
                html.Append("<div class=\"table-responsive\"><table class=\"table table-bordered\"><tbody>");
                foreach (var (label, value) in rows) html.Append("<tr><th scope=\"row\" class=\"w-25\">").Append(E(label)).Append("</th><td>").Append(E(value)).Append("</td></tr>");
                html.Append("</tbody></table></div>");
                break;
            }
            case "cta":
            {
                html.Append("<div class=\"text-center border rounded p-4\">"); Title(); Paragraphs(text);
                var button = content.ValueKind == JsonValueKind.Object && content.TryGetProperty("button", out var b) ? b : default;
                var label = button.ValueKind == JsonValueKind.Object ? CokerAssistantToolbox.Text(button, "text", 40) : null;
                var href = button.ValueKind == JsonValueKind.Object ? CokerAssistantToolbox.Text(button, "href", 500) : null;
                if (label == null || href == null || !(Regex.IsMatch(href, @"\A/(?!/)[^\s\\]*\z") || Regex.IsMatch(href, @"\Ahttps://[^\s\\]+\z", RegexOptions.IgnoreCase)))
                    throw new AssistantToolException("button 需要 text 與 href（站內路徑 / 開頭，或 https 網址）。");
                html.Append($"<a class=\"btn btn-primary\" href=\"{E(href)}\">{E(label)}</a></div>");
                break;
            }
        }
        return html.Append("</section>").ToString();
    }

    private static AssistantToolException Need(string name) => new("這個版型需要填寫 " + name + "。");

    private static List<(string Title, string? Text)> Items(JsonElement content, string name, int max)
    {
        var result = new List<(string, string?)>();
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) return result;
        foreach (var item in list.EnumerateArray().Take(max))
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 and <= 300 } s) { result.Add((s.Trim(), null)); continue; }
            if (CokerAssistantToolbox.Text(item, "title", 200) is { } title) result.Add((title, CokerAssistantToolbox.Text(item, "text", 1000)));
        }
        return result;
    }
}

/// <summary>列出內建版型，供使用者指定或模型挑選。</summary>
public sealed class CanvasLayoutListTool : ICokerAssistantTool, IContextualAssistantTool
{
    public string? Feature => null;
    public bool RequiresUpdate => false;
    public string Title => "列出可用版型";
    // 版型清單已直接寫進編輯器指示，不再讓模型花一步查詢（小模型步數有限）；保留類別供系統認知頁列出。
    public bool Applicable(AssistantRequestContext context) => false;
    public AssistantToolDefinition Definition { get; } = new("canvas.layouts",
        "列出可以插入頁面的內建版型（id、名稱、適合用途、要填的內容）。使用者指定版型、或要新增一個區段時先看這個。", "{}", AssistantToolKind.Read);
    public Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token) =>
        Task.FromResult(new AssistantToolOutcome("read", "共有 " + CanvasLayoutCatalog.All.Count + " 種內建版型。",
            CanvasLayoutCatalog.All.Select(x => new { x.Id, 名稱 = x.Name, 適合 = x.UseFor, 內容 = x.Slots }).ToArray(), null));
}

/// <summary>
/// 依版型在指定位置插入新區段（新增描述、規格表、圖文、問答等）。不改動原有內容，產生「預覽並套用」卡片；
/// 位置未指定時由模型依頁面結構判斷，並寫在卡片與回覆中。
/// </summary>
public sealed class CanvasInsertTool(AssistantRequestContext request, AssistantProposalService proposals,
    NavigationProvider navigation, IHttpContextAccessor http) : ICokerAssistantTool, IContextualAssistantTool
{
    public string? Feature => null;
    public bool RequiresUpdate => true;
    public string Title => "在頁面插入新區段（依版型，需按鈕套用）";
    public IReadOnlyList<string> Covers => [];
    public bool Applicable(AssistantRequestContext context) => context.Canvas != null;
    public AssistantToolDefinition Definition { get; } = new("canvas.insert",
        "在編輯中的頁面插入一個新區段，不動原有內容。layout 為 canvas.layouts 的 id；content 填該版型需要的內容（完整文案）。" +
        "anchorId 為 canvas.inspect 回傳的區塊 id（不填＝目前選取的區塊），position 為 before 或 after；選取整頁且不填 anchorId 時 before＝最上方、after＝最下方。" +
        "placement 用一句話說明放在哪裡與原因。使用者沒指定位置時，請自行依頁面結構挑選合適位置。",
        "{\"layout\":\"text\",\"anchorId\":\"i3k9\",\"position\":\"after\",\"placement\":\"放在商品主圖下方，先介紹商品再看細節\",\"content\":{\"title\":\"商品特色\",\"text\":\"第一段…\\n\\n第二段…\"}}",
        AssistantToolKind.Propose);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var input = request.Canvas;
        if (input == null || !input.HasSelection) return new("needs-selection", CanvasEditTool.SelectionProblem(input), null, null);
        var content = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("content", out var c) ? c : default;
        // 小模型常填錯版型名稱：依內容形狀退回合適版型，不讓整個請求失敗。
        var itemCount = content.ValueKind == JsonValueKind.Object && content.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
        var layout = CanvasLayoutCatalog.Find(CokerAssistantToolbox.Text(args, "layout", 40))
            ?? CanvasLayoutCatalog.Find(itemCount >= 3 ? "features-3" : itemCount > 0 ? "bullets" : "text")!;
        var position = CokerAssistantToolbox.Text(args, "position", 10) ?? "after";
        if (position is not ("before" or "after")) position = "after";
        var anchorId = CokerAssistantToolbox.Text(args, "anchorId", 200);
        var placement = CokerAssistantToolbox.Text(args, "placement", 200);
        var document = new HtmlAgilityPack.HtmlDocument();
        document.LoadHtml(input.Html);
        // 錨點不在可編輯內容中（例如商品主圖屬於商品頁版型）時，改放在編輯內容的最上方／最下方。
        var anchorMissing = anchorId != null && (!Regex.IsMatch(anchorId, @"\A[A-Za-z_][A-Za-z0-9_-]{0,199}\z") ||
            document.DocumentNode.SelectSingleNode($"//*[@id='{anchorId}']") == null);
        if (anchorMissing) anchorId = null;
        var images = (document.DocumentNode.SelectNodes("//img[@src]") ?? Enumerable.Empty<HtmlAgilityPack.HtmlNode>())
            .Select(x => x.GetAttributeValue("src", "")).Where(x => x.Length > 0).ToHashSet(StringComparer.Ordinal);
        var html = CanvasLayoutCatalog.Render(layout, content, images);

        var controller = request.PageController ?? ""; var action = request.PageAction ?? "";
        if (!Regex.IsMatch(controller, @"\A[A-Za-z0-9_]{1,80}\z") || !Regex.IsMatch(action, @"\A[A-Za-z0-9_]{1,80}\z"))
            throw new AssistantToolException("無法辨識目前的編輯頁面，請重新整理頁面後再試。");
        await navigation.BuildAuthorizedSiteAsync(controllerName: controller, actionName: action);
        var permission = http.HttpContext!.GetPermission();
        if (!permission.CanVisble || !permission.CanUpdate) throw new AssistantToolException("目前帳號沒有這個頁面的修改權，無法產生修改。");

        var where = anchorMissing ? (position == "before" ? "編輯內容最上方" : "編輯內容最下方") : placement?.TrimEnd('。', '.', ' ') ?? (anchorId == null
            ? (input.Scope == "canvas" ? (position == "before" ? "頁面最上方" : "頁面最下方") : "選取區塊「" + input.SelectedName + "」" + (position == "before" ? "上方" : "下方"))
            : "指定區塊" + (position == "before" ? "上方" : "下方"));
        var page = controller + "/" + action;
        var payload = new CanvasProposalPayload(input.CaptureId, input.SelectedId!, input.SelectedName, page, "插入「" + layout.Name + "」：" + where, "insert",
            html, true, false, [], [], [], where, input.Html!, input.Css ?? "") { Operation = "insert", Position = position, AnchorId = anchorId, Layout = layout.Name };
        var proposal = await proposals.Create(context, CanvasEditTool.Action, page, "新增「" + layout.Name + "」｜位置：" + where, payload, token);
        return new("proposed", "已準備好新增「" + layout.Name + "」區段，請在下方卡片預覽並套用。",
            null, [new AssistantUiAction("canvas", "預覽並套用到畫面", "canvas", proposal.Id, proposal.Revision)]) { EndsTurn = true };
    }
}
