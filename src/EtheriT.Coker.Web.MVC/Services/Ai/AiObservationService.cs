using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AiObservedMemory(string Name, string Scope, string Source, string Priority, string Summary,
    string Status, long Version, DateTime UpdatedAtUtc)
{
    public string Details { get; init; } = "";
}
public sealed record AiObservedRun(string Provider, string Model, int Status, long DurationMs,
    long StyleVersion, string Tone, string Detail, DateTime UpdatedAtUtc)
{
    public string EngineTool { get; init; } = "舊紀錄（未記錄工具）";
    public string EngineResult { get; init; } = "—";
    public string EngineVersion { get; init; } = "—";
    public string KnowledgeVersion { get; init; } = "舊紀錄（未記錄系統知識）";
    public string CurrentFeature { get; init; } = "未確認目前操作頁面";
}
public sealed record AiObservationPage<T>(IReadOnlyList<T> Items, int Page, int Total, int PageSize = 25);
public sealed record AssistantRunMetadata(string Provider, string Model, int Status, long DurationMs,
    long StyleVersion, string Tone, string Detail, string? KnowledgeVersion = null, string? CurrentFeature = null, string? EngineVersion = null, string? Tool = null, string? ToolStatus = null);
public sealed record AiShopProfile(string Title, string Organization, string Locale, string? Description);

// Read projections intentionally never return Payload, source code, message text or credentials.
public sealed class AiObservationService(CokerDbContext db, Microsoft.Extensions.Options.IOptions<AssistantChatRetentionOptions>? retention = null)
{
    public Task<AiShopProfile?> Profile(long site, CancellationToken token) => db.Websites.AsNoTracking()
        .Where(w => site > 0 && w.Id == site && !w.IsDeleted)
        .Select(w => new AiShopProfile(w.Title, w.OrgName, w.Locale, w.Description)).SingleOrDefaultAsync(token);

    private IQueryable<AiMemoryEntry> Visible(long site, long person) => db.AiMemoryEntries.AsNoTracking()
        .Where(e => site > 0 && person > 0 &&
            (e.WebsiteId == site && (e.ScopeKind == 1 && e.UserId == null || e.ScopeKind == 2 && e.UserId == person) ||
             e.ScopeKind == 0 && e.WebsiteId == null && e.UserId == null && e.Feature == "canvas" && e.Category == "source"));

    public async Task<AiObservationPage<AiObservedMemory>> Memories(long site, long person, int page, CancellationToken token, string kind = "all")
    {
        page = Math.Clamp(page, 1, 10000);
        var query = Visible(site, person).Where(e => e.Category != "execution-log");
        if (kind == "preferences") query = query.Where(e => e.Category != "source");
        else if (kind == "knowledge") query = query.Where(e => e.Category == "source");
        else if (kind == "site") query = query.Where(e => e.ScopeKind == 1 && e.Feature == "assistant" && e.Category == "conversation-style");
        else if (kind == "person") query = query.Where(e => e.ScopeKind == 2 && e.Feature == "assistant" && e.Category == "personal-style");
        var total = await query.CountAsync(token);
        var rows = await query.OrderByDescending(e => e.UpdatedAtUtc).ThenByDescending(e => e.Id)
            .Skip((page - 1) * 25).Take(25).ToListAsync(token);
        return new(rows.Select(ProjectMemory).ToArray(), page, total);
    }

    public async Task<AiObservationPage<AiObservedRun>> Runs(long site, long person, int page, CancellationToken token)
    {
        page = Math.Clamp(page, 1, 10000);
        var cutoff = DateTime.UtcNow.AddDays(-Math.Clamp(retention?.Value.ExecutionDays ?? 30, 1, 3650));
        // Execution observations are personal. Management view permission does not expose other operators' history.
        var query = Visible(site, person).Where(e => e.ScopeKind == 2 && e.UserId == person &&
            e.Feature == "assistant" && e.Category == "execution-log" && e.UpdatedAtUtc > cutoff);
        var total = await query.CountAsync(token);
        var rows = await query.OrderByDescending(e => e.UpdatedAtUtc).ThenByDescending(e => e.Id)
            .Skip((page - 1) * 25).Take(25).ToListAsync(token);
        var projected = rows.Select(e => ProjectRun(e)).ToArray();
        return new(projected, page, total);
    }

    internal static AiObservedMemory ProjectMemory(AiMemoryEntry entry)
    {
        var scope = entry.ScopeKind == 0 ? "系統共用（元件知識）" : entry.ScopeKind == 1 ? "本站共用" : "僅限本人";
        AiObservedMemory Item(string name, string source, string priority, string summary, string status) =>
            new(name, scope, source, priority, summary, status, entry.Version, entry.UpdatedAtUtc);
        try
        {
            if (entry.Feature == "assistant" && entry.Category == "conversation-style")
            {
                var style = AssistantConversationStyle.Read(new(entry.Payload, entry.ConcurrencyToken, entry.Version));
                return Item("助理聊天偏好", "管理者明確設定", "站台預設；本次表達要求優先",
                    $"助理{(style.Enabled ? "啟用" : "停用")}；{ToneName(style.Tone)}；{DetailName(style.Detail)}", "已設定");
            }
            using var document = JsonDocument.Parse(entry.Payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
            if (entry.Feature == "assistant" && entry.Category == "personal-style")
            {
                var preference = AssistantPreference.Read(new(entry.Payload, entry.ConcurrencyToken, entry.Version));
                return Item("我的聊天偏好", "本人明確設定", "本次要求優先；其後採用個人偏好",
                    $"{ToneName(preference.Tone)}；{DetailName(preference.Detail)}", "已設定");
            }
            if (entry.Category == "reply-locale" && root.TryGetProperty("Locale", out var locale) &&
                locale.ValueKind == JsonValueKind.String && System.Text.RegularExpressions.Regex.IsMatch(locale.GetString() ?? "", @"\A[a-zA-Z]{2,8}(?:-[a-zA-Z0-9]{1,8})*\z"))
                return Item("回覆語言偏好", "畫布對話語言記錄", "本次明確語言要求優先", locale.GetString()!, "已記錄；非品牌文案風格");
            if (entry.Category == "source")
            {
                if (!root.TryGetProperty("Classes", out var names) || names.ValueKind != JsonValueKind.Array ||
                    !root.TryGetProperty("Facts", out var values) || values.ValueKind != JsonValueKind.Array)
                    return Item("畫布元件來源分析", "系統資源分析", "操作能力參考；不作店家事實",
                        "已保存來源紀錄，尚無可顯示的分析摘要。", "待確認");
                var classes = names.GetArrayLength();
                var facts = values.GetArrayLength();
                var evidence = root.TryGetProperty("Evidence", out var ranges) && ranges.ValueKind == JsonValueKind.Array ? ranges.GetArrayLength() : 0;
                var samples = names.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                    .Select(x => x.GetString()!).Where(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"\A[a-zA-Z_][a-zA-Z0-9_-]{0,99}\z"))
                    .Take(12).ToArray();
                static string Fingerprint(string? value) => value != null && System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[a-fA-F0-9]{64}\z") ? value[..12] : "未記錄";
                return Item("畫布元件來源分析", "系統資源分析", "操作能力參考；不作店家事實",
                    facts == 0 ? $"已收集 {classes} 個樣式名稱；尚未整理出可引用的元件設定。" : $"已收集 {classes} 個樣式名稱、{facts} 項元件設定。",
                    facts == 0 ? "來源已索引；設定分析待補" : "已保存分析；尚未比對目前資源") with {
                        Details = $"用途：協助畫布理解既有元件，並非店家習慣。\n來源指紋：{Fingerprint(entry.SourceHash)}\n執行資源指紋：{Fingerprint(entry.RuntimeHash)}\n可引用來源片段：{evidence} 段\n樣式名稱節錄：{(samples.Length == 0 ? "未收集" : string.Join("、", samples))}\n沒有設定規則不等於整筆資料無用；此紀錄也不代表操作已驗證。"
                    };
            }
            return Item("其他記憶資料", "尚未分類", "尚未定義", "此類資料尚無安全的內容摘要。", "待確認");
        }
        catch (Exception ex) when (ex is JsonException or AiSettingsException or InvalidOperationException)
        { return Item("記憶資料", "無法解析", "不判定", "資料格式無法辨識，請由開發人員檢查。", "待檢查"); }
    }

    internal static AiObservedRun ProjectRun(AiMemoryEntry entry)
    {
        try
        {
            var value = JsonSerializer.Deserialize<AssistantRunMetadata>(entry.Payload);
            if (value != null && (value.Provider is "self" or "openai" or "claude" or "gemini") &&
                value.Model != null && value.Model.Length <= 150 &&
                System.Text.RegularExpressions.Regex.IsMatch(value.Model, @"\A[a-zA-Z0-9._:-]{0,150}\z") &&
                new AssistantConversationStyle(value.Tone, value.Detail).IsValid &&
                value.Status is >= 100 and <= 599 && value.DurationMs >= 0 && value.StyleVersion >= 0)
                return new(value.Provider, value.Model, value.Status, value.DurationMs, value.StyleVersion,
                    ToneName(value.Tone), DetailName(value.Detail), entry.UpdatedAtUtc) {
                        EngineTool = value.Tool switch { "none" => "一般對話", "knowledge.lookup" => "功能說明", "knowledge.gap" => "認知補查", "diagnose.cart" => "購物車診斷", "navigate.feature" => "功能導頁", "prepare.create" => "新增表單交接", "product.draft" => "商品建立協助", "query.products" => "商品查詢", "query.articles" => "文章查詢", "runtime:reply" => "一般對話（未使用工具）", string tool when tool.StartsWith("runtime:", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(tool, @"\Aruntime:[a-z0-9._>-]{1,192}\z") => "工具：" + tool[8..].Replace(">", " → "), _ => "舊紀錄（未記錄工具）" },
                        EngineResult = value.ToolStatus switch { "edition-unavailable" => "網站版本不適用", "feature-disabled" => "本站功能未開放", "view-denied" => "沒有檢視權", "not-indexed" => "能力尚未登錄", "definition-changed" => "能力定義已更新", "suspended" => "助理能力已停用", "experimental" => "助理能力實驗中", "source-missing" => "來源缺失", "invalid-dependency" => "依賴需修正", "unverified" => "認知未確認", "unknown-target" => "目標未辨識", "not-applicable" => "正常不適用", "retired" => "已下架", "restricted" or "unavailable" => "目前不可用", "condition-unmet" => "必要條件未滿足", "needs-front-check" => "需進一步前台檢查", "needs-review" or "unknown" => "待補認知", "read" => "已查詢", "navigation-ready" => "已提供入口", "form-ready" => "已提供新增表單入口", "draft-collecting" or "product-collecting" => "圖片與資料整理中", "product-ready" => "等待確認商品預覽", "product-partial" => "商品建立部分完成", "product-completed" => "商品建立完成", "product-cancelled" => "商品建立已取消", "overview-only" or "reference" => "已提供參考", "needs-input" => "待補查詢名稱", "no-tool" => "未執行工具", "proposed" => "已產生修改提案（待確認）", "no-change" => "不需修改", "unknown-tool" => "選了不可用的工具", "duplicate" => "重複呼叫工具", "error" => "工具執行失敗", _ => "—" },
                        EngineVersion = value.EngineVersion != null && System.Text.RegularExpressions.Regex.IsMatch(value.EngineVersion, @"\A[a-f0-9]{64}\z") ? value.EngineVersion[..12] : "—",
                        KnowledgeVersion = (value.KnowledgeVersion == SystemAiKnowledge.Version || value.KnowledgeVersion is "system-overview-v1" or "system-overview-v2" or "system-overview-v3") ? value.KnowledgeVersion : "舊紀錄（未記錄系統知識）",
                        CurrentFeature = SystemAiKnowledge.Features.FirstOrDefault(f => f.Key == value.CurrentFeature)?.Name ?? "未確認或尚無詳細概述的功能"
                    };
        }
        catch (JsonException) { }
        return new("無法辨識", "—", 0, 0, 0, "—", "—", entry.UpdatedAtUtc);
    }

    public static string ToneName(string tone) => tone switch { "inherit" => "沿用上層設定", "professional" => "專業正式", "direct" => "簡潔直接", _ => "親切自然" };
    public static string DetailName(string detail) => detail switch { "inherit" => "沿用上層設定", "brief" => "精簡", "detailed" => "詳細", _ => "適中" };

    public static async Task RecordRun(IAiMemoryStore memory, long site, long person, AssistantRunMetadata value, CancellationToken token)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N")))).ToLowerInvariant();
        var saved = await memory.WriteAsync(new(2, site, person, "assistant", "execution-log"), key,
            JsonSerializer.Serialize(value), null, person, token);
        if (!saved.Applied) throw new InvalidOperationException("Observation could not be recorded.");
    }
}
