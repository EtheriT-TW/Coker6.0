using System.Text.Json;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

public sealed class TagListTool(CokerDbContext db, AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "列出標籤與品牌設定";
    public const int PageSize = 50;
    public const int SampleProductCount = 3;
    public string? Feature => "Tag";
    public bool RequiresUpdate => false;
    public AssistantToolDefinition Definition { get; } = new("tags.list",
        "列出本站標籤：Id、名稱、是否為品牌、品牌正式名稱、關聯商品數，以及最多 " + SampleProductCount + " 個最新關聯商品名稱（sampleProducts，用來判斷標籤是品牌、系列還是分類）。可用 keyword 篩選名稱、brandOnly 只看品牌、page 分頁（每頁 50 筆）。",
        "{\"keyword\":\"\",\"brandOnly\":false,\"page\":1}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "Tag", false, token);
        var site = context.Caller.SiteId;
        var keyword = CokerAssistantToolbox.Text(args, "keyword", 50);
        var brandOnly = CokerAssistantToolbox.Flag(args, "brandOnly");
        var page = CokerAssistantToolbox.Number(args, "page", 1, 1, 1000);
        var query = db.Tags.AsNoTracking().Where(t => t.FK_WebsiteId == site && !t.IsDeleted && !t.IsTemporary);
        if (keyword != null) query = query.Where(t => t.Title.Contains(keyword));
        if (brandOnly) query = query.Where(t => t.IsBrand);
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(t => t.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(t => new
            {
                t.Id, t.Title, t.IsBrand, t.BrandName,
                Products = db.Tag_Associates.Count(a => a.FK_TId == t.Id && !a.IsDeleted && a.Type == TagAssociateTypeEnum.商品),
                // 範例商品名稱：讓模型分辨「MOTUL」這類品牌與「Formula H」這類系列或「機油」這類分類。
                SampleProducts = (from a in db.Tag_Associates
                                  join p in db.Prods on a.FK_AId equals p.Id
                                  where a.FK_TId == t.Id && !a.IsDeleted && a.Type == TagAssociateTypeEnum.商品
                                     && !p.IsDeleted && p.FK_WebsiteId == site
                                  orderby p.Id descending
                                  select p.Title).Take(SampleProductCount).ToList()
            }).ToArrayAsync(token);
        var pages = (total + PageSize - 1) / PageSize;
        return new("read", "符合的標籤共 " + total + " 個，這是第 " + page + "／" + Math.Max(pages, 1) + " 頁。只讀取，未修改資料。",
            new { total, page, pages, pageSize = PageSize, tags = rows });
    }
}

/// <summary>品牌標籤提案的一筆修改；Snapshot 用來在確認時判斷是否已被別人改過。</summary>
public sealed record TagBrandChange(long TagId, string Title, bool BeforeIsBrand, string? BeforeBrandName,
    bool AfterIsBrand, string? AfterBrandName, string Reason, DateTime? Snapshot);

public sealed class TagBrandProposalTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "建議並套用品牌標籤（需按鈕確認）";
    public const string Action = "tags.setBrand";
    public const int MaxItems = 50;
    public string? Feature => "Tag";
    public bool RequiresUpdate => true;
    public AssistantToolDefinition Definition { get; } = new("tags.proposeBrand",
        "針對標籤提出「是否為品牌」與「品牌正式名稱」的修改提案。tagId 必須來自 tags.list；先看標籤名稱與 sampleProducts，只有製造商或商標才算品牌，商品系列、型號、分類、用途不算；brandName 填品牌正式名稱（例如標籤「MOTUL 摩托車」填 MOTUL），與標籤名稱相同可留空；reason 簡述判斷依據，不確定的請在 reason 開頭寫「不確定」讓管理者自行判斷。一次最多 50 筆，只放需要修改的標籤。提案後由管理者在確認卡逐筆勾選並按確認才會寫入。",
        "{\"items\":[{\"tagId\":123,\"isBrand\":true,\"brandName\":\"MOTUL\",\"reason\":\"標籤名稱是機油品牌\"}]}", AssistantToolKind.Propose);

    internal static string? NormalizeBrandName(string? value)
    {
        // 與標籤設定頁（TagAppService.TagAddUp）相同的正規化。
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length > 100 ? text[..100] : text;
    }

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "Tag", true, token);
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array ||
            list.GetArrayLength() is < 1 or > MaxItems)
            throw new AssistantToolException("items 必須是 1 到 " + MaxItems + " 筆的陣列。");
        var requested = new Dictionary<long, (bool IsBrand, string? BrandName, string Reason)>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("tagId", out var id) || id.ValueKind != JsonValueKind.Number ||
                !id.TryGetInt64(out var tagId) || tagId <= 0 || !item.TryGetProperty("isBrand", out var flag) ||
                flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new AssistantToolException("每一筆都需要 tagId（數字）與 isBrand（true／false）。");
            var isBrand = flag.ValueKind == JsonValueKind.True;
            var brandName = isBrand ? NormalizeBrandName(CokerAssistantToolbox.Text(item, "brandName", 100)) : null;
            var reason = CokerAssistantToolbox.Text(item, "reason", 200) ?? "";
            requested[tagId] = (isBrand, brandName, reason);
        }
        var site = context.Caller.SiteId;
        var ids = requested.Keys.ToArray();
        var tags = await db.Tags.AsNoTracking().Where(t => t.FK_WebsiteId == site && !t.IsDeleted && ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Title, t.IsBrand, t.BrandName, t.LastModificationTime }).ToArrayAsync(token);
        var missing = ids.Except(tags.Select(t => t.Id)).ToArray();
        if (missing.Length > 0)
            throw new AssistantToolException("本站找不到這些標籤 Id：" + string.Join("、", missing.Take(10)) + "。請先用 tags.list 取得正確的 Id。");

        var changes = tags.Select(t =>
            {
                var want = requested[t.Id];
                return new TagBrandChange(t.Id, t.Title, t.IsBrand, NormalizeBrandName(t.BrandName), want.IsBrand, want.BrandName, want.Reason, t.LastModificationTime);
            })
            .Where(c => c.BeforeIsBrand != c.AfterIsBrand || c.BeforeBrandName != c.AfterBrandName)
            .OrderBy(c => c.TagId).ToArray();
        if (changes.Length == 0)
            return new("no-change", "這些標籤目前的設定已經和建議相同，不需要修改。");

        var proposal = await proposals.Create(context, Action, "Tag", "品牌標籤設定（" + changes.Length + " 筆）", changes, token);
        return new("proposed", "已產生 " + changes.Length + " 筆品牌標籤修改提案，尚未寫入。" + CokerAssistantToolbox.ProposalReply,
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.TagId, c.Title, before = new { c.BeforeIsBrand, c.BeforeBrandName }, after = new { c.AfterIsBrand, c.AfterBrandName }, c.Reason }) },
            [new AssistantUiAction("Tag", "核對並確認品牌標籤修改", "proposal", proposal.Id, proposal.Revision)]);
    }
}

public sealed class TagGroupListTool(CokerDbContext db, AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "列出標籤群組";
    public const int MaxGroups = 100;
    public const int MaxTagsPerGroup = 30;
    public string? Feature => "Tag";
    public bool RequiresUpdate => false;
    public AssistantToolDefinition Definition { get; } = new("tagGroups.list",
        "列出本站標籤群組：Id、群組名稱、是否顯示、子標籤（Id 與名稱，每組最多 " + MaxTagsPerGroup + " 個）。可用 keyword 篩選群組名稱。只讀取。",
        "{\"keyword\":\"\"}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "Tag", false, token);
        var site = context.Caller.SiteId;
        var keyword = CokerAssistantToolbox.Text(args, "keyword", 100);
        var query = db.Tag_Groups.AsNoTracking().Where(g => g.FK_WebsiteId == site && !g.IsDeleted);
        if (keyword != null) query = query.Where(g => g.Title != null && g.Title.Contains(keyword));
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(g => g.Id).Take(MaxGroups).Select(g => new
        {
            g.Id, g.Title, Display = g.Disp_Opt,
            TagCount = (from m in db.Tag_TagGroups join t in db.Tags on m.FK_TId equals t.Id
                        where m.FK_TGId == g.Id && !m.IsDeleted && !t.IsDeleted select t.Id).Count(),
            Tags = (from m in db.Tag_TagGroups join t in db.Tags on m.FK_TId equals t.Id
                    where m.FK_TGId == g.Id && !m.IsDeleted && !t.IsDeleted
                    orderby t.Id select new { t.Id, t.Title }).Take(MaxTagsPerGroup).ToList()
        }).ToArrayAsync(token);
        return new("read", "符合的標籤群組共 " + total + " 個" + (total > MaxGroups ? "，只列出前 " + MaxGroups + " 個" : "") + "。只讀取，未修改資料。",
            new { total, groups = rows });
    }
}

/// <summary>
/// 標籤／標籤群組提案的一筆修改。Kind：tag 或 group；Action：create 或 update。
/// Tags 是群組要加入的子標籤名稱（可以是同一份提案裡新增的標籤）。Snapshot 用來在確認時判斷是否已被別人改過。
/// </summary>
public sealed record TagSetChange(long Id, string Kind, string Action, long? TargetId, string? BeforeTitle, string Title,
    string[] Tags, string Reason, DateTime? Snapshot);

public sealed class TagSetProposalTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "新增或改名標籤與標籤群組（需按鈕確認）";
    public const string Action = "tags.set";
    public const int MaxItems = 50;
    public const int TagTitleMax = 50;
    public const int GroupTitleMax = 100;
    public string? Feature => "Tag";
    public bool RequiresUpdate => true;
    public AssistantToolDefinition Definition { get; } = new("tags.propose",
        "提出新增標籤、標籤改名、新增標籤群組、把標籤加入群組的提案（品牌勾選請用 tags.proposeBrand）。" +
        "tags：新增只填 title；改名填 tagId（來自 tags.list）與新 title。" +
        "groups：新增群組填 title 與子標籤名稱 tags；加入既有群組填 groupId（來自 tagGroups.list）與要加入的 tags，要改群組名稱才填 title。" +
        "子標籤可以是已存在的標籤，或同一份提案 tags 裡新增的標籤。已存在的標籤不需要再新增。名稱不能以符號開頭，標籤最多 50 字。" +
        "一次最多 50 筆，提案後由管理者在確認卡勾選並按確認才會寫入。",
        "{\"tags\":[{\"title\":\"機油\",\"reason\":\"\"},{\"tagId\":12,\"title\":\"新名稱\",\"reason\":\"\"}],\"groups\":[{\"title\":\"油品\",\"tags\":[\"機油\"],\"reason\":\"\"},{\"groupId\":3,\"tags\":[\"機油\"]}]}",
        AssistantToolKind.Propose);

    // 與標籤設定頁（Tag.js）相同：名稱不能以這些符號開頭。
    private const string SpecialChars = "~·`!！@#$￥%^…&*()（）—-_=+[]{}【】、|\\;:；：'\"“‘,./<>《》?？，。";

    internal static string? CheckTitle(string? title, int max, string what)
    {
        if (string.IsNullOrEmpty(title)) return what + "名稱不能空白。";
        if (title.Length > max) return what + "名稱「" + title + "」超過 " + max + " 字。";
        if (SpecialChars.Contains(title[0])) return what + "名稱「" + title + "」不能以符號開頭。";
        return null;
    }

    private static string? Clean(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;

    private static long? Id(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var id) && id > 0 ? id : null;

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "Tag", true, token);
        if (args.ValueKind != JsonValueKind.Object) throw new AssistantToolException("參數必須是包含 tags 或 groups 陣列的物件。");
        JsonElement[] Objects(string name) => args.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToArray() : [];
        var tagItems = Objects("tags");
        var groupItems = Objects("groups");
        if (tagItems.Length + groupItems.Length is < 1 or > MaxItems)
            throw new AssistantToolException("tags 與 groups 合計必須是 1 到 " + MaxItems + " 筆。");

        var site = context.Caller.SiteId;
        var existing = await db.Tags.AsNoTracking().Where(t => t.FK_WebsiteId == site && !t.IsDeleted && !t.IsTemporary)
            .Select(t => new { t.Id, t.Title, t.LastModificationTime }).ToListAsync(token);
        var byTitle = existing.GroupBy(t => t.Title).ToDictionary(g => g.Key, g => g.First());
        var byId = existing.ToDictionary(t => t.Id);
        var changes = new List<TagSetChange>();
        var notes = new List<string>();
        var created = new HashSet<string>();
        var renamedTo = new HashSet<string>();

        foreach (var item in tagItems)
        {
            var title = Clean(item, "title");
            var reason = CokerAssistantToolbox.Text(item, "reason", 200) ?? "";
            if (CheckTitle(title, TagTitleMax, "標籤") is { } error) throw new AssistantToolException(error);
            var tagId = Id(item, "tagId");
            if (tagId == null)
            {
                if (byTitle.ContainsKey(title!)) { notes.Add("標籤「" + title + "」已存在，不需要新增"); continue; }
                if (!created.Add(title!)) continue;
                changes.Add(new(changes.Count + 1, "tag", "create", null, null, title!, [], reason, null));
            }
            else
            {
                if (!byId.TryGetValue(tagId.Value, out var tag))
                    throw new AssistantToolException("本站找不到標籤 Id " + tagId + "。請先用 tags.list 取得正確的 Id。");
                if (tag.Title == title) { notes.Add("標籤「" + title + "」名稱沒有變"); continue; }
                if (byTitle.ContainsKey(title!) || created.Contains(title!) || !renamedTo.Add(title!))
                    throw new AssistantToolException("標籤名稱「" + title + "」已被其他標籤使用，不能改成這個名稱。");
                changes.Add(new(changes.Count + 1, "tag", "update", tag.Id, tag.Title, title!, [], reason, tag.LastModificationTime));
            }
        }

        // 子標籤以「套用後的名稱」對應：既有標籤（改名的以新名稱）或這份提案新增的標籤。
        var renamedFrom = changes.Where(c => c.Kind == "tag" && c.Action == "update").Select(c => c.BeforeTitle!).ToHashSet();
        bool Known(string title) => (byTitle.ContainsKey(title) && !renamedFrom.Contains(title)) || created.Contains(title) || renamedTo.Contains(title);

        var groups = await db.Tag_Groups.AsNoTracking().Where(g => g.FK_WebsiteId == site && !g.IsDeleted)
            .Select(g => new { g.Id, g.Title, g.LastModificationTime,
                Members = db.Tag_TagGroups.Where(m => m.FK_TGId == g.Id && !m.IsDeleted).Select(m => m.FK_TId).ToList() })
            .ToListAsync(token);
        var groupTitles = groups.Where(g => g.Title != null).Select(g => g.Title!).ToHashSet();
        foreach (var item in groupItems)
        {
            var title = Clean(item, "title");
            var reason = CokerAssistantToolbox.Text(item, "reason", 200) ?? "";
            var members = item.TryGetProperty("tags", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())
                    .Where(x => x.Length > 0).Distinct().ToArray() : [];
            var unknown = members.Where(m => !Known(m)).ToArray();
            if (unknown.Length > 0)
                throw new AssistantToolException("找不到這些子標籤：" + string.Join("、", unknown.Take(10)) +
                    "。請把它們也放進同一份提案的 tags 新增，或用 tags.list 確認正確名稱。");
            var groupId = Id(item, "groupId");
            if (groupId == null)
            {
                if (CheckTitle(title, GroupTitleMax, "標籤群組") is { } error) throw new AssistantToolException(error);
                var same = groups.FirstOrDefault(g => g.Title == title);
                if (same != null)
                    throw new AssistantToolException("標籤群組「" + title + "」已存在（groupId " + same.Id + "），要加入子標籤請填 groupId。");
                if (!groupTitles.Add(title!)) continue;
                changes.Add(new(changes.Count + 1, "group", "create", null, null, title!, members, reason, null));
            }
            else
            {
                var group = groups.FirstOrDefault(g => g.Id == groupId)
                    ?? throw new AssistantToolException("本站找不到標籤群組 Id " + groupId + "。請先用 tagGroups.list 取得正確的 Id。");
                var newTitle = string.IsNullOrEmpty(title) ? group.Title ?? "" : title;
                if (newTitle != group.Title)
                {
                    if (CheckTitle(newTitle, GroupTitleMax, "標籤群組") is { } error) throw new AssistantToolException(error);
                    if (!groupTitles.Add(newTitle)) throw new AssistantToolException("標籤群組名稱「" + newTitle + "」已被使用。");
                }
                // 已在群組裡的子標籤不重複加入。
                var add = members.Where(m => !(byTitle.TryGetValue(m, out var t) && !renamedFrom.Contains(m) && group.Members.Contains(t.Id))).ToArray();
                if (add.Length == 0 && newTitle == group.Title) { notes.Add("標籤群組「" + group.Title + "」已包含這些子標籤"); continue; }
                changes.Add(new(changes.Count + 1, "group", "update", group.Id, group.Title, newTitle, add, reason, group.LastModificationTime));
            }
        }

        var note = notes.Count == 0 ? "" : "（" + string.Join("；", notes) + "）";
        if (changes.Count == 0) return new("no-change", "不需要修改：" + string.Join("；", notes) + "。如果使用者要的不是這樣，請照使用者的原話重新填寫。");
        var proposal = await proposals.Create(context, Action, "Tag", "標籤與標籤群組（" + changes.Count + " 筆）", changes, token);
        return new("proposed", "已產生 " + changes.Count + " 筆標籤修改提案，尚未寫入" + note + "。" + CokerAssistantToolbox.ProposalReply,
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.Kind, c.Action, c.TargetId, c.BeforeTitle, c.Title, c.Tags, c.Reason }) },
            [new AssistantUiAction("Tag", "核對並確認標籤修改", "proposal", proposal.Id, proposal.Revision)]);
    }

    internal static (string Title, string Before, string After) Describe(TagSetChange c) => (c.Kind, c.Action) switch
    {
        ("tag", "create") => ("新增標籤「" + c.Title + "」", "（新標籤）", c.Title),
        ("tag", _) => ("標籤改名", c.BeforeTitle ?? "", c.Title),
        ("group", "create") => ("新增標籤群組「" + c.Title + "」", "（新群組）",
            c.Tags.Length == 0 ? "沒有子標籤" : "子標籤：" + string.Join("、", c.Tags)),
        _ => ("標籤群組「" + c.BeforeTitle + "」", c.BeforeTitle == c.Title ? "" : "名稱：" + c.BeforeTitle,
            string.Join("；", new[] { c.BeforeTitle == c.Title ? null : "名稱：" + c.Title,
                c.Tags.Length == 0 ? null : "加入子標籤：" + string.Join("、", c.Tags) }.Where(x => x != null)))
    };
}
