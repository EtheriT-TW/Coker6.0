using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public sealed record WorkflowField(string Label, bool Required, bool Conditional, int? MaxLength);
public sealed record WorkflowTest(string Id, string Title, string Steps, string Expected, string Executor);
public sealed record WorkflowEvidence(string Kind, int Line, string Excerpt);
public sealed record BackofficeWorkflow(string Feature, string Fingerprint, bool Linked, IReadOnlyList<string> Steps,
    IReadOnlyList<WorkflowField> Fields, IReadOnlyList<string> ServerRules, IReadOnlyList<WorkflowTest> Tests,
    IReadOnlyList<WorkflowEvidence> Evidence, IReadOnlyList<string> Limits)
{
    public IReadOnlyList<string> DescriptionGaps { get; init; } = [];
    public int SourceCount { get; init; }
    public int MissingSources { get; init; }
    public string PageTitle { get; init; } = "商品新增";
    public string PageId { get; init; } = "ProductManagement.ProductList";
}

// Bounded, code-owned source adapters. Sources are packaged at build time, never caller-selected filesystem paths.
public static class BackofficeWorkflowCatalog
{
    private const string Prefix = "Coker.Workflow.Product.";
    private static readonly Lazy<BackofficeWorkflow> Product = new(() => AnalyzeProduct(ReadSources(), ReadTests()));
    public static BackofficeWorkflow? For(string feature) => feature is "ProductList" or "ProductManagement.ProductList" ? Product.Value : BackofficeSourceInventory.For(feature);
    internal static readonly string[] SourceNames = ["view", "script", "client", "api", "dto", "service", "analysis"];
    private static IReadOnlyDictionary<string, string> ReadSources()
    {
        var sources = new Dictionary<string, string>();
        foreach (var name in SourceNames)
        {
            using var stream = typeof(BackofficeWorkflowCatalog).Assembly.GetManifestResourceStream(Prefix + name);
            if (stream == null || stream.Length > 512000) continue;
            using var reader = new StreamReader(stream); sources[name] = reader.ReadToEnd();
        }
        return sources;
    }
    private static IReadOnlyList<WorkflowTest> ReadTests()
    {
        using var stream = typeof(BackofficeWorkflowCatalog).Assembly.GetManifestResourceStream("Coker.Diagnostics.BackofficeCases.json");
        if (stream == null) return [];
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.GetProperty("pages").EnumerateArray().Where(p => p.GetProperty("id").GetString() == "ProductManagement.ProductList")
            .SelectMany(p => p.GetProperty("cases").EnumerateArray()).Where(c => c.TryGetProperty("executor", out _))
            .Select(c => new WorkflowTest(c.GetProperty("id").GetString()!, c.GetProperty("title").GetString()!,
                c.GetProperty("steps").GetString()!, c.GetProperty("expected").GetString()!, c.GetProperty("executor").GetString()!))
            .Where(c => BackofficeSandboxChecks.Supports("ProductManagement.ProductList", c.Executor) || c.Executor.StartsWith("browser/"))
            .ToArray();
    }
    public static object? AiEvidence(string feature)
    {
        var workflow = For(feature);
        return workflow == null ? null : new {
            workflow.PageTitle, workflow.Fingerprint, workflow.Linked, workflow.SourceCount, workflow.MissingSources, workflow.Steps, workflow.DescriptionGaps, Fields = workflow.Fields.Take(20).ToArray(), ServerRules = workflow.ServerRules.Take(8).ToArray(), workflow.Limits,
            tests = workflow.Tests.OrderBy(x => x.Title.Contains("新增") || x.Title.Contains("增修") ? 0 : 1).Take(3)
                .Select(x => new { x.Title, x.Steps, x.Expected }).ToArray(),
            source = workflow.Evidence.Where(x => x.Kind is "dto" or "service").Take(3)
                .Select(x => new { x.Kind, x.Line, text = x.Excerpt.Length > 900 ? x.Excerpt[..900] : x.Excerpt }).ToArray(),
            hasRuntimeProof = false
        };
    }

    internal static BackofficeWorkflow AnalyzeProduct(IReadOnlyDictionary<string, string> sources, IReadOnlyList<WorkflowTest> tests)
    {
        string Get(string key) => sources.TryGetValue(key, out var text) ? text : "";
        var view = Get("view"); var js = Get("script"); var client = Get("client"); var api = Get("api"); var service = Get("service");
        var steps = new List<string>(); var rules = new List<string>(); var evidence = new List<WorkflowEvidence>();
        void AddEvidence(string kind, string anchor, int lines = 10)
        {
            var text = Get(kind); var index = text.IndexOf(anchor, StringComparison.Ordinal);
            if (index < 0) return;
            var line = text[..index].Count(c => c == '\n');
            var excerpt = string.Join("\n", text.Split('\n').Skip(line).Take(lines));
            evidence.Add(new(kind, line + 1, excerpt.Length > 2800 ? excerpt[..2800] : excerpt));
        }
        var open = js.Contains("function HashDataEdit()") && js.Contains("parseInt(hash) == 0") && js.Contains("FormDataClear();") && js.Contains("MoveToContent();");
        var send = js.Contains("co.Product.AddUp.Product({") && client.Contains("/api/Product/ProductAddUp") &&
            api.Contains("productAppService.ProductAddUp(dto)") && Get("dto").Contains("class ProdAddUpDto") && service.Contains("ProductAddUp(ProdAddUpDto dto)");
        if (open) steps.Add("從商品列表進入新增商品，系統清空表單、載入規格選項後開啟編輯畫面；此時尚未新增資料。");
        if (js.Contains("form.checkValidity()")) steps.Add("填寫商品資料與規格，送出時先檢查畫面欄位是否有效；動態欄位依目前設定決定。");
        if (send) steps.Add("確認送出後，系統把商品基本資料與規格庫存送至商品儲存服務。");
        if (js.Contains("Stocks: stock_addup_list") && new[] { "FK_S1id", "Price", "Stock", "Alert_Qty", "Min_Qty" }.All(key => js.Contains("obj[\"" + key + "\"]")))
            steps.Insert(Math.Min(2, steps.Count), "規格列會一併送出規格選項、價格、庫存、庫存警示與最低數量；規格資料與商品基本資料一併儲存，不需另行新增欄位。");
        if (view.Contains("Model.PriceOptional") && view.Contains("class=\"input_price"))
            steps.Insert(Math.Min(2, steps.Count), "價格是否必填依站台的價格選填設定；不能把所有站台一律視為必填或選填。");
        if (service.Contains("dto.Id == 0") && service.Contains("db.Prods.Add(p)") && service.Contains("FK_WebsiteId = WebsiteID"))
            steps.Add("新增資料由服務綁定目前站台及操作者，建立商品後再處理相關資料。");
        if (js.Contains("if (result.success)") && js.Contains("productMediaManager.getFiles()"))
            steps.Add("商品服務回覆成功後，頁面繼續處理圖片與檔案；商品與媒體是不同階段，不能只憑第一階段成功宣稱全部完成。");
        foreach (Match match in Regex.Matches(service, "if\\s*\\(string\\.IsNullOrWhiteSpace\\(dto\\.(?<field>\\w+)\\)\\)\\s*\\{\\s*output\\.Message\\s*=\\s*\"(?<message>[^\"]+)\"", RegexOptions.CultureInvariant))
            rules.Add(match.Groups["message"].Value);
        if (service.Contains("FK_WebsiteId == WebsiteID") && service.Contains("!e.IsDeleted")) rules.Add("編輯既有商品時，服務只接受目前站台且未刪除的商品。");
        if (service.Contains("Stock = noStockManagement.Value ? (int?) null : item.Stock"))
            rules.Add("啟用無須管理庫存時，服務將庫存存為未設定；否則使用送入的規格庫存值。");
        var fields = new List<WorkflowField>();
        foreach (Match match in Regex.Matches(view, "<(?:input|textarea|select)\\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = match.Value;
            string Attr(string name) { var found = Regex.Match(tag, name + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase); return found.Success ? WebUtility.HtmlDecode(found.Groups[1].Value) : ""; }
            var label = Attr("placeholder");
            if (!Regex.IsMatch(label, "[\\u4e00-\\u9fff]")) label = Attr("aria-label");
            if (!Regex.IsMatch(label, "[\\u4e00-\\u9fff]")) continue;
            label = label.Replace("輸入", "");
            var required = Regex.IsMatch(tag, "\\brequired\\b", RegexOptions.IgnoreCase);
            var max = int.TryParse(Attr("maxlength"), out var length) ? (int?)length : null;
            if (!required && max == null) continue;
            var inTemplate = view.LastIndexOf("<template", match.Index, StringComparison.OrdinalIgnoreCase) >
                view.LastIndexOf("</template", match.Index, StringComparison.OrdinalIgnoreCase);
            fields.Add(new(label, required, inTemplate || tag.Contains("@(") || Regex.IsMatch(tag, "\\bdisabled\\b", RegexOptions.IgnoreCase), max));
        }
        if (view.Contains("Model.PriceOptional") && view.Contains("class=\"input_price"))
            fields.Add(new("價格（是否必填依站台設定）", false, true, null));
        AddEvidence("script", "function HashDataEdit()", 43);
        AddEvidence("script", "function AddUp(success_text", 80);
        AddEvidence("script", "productMediaManager = new Coker.FileListManager", 30);
        AddEvidence("service", "Stock = noStockManagement.Value", 12);
        AddEvidence("script", "co.Product.AddUp.Product({", 25);
        AddEvidence("client", "url: ", 5);
        AddEvidence("api", "ProductAddUp(ProdAddUpDto", 6);
        AddEvidence("dto", "class ProdAddUpDto", 29);
        AddEvidence("service", "if (string.IsNullOrWhiteSpace(dto.Title))", 6);
        AddEvidence("service", "if (dto.Id == 0)", 14);
        var linked = SourceNames.All(sources.ContainsKey) && open && send && rules.Count > 0;
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("product-source-v2\n" +
            JsonSerializer.Serialize(sources.OrderBy(x => x.Key).Select(x => new { x.Key, x.Value })) + JsonSerializer.Serialize(tests)))).ToLowerInvariant();
        return new("ProductList", fingerprint, linked, steps, fields.Distinct().ToArray(), rules, tests, evidence,
            ["這是靜態原始碼分析，不代表已執行瀏覽器、SQL或商品操作。", "已擷取主要儲存路徑及來源中可辨識的規格／價格／庫存規則；未逐一展開所有動態選項、圖片數量／大小限制與其他服務的分支。未展開的細節不等於主要新增流程不存在，也不能推論沒有任何限制。",
             linked ? "已連結商品新增主要路徑；未聲稱全部業務分支已分析。" : "部分主要來源或呼叫鏈無法辨識，需更新分析器，不使用舊描述冒充完整流程。"] )
            { SourceCount = sources.Count, MissingSources = SourceNames.Count(x => !sources.ContainsKey(x)), PageTitle = "商品新增",
                DescriptionGaps = ["圖片數量與大小限制尚未追蹤到共用上傳驗證。", "動態規格選項與進階價格設定尚未逐一展開。"] };
    }
}
