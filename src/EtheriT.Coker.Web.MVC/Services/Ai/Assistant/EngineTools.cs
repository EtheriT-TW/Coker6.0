using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Assistant.Core;
using Microsoft.Extensions.DependencyInjection;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>沿用既有 AssistantEngine 的唯讀能力（權限、站台隔離與結果格式都由引擎處理）。</summary>
public abstract class EngineBackedTool(AssistantEngine engine) : ICokerAssistantTool
{
    public abstract AssistantToolDefinition Definition { get; }
    public virtual string? Feature => null;
    public bool RequiresUpdate => false;
    public virtual IReadOnlyList<string> Covers => [];
    public abstract string Title { get; }
    protected abstract AssistantToolPlan Plan(JsonElement args);

    public virtual async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token) =>
        Convert(await engine.Execute(Plan(args), context.Caller.SiteId, context.Caller.UserId, token));

    internal static AssistantToolOutcome Convert(AssistantToolResult result) => new(result.Status, result.Summary, result.Evidence,
        result.Actions.Select(a => new AssistantUiAction(a.FeatureKey, a.Title, a.Operation, a.DraftId, a.DraftRevision, a.TargetId, a.Keyword)).ToArray());

    protected static string FeatureKey(JsonElement args)
    {
        // 模型偶爾把參數名寫成 key（和 task.explain 搞混），一併接受。
        var key = CokerAssistantToolbox.Text(args, "feature", 100) ?? CokerAssistantToolbox.Text(args, "key", 100);
        if (key == null || !Regex.IsMatch(key, @"\A[A-Za-z0-9_.-]{1,100}\z"))
            throw new AssistantToolException("請在 feature 參數填入「本站可用功能」清單中的功能 Key。");
        return key;
    }

    protected static string Query(JsonElement args, string name = "query", int max = 100) =>
        CokerAssistantToolbox.Text(args, name, max) ?? throw new AssistantToolException("請提供 " + name + " 參數。");
}

public sealed class ProductSearchTool(AssistantEngine engine) : EngineBackedTool(engine)
{
    public override string Title => "搜尋商品";
    public override IReadOnlyList<string> Covers => ["ProductList"];
    public override AssistantToolDefinition Definition { get; } = new("products.search",
        "依名稱搜尋本站商品，回傳最多 10 筆的 Id、名稱、型號與上架狀態；系統會自動附上每筆商品的開啟按鈕，以及在商品列表套用同一搜尋字的按鈕。query 請用最短的關鍵字（例如「汽油」而不是「汽油相關的商品」；品牌加品名找不到時改用其中一個詞再搜）。結果不含售價與庫存，要回答價格或庫存時接著用 products.get。",
        "{\"query\":\"商品名稱關鍵字\"}", AssistantToolKind.Read);
    protected override AssistantToolPlan Plan(JsonElement args) => new("query.products", "ProductList", Query(args));

    public override async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var outcome = await base.InvokeAsync(args, context, token);
        if (outcome.Status != "read" || outcome.Data == null) return outcome;
        // 由工具結果產生按鈕（不採用模型提供的網址）：在商品列表套用搜尋字＋逐筆開啟商品編輯。
        var keyword = Query(args);
        var rows = JsonSerializer.SerializeToElement(outcome.Data);
        var actions = new List<AssistantUiAction> { new("ProductList", "在商品列表顯示「" + keyword + "」的搜尋結果", "search", Keyword: keyword) };
        if (rows.ValueKind == JsonValueKind.Array)
            foreach (var row in rows.EnumerateArray())
                if (row.TryGetProperty("Id", out var id) && id.TryGetInt64(out var productId) && row.TryGetProperty("Title", out var title))
                    actions.Add(new("ProductList", title.GetString() ?? ("商品 " + productId), "edit", TargetId: productId));
        return outcome with { Actions = actions.Take(CokerAssistantToolbox.MaxActions).ToArray() };
    }
}

public sealed class ArticleSearchTool(AssistantEngine engine) : EngineBackedTool(engine)
{
    public override string Title => "搜尋文章";
    public override IReadOnlyList<string> Covers => ["Article"];
    public override AssistantToolDefinition Definition { get; } = new("articles.search",
        "依標題搜尋本站文章，回傳最多 10 筆的 Id、標題與顯示狀態。", "{\"query\":\"文章標題關鍵字\"}", AssistantToolKind.Read);
    protected override AssistantToolPlan Plan(JsonElement args) => new("query.articles", "Article", Query(args));
}

public sealed class UrlResolveTool(AssistantEngine engine) : EngineBackedTool(engine)
{
    public override string Title => "辨識前台網址"; // 通用工具：辨識網址屬於哪個商品／文章／頁面
    public override AssistantToolDefinition Definition { get; } = new("url.resolve",
        "使用者提供本站前台網址時，查出它是哪個商品／文章／頁面、在後台哪個功能修改，以及搜尋描述（SEO）取自哪個欄位。url 必須原樣取自使用者訊息。",
        "{\"url\":\"https://網域/站台代碼/search/product/123\"}", AssistantToolKind.Read);
    protected override AssistantToolPlan Plan(JsonElement args) => new("url.resolve", null, Query(args, "url", AssistantEngine.MaxUrlQueryLength));
}

public sealed class CartDiagnoseTool(AssistantEngine engine) : EngineBackedTool(engine)
{
    public override string Title => "診斷購物車顯示";
    public override IReadOnlyList<string> Covers => ["cart.visibility"];
    public override AssistantToolDefinition Definition { get; } = new("cart.diagnose",
        "檢查本站購物車不顯示或無法購物的常見原因（網站版本、購物車頁面、販售設定）。", "{}", AssistantToolKind.Read);
    protected override AssistantToolPlan Plan(JsonElement args) => new("diagnose.cart", null, null);
}

public sealed class FeatureExplainTool(AssistantEngine engine, IServiceProvider services) : EngineBackedTool(engine)
{
    private static string Normalize(string key) => Regex.Replace(key.ToLowerInvariant(), "[^a-z0-9]", "");

    /// <summary>
    /// 模型常把 Key 寫錯格式（大小寫、把任務 Key promo.create 寫成 PromoCreate）。依 Key 的字面結構對應，不看使用者用字：
    /// 對到功能就用該功能；對到常見任務就改查該任務的第一個功能，並告訴模型任務 Key。
    /// </summary>
    private static (string Key, string? Note) Resolve(string key)
    {
        if (SystemAiKnowledge.Features.Any(f => f.Key == key)) return (key, null);
        var normalized = Normalize(key);
        var feature = SystemAiKnowledge.Features.FirstOrDefault(f => Normalize(f.Key) == normalized);
        if (feature != null) return (feature.Key, null);
        var task = SystemAiIndex.Tasks.FirstOrDefault(t => Normalize(t.Key) == normalized);
        if (task != null && task.Features.Count > 0)
            return (task.Features[0], "「" + key + "」是常見任務 " + task.Key + "（" + task.Name + "）不是功能 Key，已改查這個任務的主要功能 " + task.Features[0] +
                "；任務步驟可用 task.explain {\"key\":\"" + task.Key + "\"} 取得。");
        return (key, null);
    }

    public override async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var (key, note) = Resolve(FeatureKey(args));
        using var fixedArgs = JsonDocument.Parse(JsonSerializer.Serialize(new { feature = key }));
        var outcome = await base.InvokeAsync(fixedArgs.RootElement, context, token);
        if (note != null) outcome = outcome with { Summary = note + " " + outcome.Summary };
        else if (outcome.Status == "unknown-target")
            outcome = outcome with { Summary = outcome.Summary + " feature 要填主題索引、knowledge.browse 或 features.search 回傳的功能 Key（例如 MarketingSettings），任務 Key 請改用 task.explain。" };
        return OperateHint.Append(outcome, services, key);
    }

    public override string Title => "說明功能操作方式"; // 通用工具
    public override AssistantToolDefinition Definition { get; } = new("feature.explain",
        "取得某個後台功能的完整說明：用途、資料關聯、設定項目、主要操作、前台影響、相關常見任務與操作流程。feature 填主題索引中的功能 Key；問題涉及多個功能時可分別查詢。回答「怎麼操作」「在哪裡設定」之前先查。", "{\"feature\":\"ProductList\"}", AssistantToolKind.Read);
    protected override AssistantToolPlan Plan(JsonElement args) => new("knowledge.lookup", FeatureKey(args), null);
}

public sealed class FeatureNavigateTool(AssistantEngine engine, IServiceProvider services) : EngineBackedTool(engine)
{
    public override async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token) =>
        OperateHint.Append(await base.InvokeAsync(args, context, token), services, FeatureKey(args));

    public override string Title => "提供功能前往按鈕"; // 通用工具
    public override AssistantToolDefinition Definition { get; } = new("feature.navigate",
        "提供某個後台功能的前往按鈕。小助手做不到的操作，用這個讓使用者自行前往。", "{\"feature\":\"Tag\"}", AssistantToolKind.Read);
    protected override AssistantToolPlan Plan(JsonElement args) => new("navigate.feature", FeatureKey(args), null);
}

/// <summary>
/// 說明／前往某功能時，若小助手有能代為修改該功能的提案工具，就在結果裡寫明，
/// 避免模型在使用者要求「幫我設定」時只給前往按鈕。依工具登錄的 Covers 與 Kind 判斷，不比對使用者的用字。
/// </summary>
internal static class OperateHint
{
    public static AssistantToolOutcome Append(AssistantToolOutcome outcome, IServiceProvider services, string feature)
    {
        if (outcome.Status is not ("navigation-ready" or "read" or "reference" or "overview-only")) return outcome;
        // 執行當下才取工具清單（同一個 scope），避免工具在建構時互相依賴。
        var related = services.GetServices<ICokerAssistantTool>().Where(t => t.Covers.Contains(feature, StringComparer.OrdinalIgnoreCase)).ToList();
        var propose = related.Where(t => t.Definition.Kind == AssistantToolKind.Propose).ToList();
        // 沒有提案工具時也講清楚，避免模型或驗證員以為「應該產生確認卡」。
        if (propose.Count == 0)
            return outcome with { Summary = outcome.Summary + " 補充：小助手沒有替使用者修改這個功能的工具（使用者自己可以在該頁操作）；說明在哪裡設定、怎麼做並附前往按鈕，就是完整的回答，不需要也不能產生確認卡。" };
        var names = string.Join("、", related.Select(t => t.Definition.Name + "（" + t.Title + "）").Distinct());
        return outcome with
        {
            Summary = outcome.Summary + " 補充：小助手可以代為修改這個功能，可用工具：" + names +
                "。只有使用者明確要你代為設定、修改或新增時，才用這些工具產生確認卡，不能只給按鈕；使用者只是問在哪裡設定或怎麼做，照說明回答並附按鈕即可，可順便說可以幫他改，不要自行提案。"
        };
    }
}

/// <summary>交給既有的「依圖片與對話建立商品」流程，本次回覆由該流程產生。</summary>
public sealed class ProductDraftTool(AssistantEngine engine) : EngineBackedTool(engine)
{
    public override string Title => "依圖片與對話建立商品";
    public override IReadOnlyList<string> Covers => ["ProductList"];
    public override AssistantToolDefinition Definition { get; } = new("product.draft",
        "使用者要新增商品、附上商品圖片要建立商品資料、補充或確認上一份商品草稿時使用；後續由商品建立流程接手。", "{}", AssistantToolKind.Handoff);
    protected override AssistantToolPlan Plan(JsonElement args) => new("product.draft", "ProductList", null);
    public override async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var outcome = await base.InvokeAsync(args, context, token);
        // 可以建立時才結束迴圈交給商品流程；沒有新增權等受阻情況交回模型向使用者說明。
        return outcome.Status == "draft-collecting" ? outcome with { EndsTurn = true } : outcome;
    }
}
