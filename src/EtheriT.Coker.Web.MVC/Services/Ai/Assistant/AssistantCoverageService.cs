using EtheriT.Assistant.Core;
using EtheriT.Coker.Web.MVC.Diagnostics;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>小助手對某個功能的掌握程度，由「工具註冊表＋已維護的功能知識」推導，不由模型自行宣稱。</summary>
public enum AssistantCoverageLevel { Operate = 0, Read = 1, Explain = 2, NameOnly = 3 }

public sealed record AssistantCoverageTool(string Name, string Title, AssistantToolKind Kind, bool Available);

public sealed record AssistantCoverageFeature(string Key, string Name, string Group, AssistantCoverageLevel Level,
    IReadOnlyList<AssistantCoverageTool> Tools, AssistantCapability Definition, BackofficeWorkflow? Workflow, bool HasKnowledge);

public sealed record AssistantCoverageToolRow(string Name, string Title, string Description, AssistantToolKind Kind,
    IReadOnlyList<string> Features, bool RequiresUpdate, bool Available);

public sealed record AssistantCoverageReport(IReadOnlyList<AssistantCoverageFeature> Features,
    IReadOnlyList<AssistantCoverageToolRow> Tools, IReadOnlyList<AssistantCoverageTool> GeneralTools, string? UnavailableReason)
{
    public int Count(AssistantCoverageLevel level) => Features.Count(x => x.Level == level);

    public static string LevelTitle(AssistantCoverageLevel level) => level switch
    {
        AssistantCoverageLevel.Operate => "可代操作",
        AssistantCoverageLevel.Read => "可查詢資料",
        AssistantCoverageLevel.Explain => "可說明用途與操作",
        _ => "只認得名稱",
    };

    public static string LevelHint(AssistantCoverageLevel level) => level switch
    {
        AssistantCoverageLevel.Operate => "小助手能替你準備資料或修改，寫入前一定會出現確認卡片，由你按下確認才套用。",
        AssistantCoverageLevel.Read => "小助手能查出本站實際資料，並附上前往按鈕；還不能替你修改。",
        AssistantCoverageLevel.Explain => "小助手已有這個功能的說明或操作流程，可回答怎麼用，但不會查本站資料。",
        _ => "小助手只知道選單上有這個功能，能給前往按鈕，回答內容可能不完整，是下一步要補的對象。",
    };

    public static string LevelBadge(AssistantCoverageLevel level) => level switch
    {
        AssistantCoverageLevel.Operate => "kc-level kc-operate",
        AssistantCoverageLevel.Read => "kc-level kc-read",
        AssistantCoverageLevel.Explain => "kc-level kc-explain",
        _ => "kc-level kc-name",
    };

    public static string KindTitle(AssistantToolKind kind) => kind switch
    {
        AssistantToolKind.Read => "查詢",
        AssistantToolKind.Propose => "提出修改（需確認）",
        _ => "交給操作流程",
    };
}

public sealed class AssistantCoverageService(IEnumerable<ICokerAssistantTool> tools, CokerAssistantToolbox toolbox)
{
    public async Task<AssistantCoverageReport> Build(CancellationToken token)
    {
        var registered = tools.OrderBy(t => t.Definition.Name, StringComparer.Ordinal).ToArray();
        string? reason = null;
        HashSet<string> usable;
        try { usable = (await toolbox.ForCurrentUser(token, ignoreContext: true)).Select(t => t.Definition.Name).ToHashSet(StringComparer.Ordinal); }
        catch (AssistantHistoryException ex) { usable = []; reason = ex.Message; }

        var definitions = AssistantCapabilityCatalog.Build();
        var byKey = definitions.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First());
        var groups = definitions.Select(x => x.Parent).Where(x => x.Length > 0).ToHashSet(StringComparer.Ordinal);

        AssistantCoverageTool Info(ICokerAssistantTool t) => new(t.Definition.Name, t.Title, t.Definition.Kind, usable.Contains(t.Definition.Name));

        var features = new List<AssistantCoverageFeature>();
        foreach (var definition in byKey.Values)
        {
            // 只有子選單、沒有自己頁面的群組節點不列為功能。
            if (groups.Contains(definition.Key) && definition.Controller.Length == 0) continue;
            var covering = registered.Where(t => t.Covers.Contains(definition.Key)).Select(Info).ToArray();
            var workflow = BackofficeWorkflowCatalog.For(definition.Key);
            var knowledge = definition.Detailed || workflow?.Linked == true || SystemAiKnowledge.Features.Any(f => f.Key == definition.Key);
            var level = covering.Any(t => t.Kind is AssistantToolKind.Propose or AssistantToolKind.Handoff) ? AssistantCoverageLevel.Operate
                : covering.Any(t => t.Kind == AssistantToolKind.Read) ? AssistantCoverageLevel.Read
                : knowledge ? AssistantCoverageLevel.Explain : AssistantCoverageLevel.NameOnly;
            var group = definition.Parent.Length > 0 && byKey.TryGetValue(definition.Parent, out var parent) ? parent.Name : "其他";
            features.Add(new(definition.Key, definition.Name, group, level, covering, definition, workflow, knowledge));
        }

        var toolRows = registered.Select(t => new AssistantCoverageToolRow(t.Definition.Name, t.Title, t.Definition.Description, t.Definition.Kind,
            t.Covers.Select(k => byKey.TryGetValue(k, out var d) ? d.Name : k).ToArray(), t.RequiresUpdate, usable.Contains(t.Definition.Name))).ToArray();
        var general = registered.Where(t => t.Covers.Count == 0).Select(Info).ToArray();
        return new(features, toolRows, general, reason);
    }
}
