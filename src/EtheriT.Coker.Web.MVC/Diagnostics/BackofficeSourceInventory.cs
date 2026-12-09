using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Coker.Web.MVC.Startup;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

// Deployment-owned source inventory, shared by every catalog page. No request/model can select a filesystem path.
public static class BackofficeSourceInventory
{
    private const string Prefix = "Coker.Workflow.Source.";
    private static readonly Lazy<Dictionary<string, string>> Resources = new(() => typeof(BackofficeSourceInventory).Assembly.GetManifestResourceNames()
        .Where(x => x.StartsWith(Prefix, StringComparison.Ordinal)).ToDictionary(x => Normalize(x[Prefix.Length..]), x => x, StringComparer.OrdinalIgnoreCase));
    private static readonly ConcurrentDictionary<string, string> Text = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lazy<IReadOnlyDictionary<string, BackofficeWorkflow>> Pages = new(Initialize);
    private static readonly Dictionary<string, string> Names = new();
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Routes = new(() => {
        var result = new Dictionary<string, string>();
        void Visit(IEnumerable<JobMenu> jobs) { foreach (var job in jobs) {
            if (!string.IsNullOrEmpty(job.Controller) && !string.IsNullOrEmpty(job.Action)) { result[job.PageName] = job.Controller + "." + job.Action; Names[job.PageName] = job.Title; }
            if (job.jobItemModels != null) Visit(job.jobItemModels);
        } }
        Visit(NavigationProvider.CreateFeatureDefinitions()); Visit([NavigationProvider.CreateKnowledgeDefinition(), NavigationProvider.CreateDiagnosticsDefinition()]);
        return result;
    });
    private static string Normalize(string value) => value.Replace('\\', '/').Replace("../EtheriT.Coker.Application.Shared/", "Shared/").Replace("../EtheriT.Coker.Application/", "Application/");
    private static string? Read(string path)
    {
        path = Normalize(path);
        if (!Resources.Value.TryGetValue(path, out var resource)) return null;
        return Text.GetOrAdd(path, _ => {
            using var stream = typeof(BackofficeSourceInventory).Assembly.GetManifestResourceStream(resource);
            if (stream == null || stream.Length > 512000) return "";
            using var reader = new StreamReader(stream); return reader.ReadToEnd();
        });
    }
    private static readonly ConcurrentDictionary<string, BackofficeWorkflow> Supplemental = new();
    public static BackofficeWorkflow? For(string feature)
    {
        var route = Routes.Value.GetValueOrDefault(feature, feature);
        if (Pages.Value.TryGetValue(route, out var workflow)) return workflow;
        if (!Routes.Value.ContainsKey(feature)) return null;
        return Supplemental.GetOrAdd(route, id => {
            var segments = id.Split('.', 2);
            return Analyze(JsonSerializer.SerializeToElement(new { id, title = feature, controller = segments[0], action = segments[1],
                sources = new[] { "Controllers/" + segments[0] + "Controller.cs" }, cases = Array.Empty<object>() }));
        });
    }
    public static int InitializedPages => Pages.Value.Count;
    private static IReadOnlyDictionary<string, BackofficeWorkflow> Initialize()
    {
        using var stream = typeof(BackofficeSourceInventory).Assembly.GetManifestResourceStream("Coker.Diagnostics.BackofficeCases.json");
        if (stream == null) return new Dictionary<string, BackofficeWorkflow>();
        using var json = JsonDocument.Parse(stream);
        var result = new Dictionary<string, BackofficeWorkflow>();
        foreach (var page in json.RootElement.GetProperty("pages").EnumerateArray()) {
            var id = page.GetProperty("id").GetString()!;
            result[id] = Analyze(page);
        }
        foreach (var route in Routes.Value) if (!result.ContainsKey(route.Value)) {
            var segments = route.Value.Split('.', 2);
            result[route.Value] = Analyze(JsonSerializer.SerializeToElement(new { id = route.Value, title = Names.GetValueOrDefault(route.Key, route.Key),
                controller = segments[0], action = segments[1], sources = new[] { "Controllers/" + segments[0] + "Controller.cs" }, cases = Array.Empty<object>() }));
        }
        return result;
    }
    private static BackofficeWorkflow Analyze(JsonElement page)
    {
        var id = page.GetProperty("id").GetString()!; var title = page.GetProperty("title").GetString()!;
        var controller = page.GetProperty("controller").GetString()!; var action = page.GetProperty("action").GetString()!;
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var queue = new LinkedList<string>(); var missing = new HashSet<string>();
        int Rank(string path) => path.StartsWith("Shared/") ? 5 : path.StartsWith("Application/") ? 4 :
            path.StartsWith("Controllers/api/") ? 3 : path.StartsWith("wwwroot/js/CokerCore/") ? 2 : path.StartsWith("wwwroot/js/") ? 1 : 0;
        void Queue(string path, bool priority = false)
        {
            path = Normalize(path);
            if (sources.ContainsKey(path) || queue.Contains(path)) return;
            // Discover UI/client request links before DTO fan-out consumes the per-page budget.
            var rank = Rank(path); var next = queue.First;
            while (next != null && (Rank(next.Value) < rank || !priority && Rank(next.Value) == rank)) next = next.Next;
            if (next == null) queue.AddLast(path); else queue.AddBefore(next, path);
        }
        foreach (var item in page.GetProperty("sources").EnumerateArray()) {
            var path = item.GetString()!;
            if (path.EndsWith(".cshtml") || path.StartsWith("Controllers/") || path.StartsWith("wwwroot/js/") && !path.EndsWith(".min.js") || path.StartsWith("../EtheriT.Coker.Application")) Queue(path);
        }
        // Convention discovers missing script links without requiring maintainers to enter JS/API relationships.
        foreach (var path in new[] { $"Views/{controller}/{action}.cshtml", $"wwwroot/js/{controller}/{action}.js" }) if (Resources.Value.ContainsKey(path)) Queue(path);
        var endpoints = new HashSet<string>(); var calls = new List<(string Type, string Method)>();
        while (queue.Count > 0 && sources.Count < 48) {
            var path = queue.First!.Value; queue.RemoveFirst(); var text = Read(path);
            if (string.IsNullOrEmpty(text)) { missing.Add(path); continue; }
            sources[path] = text;
            if (path.StartsWith("Views/")) {
                foreach (Match m in Regex.Matches(text, "(?:src=\"~?/|PartialAsync\\(\")(?<path>[^\"]+)", RegexOptions.IgnoreCase)) {
                    var link = m.Groups["path"].Value.Replace(".min.js", ".js");
                    if (link.StartsWith("js/")) Queue("wwwroot/" + link);
                    else if (!link.Contains('/') && !link.Contains('.')) {
                        var local = path[..(path.LastIndexOf('/') + 1)] + link + ".cshtml";
                        var shared = "Views/Shared/" + link + ".cshtml";
                        if (Resources.Value.ContainsKey(local)) Queue(local); else if (Resources.Value.ContainsKey(shared)) Queue(shared);
                    }
                }
            }
            if (path.StartsWith("wwwroot/js/")) {
                foreach (Match m in Regex.Matches(text, "(?:co|Coker)\\.(?<module>\\w+)\\.")) {
                    var link = "wwwroot/js/CokerCore/" + m.Groups["module"].Value + ".js";
                    if (Resources.Value.ContainsKey(link)) Queue(link);
                }
                foreach (Match m in Regex.Matches(text, "[\"']/api/(?<controller>[A-Za-z0-9_]+)/(?<action>[A-Za-z0-9_]+)")) {
                    var endpoint = m.Groups["controller"].Value + "/" + m.Groups["action"].Value;
                    endpoints.Add(endpoint); Queue("Controllers/api/" + m.Groups["controller"].Value + "Controller.cs", true);
                }
            }
            if (path.StartsWith("Controllers/api/")) {
                var services = Regex.Matches(text, "(?<type>I[A-Za-z0-9_]+(?:AppService|Service))\\s+(?<instance>[a-zA-Z_][a-zA-Z0-9_]*)")
                    .Cast<Match>().GroupBy(x => x.Groups["instance"].Value).ToDictionary(x => x.Key, x => x.First().Groups["type"].Value[1..]);
                foreach (Match m in Regex.Matches(text, "(?<instance>[a-zA-Z_][a-zA-Z0-9_]*)\\.(?<method>[A-Za-z0-9_]+)\\("))
                    if (services.TryGetValue(m.Groups["instance"].Value, out var type)) {
                        calls.Add((type, m.Groups["method"].Value));
                        foreach (var file in Resources.Value.Keys.Where(k => k.StartsWith("Application/") && k.EndsWith("/" + type + ".cs")).Take(2)) Queue(file, true);
                    }
            }
            if (path.StartsWith("Views/")) foreach (Match m in Regex.Matches(text, "[\"']/api/(?<controller>[A-Za-z0-9_]+)/(?<action>[A-Za-z0-9_]+)")) {
                endpoints.Add(m.Groups["controller"].Value + "/" + m.Groups["action"].Value);
                Queue("Controllers/api/" + m.Groups["controller"].Value + "Controller.cs", true);
            }
            if (path.EndsWith(".cs")) foreach (Match m in Regex.Matches(text, "\\b(?<dto>[A-Z][A-Za-z0-9_]*(?:Dto|Input|Request))\\b"))
                foreach (var file in Resources.Value.Keys.Where(k => k.StartsWith("Shared/") && k.EndsWith("/" + m.Groups["dto"].Value + ".cs")).Take(1)) Queue(file);
        }
        var forms = string.Join("\n", sources.Where(x => x.Key.StartsWith("Views/")).Select(x => x.Value));
        var scripts = string.Join("\n", sources.Where(x => x.Key.StartsWith("wwwroot/js/")).Select(x => x.Value));
        var servicesText = string.Join("\n", sources.Where(x => x.Key.StartsWith("Application/")).Select(x => x.Value));
        var fields = ExtractFields(forms); var rules = new HashSet<string>();
        var operations = new List<string>();
        if (endpoints.Any(x => Regex.IsMatch(x[(x.IndexOf('/') + 1)..], "AddUp|Add|Create|New|Save|Update|Edit", RegexOptions.IgnoreCase))) operations.Add("新增或修改");
        if (endpoints.Any(x => Regex.IsMatch(x, "Delete|Remove", RegexOptions.IgnoreCase))) operations.Add("刪除");
        if (endpoints.Any(x => Regex.IsMatch(x, "Import|Upload", RegexOptions.IgnoreCase))) operations.Add("匯入或上傳");
        // These are conditional response messages, not an invented universal business rule.
        foreach (Match m in Regex.Matches(servicesText, "(?:Message|Error)\\s*=\\s*\"(?<message>[^\"\r\n]{1,100})\"")) {
            var message = m.Groups["message"].Value;
            if (Regex.IsMatch(message, "不可|不能|必填|不得|至少|最多|不存在|無法|不屬於")) rules.Add("條件不符時可能回覆：" + message);
        }
        var tests = page.GetProperty("cases").EnumerateArray().Where(c => c.TryGetProperty("executor", out _))
            .Select(c => new WorkflowTest(c.GetProperty("id").GetString()!, c.GetProperty("title").GetString()!, c.GetProperty("steps").GetString()!, c.GetProperty("expected").GetString()!, c.GetProperty("executor").GetString()!)).ToArray();
        var hasView = sources.Keys.Any(x => x.StartsWith("Views/")); var hasScript = sources.Keys.Any(x => x.StartsWith("wwwroot/js/"));
        var linked = hasView && hasScript && endpoints.Count > 0 && calls.Count > 0 && sources.Keys.Any(x => x.StartsWith("Application/"));
        var steps = new List<string>();
        if (hasView) steps.Add("開啟「" + title + "」，依畫面提供的欄位與操作進行設定。");
        if (scripts.Contains("checkValidity") || scripts.Contains("co.Form.init")) steps.Add("提交資料前，畫面會進行欄位有效性檢查；動態欄位仍需依啟用條件判斷。");
        if (endpoints.Count > 0) steps.Add("已從前端程式辨識後端請求入口；實際操作順序與分支需配合功能檢測確認。");
        if (operations.Count > 0) steps.Add("已從程式辨識的請求類型：" + string.Join("、", operations) + "；這不是操作測試通過的證明。");
        if (linked) steps.Add("已追蹤到後端服務與資料契約；下方限制為來源中可辨識的條件訊息，不代表所有規則已展開。");
        var hash = Services.Ai.AssistantCapabilityCatalog.Hash("generic-source-v1" + Read("Diagnostics/BackofficeSourceInventory.cs") + JsonSerializer.Serialize(sources.OrderBy(x => x.Key)) + JsonSerializer.Serialize(tests));
        var links = endpoints.Select(x => new WorkflowEvidence("api-request", 0, x)).Concat(calls.Distinct()
            .Where(x => sources.Any(s => s.Key.StartsWith("Application/") && s.Key.EndsWith("/" + x.Type + ".cs") && s.Value.Contains(x.Method + "(")))
            .Select(x => new WorkflowEvidence("service-link", 0, x.Type + "." + x.Method))).ToArray();
        return new(id, hash, linked, steps, fields, rules.Take(20).ToArray(), tests, links,
            ["自動來源盤點不代表瀏覽器、SQL或完整操作流程已驗證。",
             linked ? "已連結畫面、程式請求與服務；尚未證明每個操作分支都已覆蓋。" : "主要來源鏈結仍有缺口，不能據此判定功能不存在或可完整操作。",
             missing.Count > 0 || queue.Count > 0 ? "部分來源缺少、過大或超過分析上限，需繼續補追蹤。" : "動態產生的請求、共用服務內的其他分支及執行時設定仍可能影響結果。",
             "共用服務可能含多種操作；條件訊息尚未逐一定位到每個按鈕，不可視為所有操作的共同必填規則。",
             "缺少明確欄位標籤時會參考鄰近文字，欄位名稱與實際操作仍需畫面檢測確認。"])
            { SourceCount = sources.Count, MissingSources = missing.Count + queue.Count, PageTitle = title, PageId = id,
                DescriptionGaps = missing.Count + queue.Count > 0
                    ? ["部分操作來源尚未取得，需補查後才能說明其設定規則。", "動態設定與進階操作分支尚未逐一整理。"]
                    : ["動態設定與進階操作分支尚未逐一整理。"] };
    }
    internal static IReadOnlyList<WorkflowField> ExtractFields(string html)
    {
        var fields = new List<WorkflowField>();
        foreach (Match match in Regex.Matches(html, "<(?:input|textarea|select)\\b[^>]*>", RegexOptions.IgnoreCase)) {
            var tag = match.Value;
            string Attr(string key) => WebUtility.HtmlDecode(Regex.Match(tag, key + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase).Groups[1].Value);
            var label = Attr("placeholder"); if (!Regex.IsMatch(label, "[\\u4e00-\\u9fff]")) label = Attr("aria-label");
            if (!Regex.IsMatch(label, "[\\u4e00-\\u9fff]")) {
                var before = html[Math.Max(0, match.Index - 400)..match.Index];
                var labels = Regex.Matches(before, "<(?:label|span)[^>]*>(?<label>[^<]*[\\u4e00-\\u9fff][^<]*)</(?:label|span)>");
                if (labels.Count > 0) label = labels[^1].Groups["label"].Value.Trim();
            }
            var required = Regex.IsMatch(tag, "\\brequired\\b", RegexOptions.IgnoreCase);
            var max = int.TryParse(Attr("maxlength"), out var length) ? (int?)length : null;
            if (string.IsNullOrWhiteSpace(label) || !required && max == null) continue;
            fields.Add(new(label.Replace("輸入", ""), required, tag.Contains("@(") || Regex.IsMatch(tag, "\\bdisabled\\b", RegexOptions.IgnoreCase), max));
        }
        foreach (Match match in Regex.Matches(html, "AddFor\\([^)]*\\)\\s*\\.Caption\\(\"(?<label>[^\"]+)\"\\)")) {
            var label = match.Groups["label"].Value;
            if (Regex.IsMatch(label, "[\\u4e00-\\u9fff]")) fields.Add(new(label, false, true, null));
        }
        return fields.Distinct().Take(40).ToArray();
    }
}
