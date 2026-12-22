using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Web.MVC.Startup;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AssistantCapability(string Key, string Name, string Parent, string Controller, string Action,
    string Purpose, string Relationship, bool Detailed, string Revision, string[] Dependencies, string[] TestExecutors, string[]? RelatedFeatures = null)
{
    [System.Text.Json.Serialization.JsonIgnore, Newtonsoft.Json.JsonIgnore]
    public string Fingerprint => AssistantCapabilityCatalog.Hash(JsonSerializer.Serialize(this with { }));
}

// Definitions are code-owned. Model output cannot register routes, tools or permissions.
public static class AssistantCapabilityCatalog
{
    public const string EngineVersion = "assistant-engine-v1";
    // Bump only when the corresponding data/operation contract changes, not on every compilation.
    public const string ProductContract = "product-read-create-handoff-v1";
    public const string ArticleContract = "article-name-read-v1";
    public const string CartContract = "cart-visibility-v1";
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> TestLinks = new(() =>
    {
        using var stream = typeof(AssistantCapabilityCatalog).Assembly.GetManifestResourceStream("Coker.Diagnostics.BackofficeCases.json");
        if (stream == null) return new Dictionary<string, string[]>();
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.GetProperty("pages").EnumerateArray().GroupBy(p =>
            p.GetProperty("controller").GetString() + "/" + p.GetProperty("action").GetString())
            .ToDictionary(g => g.Key, g => g.SelectMany(p => p.GetProperty("cases").EnumerateArray()
                .Where(c => c.TryGetProperty("executor", out var executor) && executor.ValueKind == JsonValueKind.String &&
                    EtheriT.Coker.Web.MVC.Diagnostics.BackofficeSandboxChecks.Supports(p.GetProperty("id").GetString()!, executor.GetString()))
                .Select(c => c.GetProperty("executor").GetString()!)).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    });
    private static string[] Related(string key) => key switch
    {
        "ProductList" => ["SpecSetting", "Directory", "FileManagement"], "SpecSetting" => ["ProductList"],
        "Article" => ["Directory", "FileManagement"], "Directory" => ["Article", "ProductList", "CustomPage"],
        "HeaderSettings" or "StoreSet" => ["cart.visibility"], _ => []
    };
    public static IReadOnlyList<AssistantCapability> Build()
    {
        var result = new List<AssistantCapability>();
        void Visit(IEnumerable<JobMenu> jobs, string parent)
        {
            foreach (var job in jobs)
            {
                var knowledge = SystemAiKnowledge.Features.SingleOrDefault(f => f.Key == job.PageName);
                result.Add(new(job.PageName, job.Title, parent, job.Controller ?? "", job.Action ?? "",
                    knowledge?.Purpose ?? "已辨識功能入口；詳細規則尚待整理。", knowledge?.Relationship ?? "不推測未確認的欄位與業務規則。",
                    false, "overview-v1:" + (job.PageName == "ProductList" ? ProductContract + ":" + EtheriT.Coker.Web.MVC.Diagnostics.BackofficeWorkflowCatalog.For("ProductList")!.Fingerprint + ":" : job.PageName == "Article" ? ArticleContract + ":" : "") + string.Join(",", Enum.GetValues<WebsiteLevelEnum>().Where(level => !NavigationProvider.GetDisabledPageNamesByWebsiteLevel(level).Contains(job.PageName)).Select(level => (int)level)), parent.Length == 0 ? [] : [parent], TestLinks.Value.GetValueOrDefault((job.Controller ?? "") + "/" + (job.Action ?? ""), []), Related(job.PageName)));
                if (job.jobItemModels != null) Visit(job.jobItemModels, job.PageName);
            }
        }
        Visit(NavigationProvider.CreateFeatureDefinitions(), "");
        Visit([NavigationProvider.CreateKnowledgeDefinition()], "AiManagement");
        Visit([NavigationProvider.CreateDiagnosticsDefinition()], "");
        result.Add(new("cart.visibility", "購物車顯示診斷", "", "", "",
            "檢查目前站台是否適用購物功能、是否有有效購物車頁面及販售設定。",
            "非購物版屬正常不適用；其餘診斷須有選單及商店設定檢視權。設定符合不代表前台瀏覽器已正常。",
            true, CartContract, ["StoreSet", "HeaderSettings"], ["sandbox/assistant-engine"]));
        return result;
    }
    public static string Version => Hash(JsonSerializer.Serialize(Build()));
    public static IReadOnlyList<JobMenu> Visible(IEnumerable<JobMenu> jobs)
    {
        var result = new List<JobMenu>();
        void Visit(IEnumerable<JobMenu> list, bool enabled)
        {
            foreach (var job in list)
            {
                if (!enabled || !job.Enable) continue;
                // 有子項目的節點本身也可能是頁面（例如行銷活動底下掛「商品加價購」權限）：有自己的頁面就要列入，再往下看子項目。
                if (job.IsView && job.CanVisble && !string.IsNullOrWhiteSpace(job.Controller) && !string.IsNullOrWhiteSpace(job.Action)) result.Add(job);
                if (job.jobItemModels is { Count: > 0 }) Visit(job.jobItemModels, true);
            }
        }
        Visit(jobs, true);
        return result;
    }
}
