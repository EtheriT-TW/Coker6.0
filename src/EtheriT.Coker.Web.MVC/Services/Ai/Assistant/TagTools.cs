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
        return new("proposed", "已產生 " + changes.Length + " 筆品牌標籤修改提案，尚未寫入。請使用者在下方確認卡核對、勾選後按確認。",
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.TagId, c.Title, before = new { c.BeforeIsBrand, c.BeforeBrandName }, after = new { c.AfterIsBrand, c.AfterBrandName }, c.Reason }) },
            [new AssistantUiAction("Tag", "核對並確認品牌標籤修改", "proposal", proposal.Id, proposal.Revision)]);
    }
}
