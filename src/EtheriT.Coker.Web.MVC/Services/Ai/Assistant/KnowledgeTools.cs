using System.Text.Json;
using EtheriT.Assistant.Core;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>在功能描述與常見任務中搜尋，給「不知道在哪個功能」的問題用。只讀取程式維護的說明，不讀本站資料。</summary>
public sealed class FeatureSearchTool(AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "搜尋功能說明"; // 通用工具
    public string? Feature => null;
    public bool RequiresUpdate => false;
    public const int MaxTerms = 5;
    public AssistantToolDefinition Definition { get; } = new("features.search",
        "在所有功能說明與常見任務的內文中搜尋（含各頁的設定項目名稱），回傳可能相關的功能 Key 或任務 Key 與片段。" +
        "從主題索引找不到使用者問的設定或按鈕時使用；terms 放 1～" + MaxTerms + " 個簡短詞（例如「了解更多」「按鈕」），不要放整句。找到後再用 feature.explain 取得完整說明。",
        "{\"terms\":[\"了解更多\",\"按鈕\"]}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("terms", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new AssistantToolException("terms 必須是 1 到 " + MaxTerms + " 個簡短詞的陣列。");
        var terms = list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())
            .Where(x => x.Length is > 0 and <= 30).Distinct().Take(MaxTerms).ToArray();
        if (terms.Length == 0) throw new AssistantToolException("terms 必須是 1 到 " + MaxTerms + " 個簡短詞的陣列。");
        var available = (await engine.Available(token))
            .Select(j => new AssistantFeatureAccess(j.PageName, j.Title, j.CanCreate, j.CanUpdate, j.CanRemove)).ToArray();
        var hits = SystemAiIndex.Search(terms, available);
        if (hits.Count == 0)
            return new("read", "功能說明與常見任務中都沒有找到相關內容。可換其他說法再搜尋一次；仍找不到才回答後台目前沒有這項功能，或說明尚未整理。",
                new { terms, hits });
        // 最相關的功能附上說明全文，避免模型只看到設定名稱就自己編區塊或欄位名稱。
        var top = hits[0].Kind == "feature" ? SystemAiKnowledge.Features.FirstOrDefault(f => f.Key == hits[0].Key) : null;
        return new("read", "找到 " + hits.Count + " 筆可能相關的功能或任務，請用 feature.explain 確認細節後再回答；頁面區塊與欄位名稱只能照說明寫。",
            new { terms, hits, topFeature = top == null ? null : new { top.Key, top.Name, 說明 = top.Purpose } });
    }
}

/// <summary>取得常見任務（跨功能的複合問題）的處理步驟與要先確認的事。</summary>
public sealed class TaskExplainTool(AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "說明常見任務的處理步驟"; // 通用工具
    public string? Feature => null;
    public bool RequiresUpdate => false;
    public AssistantToolDefinition Definition { get; } = new("task.explain",
        "取得功能索引中某個常見任務的處理步驟、涉及的功能與要先確認的事。key 填常見任務清單中的 Key。之後可用 feature.explain 查各功能細節。",
        "{\"key\":\"page.insertDirectory\"}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        var key = CokerAssistantToolbox.Text(args, "key", 60);
        var task = SystemAiIndex.Tasks.FirstOrDefault(t => t.Key == key)
            ?? throw new AssistantToolException("請在 key 填入常見任務清單中的 Key。");
        var available = (await engine.Available(token)).GroupBy(j => j.PageName).ToDictionary(g => g.Key, g => g.First().Title);
        var features = task.Features.Select(f => new { Key = f, 名稱 = available.GetValueOrDefault(f), 可用 = available.ContainsKey(f) }).ToArray();
        return new("read", "已取得常見任務說明；涉及的功能中，可用＝false 表示目前帳號或本站不能使用。",
            new { task.Key, task.Name, 步驟 = task.Steps, 要先確認 = task.Confirm, 涉及功能 = features });
    }
}

/// <summary>逐層瀏覽功能說明：展開 1～3 個主題，列出底下的功能與設定項目。</summary>
public sealed class KnowledgeBrowseTool(AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "瀏覽功能主題"; // 通用工具
    public string? Feature => null;
    public bool RequiresUpdate => false;
    public const int MaxTopics = 3;
    public AssistantToolDefinition Definition { get; } = new("knowledge.browse",
        "展開功能索引中的主題，列出主題底下目前可用的功能：每行「功能 Key｜名稱｜設定項目」。topics 填 1～" + MaxTopics + " 個主題名稱（照索引寫）；" +
        "不確定在哪個主題時可一次展開幾個比較。找到功能後用 feature.explain 取得完整說明。",
        "{\"topics\":[\"商品\",\"購物與結帳\"]}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("topics", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new AssistantToolException("topics 必須是 1 到 " + MaxTopics + " 個主題名稱的陣列。");
        var topics = list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())
            .Where(x => x.Length is > 0 and <= 30).Distinct().Take(MaxTopics).ToArray();
        if (topics.Length == 0) throw new AssistantToolException("topics 必須是 1 到 " + MaxTopics + " 個主題名稱的陣列。");
        var available = (await engine.Available(token))
            .Select(j => new AssistantFeatureAccess(j.PageName, j.Title, j.CanCreate, j.CanUpdate, j.CanRemove)).ToArray();
        var result = SystemAiIndex.Browse(topics, available);
        var unknown = topics.Where(t => !result.ContainsKey(t)).ToArray();
        return new("read", unknown.Length == 0 ? "已展開主題。" : "以下主題名稱不在索引中：" + string.Join("、", unknown) + "，請照索引的主題名稱重新展開。",
            new { topics = result, unknown });
    }
}
