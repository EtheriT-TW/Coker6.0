using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>Coker 後台工具：宣告需要哪個後台功能的檢視或修改權，由工具箱依目前帳號過濾。</summary>
public interface ICokerAssistantTool : IAssistantTool
{
    /// <summary>需要的後台功能 Key（JobMenu.PageName）。null 表示工具內部沿用既有引擎自行檢查。</summary>
    string? Feature { get; }
    bool RequiresUpdate { get; }
    /// <summary>此工具能查詢或操作哪些後台功能（系統認知頁依此判斷「可查詢／可代操作」）。預設等於 Feature。</summary>
    IReadOnlyList<string> Covers => Feature == null ? Array.Empty<string>() : new[] { Feature };
    /// <summary>系統認知頁顯示用的中文名稱。</summary>
    string Title { get; }
}

public sealed class CokerAssistantToolbox(IEnumerable<ICokerAssistantTool> tools, AssistantEngine engine, AssistantRequestContext request)
{
    /// <summary>
    /// 目前帳號可使用的工具。權限在每次工具執行與提案確認時還會再檢查一次。
    /// 情境工具（例如頁面編輯器工具）只在本次請求帶有對應情境時提供；ignoreContext 供系統認知頁列出帳號層級的可用性。
    /// </summary>
    public async Task<IReadOnlyList<IAssistantTool>> ForCurrentUser(CancellationToken token, bool ignoreContext = false)
    {
        var available = await engine.Available(token);
        return tools.Where(t => Allowed(t, available) && (ignoreContext || t is not IContextualAssistantTool c || c.Applicable(request)))
            .Cast<IAssistantTool>().ToArray();
    }

    internal static bool Allowed(ICokerAssistantTool tool, IReadOnlyList<JobMenu> available) =>
        tool.Feature == null || available.Any(j => j.PageName == tool.Feature && (!tool.RequiresUpdate || j.CanUpdate));

    /// <summary>執行前再確認一次權限（權限可能在對話中途被調整）。</summary>
    public static async Task Require(AssistantEngine engine, string feature, bool update, CancellationToken token)
    {
        var job = (await engine.Available(token)).SingleOrDefault(j => j.PageName == feature);
        if (job == null || (update && !job.CanUpdate))
            throw new AssistantToolException(update ? "目前帳號沒有這個功能的修改權，無法提出或套用修改。" : "目前帳號沒有這個功能的檢視權。");
    }

    public static AssistantEngineAction[] ToActions(IEnumerable<AssistantUiAction> actions) =>
        actions.Select(a => new AssistantEngineAction(a.Key, a.Title, a.Operation, a.ReferenceId, a.Revision, a.TargetId, a.Keyword))
            .Distinct().Take(MaxActions).ToArray(); // 相同按鈕（例如說明與導頁都附了「前往」）只顯示一次

    public const int MaxActions = 12;

    /// <summary>提案工具回傳給模型的回覆寫法：測試者反映說明流程的長文字看不懂，只要簡述修改並請使用者按確定。</summary>
    public const string ProposalReply = "回覆只要一兩句：簡單說要改什麼，再請使用者確認下方的修改，按「確定修改」才會生效。" +
        "不要解釋確認卡、勾選、尚未寫入或儲存的流程。";

    /// <summary>AI 執行紀錄用的工具軌跡，例如 runtime:tags.list>tags.proposeBrand。</summary>
    public static string Trace(IReadOnlyList<AssistantStep> steps)
    {
        var names = string.Join(">", steps.Select(s => Regex.IsMatch(s.Tool, @"\A[a-z0-9._-]{1,64}\z") ? s.Tool : "unknown"));
        var value = "runtime:" + (names.Length == 0 ? "reply" : names);
        return value.Length <= 200 ? value : value[..200];
    }

    internal static string? Text(JsonElement args, string name, int max)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString()!.Trim();
        if (text.Length == 0) return null;
        if (text.Length > max || text.Any(char.IsControl)) throw new AssistantToolException("參數 " + name + " 過長或含有不允許的字元。");
        return text;
    }

    internal static bool Flag(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    internal static int Number(JsonElement args, string name, int fallback, int min, int max) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n)
            ? Math.Clamp(n, min, max) : fallback;
}
