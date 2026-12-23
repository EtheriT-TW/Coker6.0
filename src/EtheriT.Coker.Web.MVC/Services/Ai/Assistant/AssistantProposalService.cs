using System.Text.Json;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application.Shared.Dto.enumType.Logistics;
using EtheriT.Coker.Application;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

public sealed record AssistantProposalItemView(long Id, string Title, string Before, string After, string Reason, string? Result);
public sealed record AssistantProposalView(Guid Id, Guid Revision, string Tool, string Title, string State, string StateText,
    DateTime CreatedAtUtc, DateTime ExpiresAtUtc, string UserMessage, IReadOnlyList<AssistantProposalItemView> Items, CanvasProposalView? Canvas = null);
/// <summary>瀏覽器套用畫布修改所需的內容（不含修改前原文，原文只留在操作紀錄）。</summary>
public sealed record CanvasProposalView(string CaptureId, string SelectedId, string? SelectedName, string Instruction, string Mode, string? Html,
    bool HtmlChanged, bool PreserveContent, IReadOnlyList<CanvasAiStyle> Styles, IReadOnlyList<CanvasAiRuntimeAssertion> RuntimeAssertions,
    IReadOnlyList<CanvasAiSettingsAction> SettingsActions, string Message)
{
    public string Operation { get; init; } = "replace";
    public string? Position { get; init; }
    public string? AnchorId { get; init; }
}
public sealed record AssistantProposalClient(string? Ip, string? Browser);

/// <summary>
/// 小助手修改提案：建立、讀取、確認與拒絕。確認時重新檢查站台、本人、權限與資料是否已被別人修改，
/// 寫入業務資料的同時在「操作紀錄」（AuditLogs）留下對話來由與工具過程。
/// </summary>
public sealed partial class AssistantProposalService(CokerDbContext db, LoginUserData user, AssistantEngine engine, ILogger<AssistantProposalService> logger,
    EtheriT.Coker.Application.Shared.Freight.IFreightAppService freightService, IServiceProvider services)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task<AssistantProposal> Create(AssistantToolContext context, string tool, string feature, string title, object items, CancellationToken token)
    {
        var caller = context.Caller;
        var row = new AssistantProposal
        {
            Id = Guid.NewGuid(), Revision = Guid.NewGuid(), WebsiteId = caller.SiteId, UserId = caller.UserId,
            ConversationId = caller.ConversationId, RequestId = caller.RequestId, Tool = tool, Feature = feature, State = "pending",
            Title = title.Length <= 200 ? title : title[..200],
            UserMessage = caller.UserMessage.Length <= 4000 ? caller.UserMessage : caller.UserMessage[..4000],
            Provider = context.Provider.Length <= 24 ? context.Provider : context.Provider[..24],
            Model = context.Model.Length <= 150 ? context.Model : context.Model[..150],
            ItemsJson = JsonSerializer.Serialize(items, Json),
            TraceJson = JsonSerializer.Serialize(context.PriorSteps, Json),
            CreatedAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.Add(Lifetime)
        };
        db.AssistantProposals.Add(row);
        await db.SaveChangesAsync(token);
        logger.LogInformation("Assistant proposal created. Proposal={Proposal} Tool={Tool} Site={Site} User={User} Conversation={Conversation} Request={Request} Items={Items}",
            row.Id, tool, row.WebsiteId, row.UserId, row.ConversationId, row.RequestId, row.ItemsJson.Length);
        return row;
    }

    private async Task<AssistantProposal> Load(Guid id, bool track, CancellationToken token)
    {
        var site = await user.GetWebsiteId(); var person = await user.GetUserId();
        var query = track ? db.AssistantProposals : db.AssistantProposals.AsNoTracking();
        // 只有提出需求的本人、在同一個站台才能看到與決定這份提案。
        return await query.SingleOrDefaultAsync(x => x.Id == id && x.WebsiteId == site && x.UserId == person, token)
            ?? throw new AssistantHistoryException(404, "找不到這份修改提案，或它不屬於目前站台與帳號。");
    }

    public async Task<AssistantProposalView> Get(Guid id, CancellationToken token) => View(await Load(id, false, token));

    /// <summary>批次測試產生的提案一律作廢（不套用、不留待確認卡），只限同站台、同一人、同一次請求。</summary>
    public async Task DiscardForRequest(long site, long person, Guid requestId, CancellationToken token)
    {
        var rows = await db.AssistantProposals.Where(x => x.WebsiteId == site && x.UserId == person && x.RequestId == requestId && x.State == "pending").ToListAsync(token);
        if (rows.Count == 0) return;
        foreach (var row in rows) { row.State = "rejected"; row.Revision = Guid.NewGuid(); }
        await db.SaveChangesAsync(token);
    }

    internal static string StateText(AssistantProposal row) => row.State switch
    {
        "pending" when row.ExpiresAtUtc <= DateTime.UtcNow => "已逾期，請重新請小助手產生",
        "pending" when row.Tool == CanvasEditTool.Action => "尚未套用",
        "pending" => "等待確認",
        "applied" when row.Tool == CanvasEditTool.Action => "已套用到畫面，記得儲存頁面",
        // 小助手新增的運費方案先停用：提醒管理者檢查後自行啟用。
        "applied" or "partial" when row.Tool == FreightProposalTool.Action && row.ItemsJson.Contains("\"create\"") =>
            (row.State == "applied" ? "已套用" : "部分套用") + "；新增的運費方案目前為停用，請到運費設定檢查後啟用",
        "failed" => "套用失敗，畫面未改變",
        "undone" => "已復原，畫面回到修改前",
        "applied" => "已套用",
        "partial" => "部分套用",
        "rejected" => "已取消，未修改資料",
        _ => row.State
    };

    internal static AssistantProposalView View(AssistantProposal row)
    {
        // 畫面修改的 ResultJson 是 {outcome, detail, atUtc}；只有資料型提案才是「每筆 Id → 結果」。
        var results = string.IsNullOrEmpty(row.ResultJson) || row.Tool == CanvasEditTool.Action ? new Dictionary<long, string>()
            : JsonSerializer.Deserialize<Dictionary<long, string>>(row.ResultJson, Json) ?? new();
        IReadOnlyList<AssistantProposalItemView> items = row.Tool switch
        {
            TagBrandProposalTool.Action => (JsonSerializer.Deserialize<TagBrandChange[]>(row.ItemsJson, Json) ?? [])
                .Select(c => new AssistantProposalItemView(c.TagId, c.Title, BrandText(c.BeforeIsBrand, c.BeforeBrandName, c.Title),
                    BrandText(c.AfterIsBrand, c.AfterBrandName, c.Title), c.Reason, results.GetValueOrDefault(c.TagId))).ToArray(),
            FreightProposalTool.Action => (JsonSerializer.Deserialize<FreightChange[]>(row.ItemsJson, Json) ?? [])
                .Select(c =>
                {
                    // 修改只顯示有變的部分（一句話看得懂）；新增顯示完整內容。
                    var (before, after) = c.Before == null ? ("（新方案）", FreightRules.Describe(c.After)) : FreightRules.Diff(c.Before, c.After);
                    return new AssistantProposalItemView(c.Id, c.Action == "create" ? "新增「" + c.After.Title + "」" : (c.Before ?? c.After).Title,
                        before, after, c.Reason, results.GetValueOrDefault(c.Id));
                }).ToArray(),
            DirectoryProposalTool.Action or MenuProposalTool.Action or MenuToArticlesTool.Action =>
                (JsonSerializer.Deserialize<SiteChange[]>(row.ItemsJson, Json) ?? [])
                .Select(c => new AssistantProposalItemView(c.Id, c.Label, c.Before, c.After, c.Reason, results.GetValueOrDefault(c.Id))).ToArray(),
            TagSetProposalTool.Action => (JsonSerializer.Deserialize<TagSetChange[]>(row.ItemsJson, Json) ?? [])
                .Select(c =>
                {
                    var (title, before, after) = TagSetProposalTool.Describe(c);
                    return new AssistantProposalItemView(c.Id, title, before, after, c.Reason, results.GetValueOrDefault(c.Id));
                }).ToArray(),
            StoreSetProposalTool.Action => (JsonSerializer.Deserialize<StoreSetChange[]>(row.ItemsJson, Json) ?? [])
                .Select(c => new AssistantProposalItemView(c.Id, c.Label, c.Before ?? "（空白）", (c.After ?? "（清除）") + (c.Note == null ? "" : "（" + c.Note + "）"), c.Reason,
                    results.GetValueOrDefault(c.Id))).ToArray(),
            _ => []
        };
        CanvasProposalView? canvas = null;
        if (row.Tool == CanvasEditTool.Action && JsonSerializer.Deserialize<CanvasProposalPayload>(row.ItemsJson, Json) is { } p)
            canvas = new(p.CaptureId, p.SelectedId, p.SelectedName, p.Instruction, p.Mode, p.Html, p.HtmlChanged, p.PreserveContent,
                p.Styles, p.RuntimeAssertions, p.SettingsActions, p.Message) { Operation = p.Operation, Position = p.Position, AnchorId = p.AnchorId };
        return new(row.Id, row.Revision, row.Tool, row.Title, row.State, StateText(row), row.CreatedAtUtc, row.ExpiresAtUtc, row.UserMessage, items, canvas);
    }

    /// <summary>
    /// 畫布修改由瀏覽器套用（存檔仍走頁面原本的儲存與權限），這裡記錄使用者的決定與結果：
    /// applied（已套用到畫面）、rejected（不套用）、failed（驗證未通過、已還原）、undone（套用後按復原）。
    /// </summary>
    public async Task<AssistantProposalView> ReportCanvas(Guid id, Guid revision, string outcome, string? detail,
        AssistantProposalClient client, CancellationToken token)
    {
        var row = await Load(id, true, token);
        if (row.Tool != CanvasEditTool.Action) throw new AssistantHistoryException(400, "這份提案不是畫面修改。");
        // 同一結果重送（例如網路重試、卡片重畫）直接回傳目前狀態，不視為衝突。
        if (row.State == outcome) return View(row);
        if (row.Revision != revision) throw new AssistantHistoryException(409, "提案狀態已更新，請重新開啟卡片。");
        var allowed = row.State switch
        {
            "pending" => outcome is "applied" or "rejected" or "failed",
            "applied" => outcome == "undone",
            // 復原後可以再套用（在不同版型之間比較）；再套用失敗也要記錄。
            "undone" => outcome is "applied" or "failed",
            _ => false
        };
        if (!allowed) throw new AssistantHistoryException(409, "這份提案目前的狀態是「" + StateText(row) + "」，不能再" + outcome switch
            { "applied" => "套用", "undone" => "復原", "rejected" => "取消", _ => "更新" } + "。");
        if (outcome == "applied" && row.ExpiresAtUtc <= DateTime.UtcNow) throw new AssistantHistoryException(410, "這份提案已逾期，請重新請小助手產生。");
        detail = Limit(detail?.Trim(), 500);
        var payload = JsonSerializer.Deserialize<CanvasProposalPayload>(row.ItemsJson, Json)!;
        row.State = outcome;
        row.ResultJson = JsonSerializer.Serialize(new { outcome, detail, atUtc = DateTime.UtcNow }, Json);
        row.DecidedByUserId = row.UserId; row.DecidedAtUtc = DateTime.UtcNow;
        db.Entry(row).Property(x => x.Revision).OriginalValue = revision;
        row.Revision = Guid.NewGuid();
        var account = await user.GetUser();
        db.AuditLogs.Add(new EtheriT.Coker.Core.Models.AuditLog
        {
            FK_WebsiteId = row.WebsiteId, UserId = row.UserId, ClientName = account?.UserName ?? "",
            ClientIpAddress = Limit(client.Ip, 64), BrowserInfo = Limit(client.Browser, 512),
            ExecutionTime = DateTime.Now, ServiceName = "AiAssistant", MethodName = row.Tool + "." + outcome,
            // 追蹤來由：哪段對話、使用者原話、模型、工具過程，以及畫面修改前後的內容。
            Parameters = JsonSerializer.Serialize(new
            {
                proposalId = row.Id, conversationId = row.ConversationId, requestId = row.RequestId,
                userMessage = row.UserMessage, provider = row.Provider, model = row.Model,
                proposedAtUtc = row.CreatedAtUtc, steps = JsonSerializer.Deserialize<JsonElement>(row.TraceJson),
                page = payload.Page, selectedId = payload.SelectedId, selectedName = payload.SelectedName,
                instruction = payload.Instruction, mode = payload.Mode, operation = payload.Operation,
                position = payload.Position, anchorId = payload.AnchorId, layout = payload.Layout,
                before = new { html = payload.BeforeHtml, css = payload.BeforeCss },
                after = new { html = payload.Html, payload.HtmlChanged, styles = payload.Styles }
            }, Json),
            ReturnValue = JsonSerializer.Serialize(new { state = row.State, detail }, Json)
        });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new AssistantHistoryException(409, "提案狀態已更新，請重新開啟卡片。"); }
        logger.LogInformation("Assistant canvas proposal {Outcome}. Proposal={Proposal} Site={Site} User={User} Page={Page} Conversation={Conversation}",
            outcome, row.Id, row.WebsiteId, row.UserId, payload.Page, row.ConversationId);
        return View(row);
    }

    private static string BrandText(bool isBrand, string? brandName, string title) =>
        isBrand ? "品牌：" + (brandName ?? title + "（使用標籤名稱）") : "不是品牌";

    public async Task<AssistantProposalView> Decide(Guid id, Guid revision, bool confirm, IReadOnlyCollection<long> selected,
        AssistantProposalClient client, CancellationToken token)
    {
        var row = await Load(id, true, token);
        if (row.Revision != revision) throw new AssistantHistoryException(409, "提案狀態已更新，請重新開啟確認卡。");
        if (row.State != "pending") throw new AssistantHistoryException(409, "這份提案已經處理過：" + StateText(row) + "。");
        if (row.ExpiresAtUtc <= DateTime.UtcNow) throw new AssistantHistoryException(410, "這份提案已逾期，請重新請小助手產生。");
        var site = row.WebsiteId; var person = row.UserId;
        var results = new Dictionary<long, string>();
        object auditItems;
        if (!confirm)
        {
            row.State = "rejected";
            auditItems = Array.Empty<object>();
        }
        else
        {
            // 權限可能在提案後被調整，套用前重新檢查。
            var job = (await engine.Available(token)).SingleOrDefault(j => j.PageName == row.Feature);
            if (job == null || !job.CanUpdate) throw new AssistantHistoryException(403, "目前帳號已沒有這個功能的修改權，未套用任何修改。");
            if (selected.Count == 0) throw new AssistantHistoryException(400, "請至少勾選一筆要套用的修改。");
            switch (row.Tool)
            {
                case TagBrandProposalTool.Action:
                    auditItems = await ApplyTagBrand(row, site, person, selected.ToHashSet(), results, token);
                    break;
                case DirectoryProposalTool.Action:
                case MenuProposalTool.Action:
                case MenuToArticlesTool.Action:
                    auditItems = await ApplySite(row, site, person, selected.ToHashSet(), results, token);
                    break;
                case TagSetProposalTool.Action:
                    auditItems = await ApplyTagSet(row, site, person, selected.ToHashSet(), results, token);
                    break;
                case StoreSetProposalTool.Action:
                    auditItems = await ApplyStoreSet(row, site, person, selected.ToHashSet(), results, token);
                    break;
                case FreightProposalTool.Action:
                    auditItems = await ApplyFreight(row, site, selected.ToHashSet(), results, token);
                    break;
                default:
                    throw new AssistantHistoryException(400, "這種提案目前不支援套用。");
            }
            var applied = results.Values.Count(v => v.StartsWith("已套用"));
            row.State = applied == 0 ? "rejected" : applied == selected.Count ? "applied" : "partial";
        }
        row.ResultJson = JsonSerializer.Serialize(results, Json);
        row.DecidedByUserId = person; row.DecidedAtUtc = DateTime.UtcNow;
        db.Entry(row).Property(x => x.Revision).OriginalValue = revision;
        row.Revision = Guid.NewGuid();

        var account = await user.GetUser();
        db.AuditLogs.Add(new EtheriT.Coker.Core.Models.AuditLog
        {
            FK_WebsiteId = site, UserId = person, ClientName = account?.UserName ?? "",
            ClientIpAddress = Limit(client.Ip, 64), BrowserInfo = Limit(client.Browser, 512),
            ExecutionTime = DateTime.Now, ServiceName = "AiAssistant", MethodName = row.Tool + (confirm ? ".confirm" : ".reject"),
            // 追蹤來由：哪段對話、使用者原話、模型、工具過程、每筆修改前後與結果。
            Parameters = JsonSerializer.Serialize(new
            {
                proposalId = row.Id, conversationId = row.ConversationId, requestId = row.RequestId,
                userMessage = row.UserMessage, provider = row.Provider, model = row.Model,
                proposedAtUtc = row.CreatedAtUtc, steps = JsonSerializer.Deserialize<JsonElement>(row.TraceJson),
                selected, items = auditItems
            }, Json),
            ReturnValue = JsonSerializer.Serialize(new { state = row.State, results }, Json)
        });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new AssistantHistoryException(409, "提案狀態已更新，請重新開啟確認卡。"); }
        logger.LogInformation("Assistant proposal decided. Proposal={Proposal} Tool={Tool} Site={Site} User={User} State={State}",
            row.Id, row.Tool, site, person, row.State);
        return View(row);
    }

    private async Task<object> ApplyTagBrand(AssistantProposal row, long site, long person, HashSet<long> selected,
        Dictionary<long, string> results, CancellationToken token)
    {
        var changes = JsonSerializer.Deserialize<TagBrandChange[]>(row.ItemsJson, Json) ?? [];
        if (selected.Any(id => changes.All(c => c.TagId != id))) throw new AssistantHistoryException(400, "勾選的項目不在這份提案中。");
        var ids = changes.Select(c => c.TagId).ToArray();
        var tags = await db.Tags.Where(t => t.FK_WebsiteId == site && ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, token);
        var audit = new List<object>();
        foreach (var change in changes)
        {
            string status;
            if (!selected.Contains(change.TagId)) status = "未勾選";
            else if (!tags.TryGetValue(change.TagId, out var tag) || tag.IsDeleted) status = "標籤已刪除，未修改";
            else if (tag.IsBrand != change.BeforeIsBrand || TagBrandProposalTool.NormalizeBrandName(tag.BrandName) != change.BeforeBrandName ||
                     tag.LastModificationTime != change.Snapshot)
                status = "提案後已被修改，未覆蓋";
            else
            {
                tag.IsBrand = change.AfterIsBrand;
                tag.BrandName = change.AfterBrandName;
                tag.LastModifierUserId = person;
                tag.LastModificationTime = DateTime.Now;
                status = "已套用";
            }
            results[change.TagId] = status;
            audit.Add(new { change.TagId, change.Title, before = new { isBrand = change.BeforeIsBrand, brandName = change.BeforeBrandName },
                after = new { isBrand = change.AfterIsBrand, brandName = change.AfterBrandName }, change.Reason, status });
        }
        return audit;
    }

    /// <summary>
    /// 標籤與標籤群組比照標籤設定頁（TagAppService）的寫法：新增前再檢查同名，改名前檢查是否已被別人改過；
    /// 新群組比照設定頁預設為顯示（標籤與群組要綁到商品、目錄才會在前台出現）。全部和稽核紀錄一起在最後儲存，新標籤透過導覽屬性接到新群組，不需要先存一次取 Id。
    /// </summary>
    private async Task<object> ApplyTagSet(AssistantProposal row, long site, long person, HashSet<long> selected,
        Dictionary<long, string> results, CancellationToken token)
    {
        var changes = JsonSerializer.Deserialize<TagSetChange[]>(row.ItemsJson, Json) ?? [];
        if (selected.Any(id => changes.All(c => c.Id != id))) throw new AssistantHistoryException(400, "勾選的項目不在這份提案中。");
        var tags = await db.Tags.Where(t => t.FK_WebsiteId == site && !t.IsDeleted).ToListAsync(token);
        var groupIds = changes.Where(c => c.Kind == "group" && c.TargetId != null).Select(c => c.TargetId!.Value).ToArray();
        var groups = await db.Tag_Groups.Where(g => g.FK_WebsiteId == site && groupIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, token);
        var links = await db.Tag_TagGroups.Where(m => groupIds.Contains(m.FK_TGId) && !m.IsDeleted).ToListAsync(token);
        var now = DateTime.Now;
        var audit = new List<object>();
        // 標籤先處理（Id 較小），群組才找得到同一份提案新增或改名後的標籤。
        foreach (var change in changes.OrderBy(c => c.Kind == "tag" ? 0 : 1).ThenBy(c => c.Id))
        {
            string status;
            if (!selected.Contains(change.Id)) status = "未勾選";
            else if (change.Kind == "tag" && change.Action == "create")
            {
                if (tags.Any(t => t.Title == change.Title)) status = "標籤名稱已存在，未新增";
                else
                {
                    var tag = new EtheriT.Coker.Core.Models.Tag { FK_WebsiteId = site, Title = change.Title, CreatorUserId = person };
                    db.Tags.Add(tag); tags.Add(tag);
                    status = "已套用";
                }
            }
            else if (change.Kind == "tag")
            {
                var tag = tags.FirstOrDefault(t => t.Id == change.TargetId);
                if (tag == null) status = "標籤已刪除，未修改";
                else if (tag.Title != change.BeforeTitle || tag.LastModificationTime != change.Snapshot) status = "提案後已被修改，未覆蓋";
                else if (tags.Any(t => t != tag && t.Title == change.Title)) status = "標籤名稱已存在，未修改";
                else
                {
                    tag.Title = change.Title; tag.LastModifierUserId = person; tag.LastModificationTime = now;
                    status = "已套用";
                }
            }
            else
            {
                EtheriT.Coker.Core.Models.Tag_Group? group;
                if (change.Action == "create")
                {
                    if (await db.Tag_Groups.AnyAsync(g => g.FK_WebsiteId == site && !g.IsDeleted && g.Title == change.Title, token))
                    {
                        results[change.Id] = "標籤群組名稱已存在，未新增";
                        audit.Add(new { change.Kind, change.Action, change.Title, change.Tags, change.Reason, status = results[change.Id] });
                        continue;
                    }
                    group = new EtheriT.Coker.Core.Models.Tag_Group
                    {
                        FK_WebsiteId = site, Title = change.Title, Disp_Opt = true, CreatorUserId = person,
                        Tag_TagGroups = new List<EtheriT.Coker.Core.Models.Tag_TagGroup>()
                    };
                    db.Tag_Groups.Add(group);
                }
                else if (!groups.TryGetValue(change.TargetId!.Value, out group) || group.IsDeleted)
                {
                    results[change.Id] = "標籤群組已刪除，未修改";
                    audit.Add(new { change.Kind, change.Action, change.TargetId, change.Title, change.Tags, change.Reason, status = results[change.Id] });
                    continue;
                }
                else if (group.Title != change.BeforeTitle || group.LastModificationTime != change.Snapshot)
                {
                    results[change.Id] = "提案後已被修改，未覆蓋";
                    audit.Add(new { change.Kind, change.Action, change.TargetId, change.Title, change.Tags, change.Reason, status = results[change.Id] });
                    continue;
                }
                else if (group.Title != change.Title)
                {
                    group.Title = change.Title; group.LastModifierUserId = person; group.LastModificationTime = now;
                }
                var missing = new List<string>();
                foreach (var name in change.Tags)
                {
                    var tag = tags.FirstOrDefault(t => t.Title == name);
                    if (tag == null) { missing.Add(name); continue; }
                    if (tag.Id > 0 && group.Id > 0 && links.Any(m => m.FK_TGId == group.Id && m.FK_TId == tag.Id)) continue;
                    var link = new EtheriT.Coker.Core.Models.Tag_TagGroup { Tag = tag, Tag_Group = group, CreatorUserId = person };
                    db.Tag_TagGroups.Add(link);
                    if (tag.Id > 0 && group.Id > 0) links.Add(new EtheriT.Coker.Core.Models.Tag_TagGroup { FK_TId = tag.Id, FK_TGId = group.Id });
                }
                status = missing.Count == 0 ? "已套用" : "已套用（找不到子標籤：" + string.Join("、", missing) + "，可能沒有勾選新增）";
            }
            results[change.Id] = status;
            audit.Add(new { change.Kind, change.Action, change.TargetId, change.BeforeTitle, change.Title, change.Tags, change.Reason, status });
        }
        return audit;
    }

    /// <summary>
    /// 運費方案沿用運費設定頁的儲存服務（FreightAppService.AddUp）：修改時先取回完整方案（指定商品、箱型運費保持不變，
    /// 付款方式限制不送出即不變動），只覆寫提案中的欄位。每筆各自儲存，失敗的那筆照實回報。
    /// </summary>
    private async Task<object> ApplyFreight(AssistantProposal row, long site, HashSet<long> selected,
        Dictionary<long, string> results, CancellationToken token)
    {
        var changes = JsonSerializer.Deserialize<FreightChange[]>(row.ItemsJson, Json) ?? [];
        if (selected.Any(id => changes.All(c => c.Id != id))) throw new AssistantHistoryException(400, "勾選的項目不在這份提案中。");
        var audit = new List<object>();
        foreach (var change in changes)
        {
            string status;
            var after = change.After;
            if (!selected.Contains(change.Id)) status = "未勾選";
            else if (change.Action == "update")
            {
                var current = await db.LogisticsSettings.AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == change.SettingId && s.FK_WebsiteId == site && !s.IsDeleted, token);
                if (current == null) status = "運費方案已刪除，未修改";
                else if (FreightRules.From(current) != change.Before || current.LastModificationTime != change.Snapshot) status = "提案後已被修改，未覆蓋";
                else
                {
                    var dto = await freightService.GetOne(current.Id);
                    if (dto == null) status = "讀取運費方案失敗，未修改";
                    else
                    {
                        dto.Title = after.Title; dto.FreightType = after.FreightType; dto.FreightStatusType = after.Status;
                        dto.Freight = after.Freight; dto.Low_Con = after.LowCon; dto.DiscountFreightType = after.DiscountType; dto.Dis_Freight = after.DiscountFreight;
                        dto.PaymentRestrictions = null;
                        var saved = await freightService.AddUp(dto);
                        status = saved.Success ? "已套用" : "儲存失敗：" + Limit(saved.Error ?? saved.Message, 200);
                    }
                }
            }
            else
            {
                var count = await db.LogisticsSettings.CountAsync(s => s.FK_WebsiteId == site && !s.IsDeleted, token);
                if (count >= FreightRules.MaxPlans) status = "已達 " + FreightRules.MaxPlans + " 組上限，未新增";
                else
                {
                    var name = after.LogisticsType.ToString();
                    var saved = await freightService.AddUp(new EtheriT.Coker.Application.Shared.Dto.Freight.FreightDto
                    {
                        Title = after.Title, LogisticsType = after.LogisticsType, FreightType = after.FreightType, FreightStatusType = after.Status,
                        PreserveType = name.Contains("冷凍") ? PreserveTypeEnum.冷凍 : name.Contains("冷藏") ? PreserveTypeEnum.冷藏 : PreserveTypeEnum.常溫,
                        Freight = after.Freight, Low_Con = after.LowCon, DiscountFreightType = after.DiscountType, Dis_Freight = after.DiscountFreight,
                        Set_Default = false, PaymentRestrictions = null
                    });
                    status = saved.Success ? "已套用" : "儲存失敗：" + Limit(saved.Error ?? saved.Message, 200);
                }
            }
            results[change.Id] = status;
            audit.Add(new { change.Action, change.SettingId, before = change.Before, after, change.Reason, status });
        }
        return audit;
    }

    private async Task<object> ApplyStoreSet(AssistantProposal row, long site, long person, HashSet<long> selected,
        Dictionary<long, string> results, CancellationToken token)
    {
        var changes = JsonSerializer.Deserialize<StoreSetChange[]>(row.ItemsJson, Json) ?? [];
        if (selected.Any(id => changes.All(c => c.Id != id))) throw new AssistantHistoryException(400, "勾選的項目不在這份提案中。");
        // 只允許目前仍開放代改的欄位（提案後若收回開放範圍，舊提案也不能套用）。
        var keys = changes.Select(c => c.Key).Where(StoreSetProposalTool.Editable.ContainsKey).ToArray();
        var details = await db.StoreSetDetail.Include(d => d.StoreSet)
            .Where(d => d.FK_WebsiteId == site && !d.IsDeleted && keys.Contains(d.StoreSet.key)).ToListAsync(token);
        var definitions = await db.StoreSet.Where(s => keys.Contains(s.key)).ToDictionaryAsync(s => s.key, token);
        var audit = new List<object>();
        foreach (var change in changes)
        {
            string status;
            var rows = details.Where(d => d.StoreSet.key == change.Key).ToList();
            var current = StoreSetProposalTool.Normalize(rows.FirstOrDefault()?.value);
            if (!selected.Contains(change.Id)) status = "未勾選";
            else if (!StoreSetProposalTool.Editable.ContainsKey(change.Key) || !definitions.TryGetValue(change.Key, out var definition))
                status = "這個設定目前不開放代改，未修改";
            else if (current != change.Before) status = "提案後已被修改，未覆蓋";
            else
            {
                // 與商店設定頁（StoreSetAppService.CreateOrUpdate）相同：有資料就更新 value，沒有就新增一筆本站的值。
                if (rows.Count == 0)
                    db.StoreSetDetail.Add(new EtheriT.Coker.Core.Models.StoreSetDetail
                    {
                        FK_WebsiteId = site, FK_StoreSetId = definition.Id, value = change.After ?? "",
                        CreatorUserId = person, CreationTime = DateTime.Now, IsDeleted = false
                    });
                foreach (var detail in rows)
                {
                    detail.value = change.After ?? "";
                    detail.LastModifierUserId = person;
                    detail.LastModificationTime = DateTime.Now;
                }
                status = "已套用";
            }
            results[change.Id] = status;
            audit.Add(new { change.Key, change.Label, before = change.Before, after = change.After, change.Reason, status });
        }
        return audit;
    }

    private static string Limit(string? value, int length) => value == null ? "" : value.Length <= length ? value : value[..length];
}
