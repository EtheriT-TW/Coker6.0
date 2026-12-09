namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void WorkflowInventory()
    {
        using var stream = typeof(BackofficeSourceInventory).Assembly.GetManifestResourceStream("Coker.Diagnostics.BackofficeCases.json")!;
        using var catalog = System.Text.Json.JsonDocument.Parse(stream);
        var pages = catalog.RootElement.GetProperty("pages").EnumerateArray().ToArray();
        Require(BackofficeSourceInventory.InitializedPages >= pages.Length && pages.All(p => BackofficeWorkflowCatalog.For(p.GetProperty("id").GetString()!) != null),
            "Initialization must inventory every registered catalog page, not only a fixed set of examples.");
        foreach (var target in new[] { ("ContentManagement.Article", "Article/AddUp", "ArticleAppService.AddUp"),
            ("ContentManagement.Tag", "Tag/TagAddUp", "TagAppService.TagAddUp"),
            ("ContentManagement.Directory", "Directory/AddUp", "DirectoryAppService.AddUp") })
        {
            var workflow = BackofficeWorkflowCatalog.For(target.Item1) ?? throw new InvalidOperationException("Workflow missing.");
            Require(workflow.SourceCount > 2 && workflow.Linked &&
                workflow.Evidence.Any(x => x.Kind == "api-request" && x.Excerpt == target.Item2) &&
                workflow.Evidence.Any(x => x.Kind == "service-link" && x.Excerpt == target.Item3),
                "Creation request/service link missing for " + target.Item1 + ": sources=" + workflow.SourceCount + ", pending=" + workflow.MissingSources +
                ", API=" + workflow.Evidence.Any(x => x.Kind == "api-request" && x.Excerpt == target.Item2) +
                ", service=" + workflow.Evidence.Any(x => x.Kind == "service-link" && x.Excerpt == target.Item3));
            Require(workflow.Tests.Count > 0 && workflow.Limits.Count > 0, "Each workflow must expose test links and analysis boundaries.");
        }
        var controls = BackofficeSourceInventory.ExtractFields("<input placeholder=\"文章名稱\" required maxlength=\"123\"><textarea placeholder=\"目錄說明\" disabled required></textarea>");
        Require(controls.Any(x => x.Label == "文章名稱" && x.Required && x.MaxLength == 123) &&
            controls.Any(x => x.Label == "目錄說明" && x.Conditional), "Generic field extraction must preserve declaration limits and conditionality.");
        Require(BackofficeWorkflowCatalog.For("caller-selected-file") == null, "Caller names cannot become arbitrary source paths.");
    }

    private static void ProductWorkflow()
    {
        var workflow = BackofficeWorkflowCatalog.For("ProductList") ?? throw new InvalidOperationException("Product workflow missing.");
        Require(workflow is { Linked: true } && workflow.Fingerprint.Length == 64,
            "Packaged view/script/client/API/DTO/service must link the deployed product-create flow.");
        Require(workflow.Fields.Any(x => x.Label == "商品名稱" && x.Required && x.MaxLength == 150) &&
            workflow.Fields.Any(x => x.Label == "商品簡介" && x.Required && x.MaxLength == 3000),
            "Scan must read actual name/introduction requirements and length attributes, not only menu titles.");
        Require(workflow.ServerRules.Contains("商品名稱不可為空") && workflow.Tests.Any(x => x.Executor == "sandbox/product-core"),
            "The same evidence must link the actual service guard with an implemented product-create check.");
        Require(workflow.Fields.Any(x => x.Label == "規格類型" && x.Required && x.Conditional) &&
            workflow.Fields.Any(x => x.Label.StartsWith("價格（") && x.Conditional) &&
            workflow.Steps.Any(x => x.Contains("庫存警示")) &&
            workflow.ServerRules.Any(x => x.Contains("無須管理庫存")),
            "Actual product sources must distinguish template-only required fields, site-configured price requirements and the existing stock-save rule.");
        var templateFields = BackofficeWorkflowCatalog.AnalyzeProduct(new Dictionary<string, string> {
            ["view"] = "<input placeholder=\"一般欄位\" required><template><select aria-label=\"動態規格\" required></select></template>" }, []);
        Require(templateFields.Fields.Single(x => x.Label == "一般欄位").Conditional == false &&
            templateFields.Fields.Single(x => x.Label == "動態規格").Conditional && templateFields.ServerRules.Count == 0,
            "Template requirements cannot become unconditional fields or invented server rules when supporting sources are absent.");
        var broken = BackofficeWorkflowCatalog.AnalyzeProduct(new Dictionary<string, string> { ["view"] = "<textarea placeholder=\"商品名稱\" required maxlength=\"7\"></textarea>" }, []);
        Require(!broken.Linked && broken.Fields.Single().MaxLength == 7 && broken.Fingerprint != workflow.Fingerprint,
            "Missing or changed sources must generate new evidence and never preserve an old complete-flow claim.");
        Require(BackofficeWorkflowCatalog.For("unsupported-feature") == null &&
            workflow.Limits.Any(x => x.Contains("靜態")),
            "Unsupported workflows and static scan evidence must not masquerade as full runtime verification.");
    }
}
