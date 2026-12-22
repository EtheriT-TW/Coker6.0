using System.Text.Json;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application.Shared.Dto.enumType.Logistics;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>運費方案中小助手可以提案的欄位（金額單位：元）。</summary>
public sealed record FreightValues(string Title, ShippingTypeEnum LogisticsType, FreightTypeEnum FreightType, FreightStatusTypeEnum Status,
    int? Freight, int? LowCon, DiscountFreightType? DiscountType, int? DiscountFreight);

/// <summary>運費提案的一筆：新增（SettingId 為 null）或修改既有方案。Before 與 Snapshot 用來在確認時判斷是否已被別人改過。</summary>
public sealed record FreightChange(long Id, string Action, long? SettingId, FreightValues? Before, FreightValues After, string Reason, DateTime? Snapshot);

internal static class FreightRules
{
    public const int MaxPlans = 6;

    /// <summary>與運費設定頁儲存時（FreightAppService.NormalizeDiscountFreight）相同的折抵正規化，讓確認卡顯示實際會存的值。</summary>
    public static FreightValues Normalize(FreightValues v)
    {
        if (v.DiscountType == null) return v with { DiscountFreight = null };
        if ((v.LowCon ?? 0) <= 0) return v with { DiscountType = null, DiscountFreight = null };
        if ((v.DiscountFreight ?? 0) <= 0) return v with { DiscountType = DiscountFreightType.指定折抵後運費, DiscountFreight = 0 };
        if (v.FreightType == FreightTypeEnum.單筆計算 && v.Freight.HasValue && v.DiscountFreight > v.Freight) return v with { DiscountFreight = v.Freight };
        return v;
    }

    public static string Describe(FreightValues v) => string.Join("｜", Parts(v));

    /// <summary>確認卡只列有變動的部分，例如「滿 2500 元免運 → 滿 1000 元免運」。</summary>
    public static (string Before, string After) Diff(FreightValues before, FreightValues after)
    {
        var a = Parts(before); var b = Parts(after);
        var changed = Enumerable.Range(0, a.Length).Where(i => a[i] != b[i]).ToArray();
        if (changed.Length == 0) return ("（不變）", "（不變）");
        return (string.Join("、", changed.Select(i => a[i])), string.Join("、", changed.Select(i => b[i])));
    }

    private static string[] Parts(FreightValues v)
    {
        var fee = v.FreightType switch
        {
            FreightTypeEnum.免運費 => "一律免運",
            FreightTypeEnum.單筆計算 => "單筆運費 " + (v.Freight?.ToString() ?? "未填") + " 元",
            _ => "依箱計費"
        };
        var discount = v.DiscountType == null || (v.LowCon ?? 0) <= 0 ? "不折抵"
            : v.DiscountType == DiscountFreightType.指定折抵後運費
                ? (v.DiscountFreight == 0 ? "滿 " + v.LowCon + " 元免運" : "滿 " + v.LowCon + " 元運費改為 " + v.DiscountFreight + " 元")
                : "滿 " + v.LowCon + " 元運費折 " + v.DiscountFreight + " 元";
        return [v.Title, Name(v.LogisticsType), fee, discount, v.Status.ToString()];
    }

    public static string Name(ShippingTypeEnum type) => type.ToString().Replace('_', '／');

    public static FreightValues From(EtheriT.Coker.Core.Models.LogisticsSetting s) =>
        new(s.Title, s.LogisticsType, s.FreightType, s.FreightStatusType, s.Freight, s.Low_Con, s.DiscountFreightType, s.Dis_Freight);
}

public sealed class FreightListTool(CokerDbContext db, AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "列出運費方案";
    public string? Feature => "FreightSettings";
    public bool RequiresUpdate => false;
    public AssistantToolDefinition Definition { get; } = new("freight.list",
        "列出本站運費方案（最多 " + FreightRules.MaxPlans + " 組）：Id、名稱、物流型別、計費方式、單筆運費、折抵設定、狀態、是否預設，以及可用的物流型別名稱。修改或新增運費前先呼叫。",
        "{}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "FreightSettings", false, token);
        var site = context.Caller.SiteId;
        var rows = await db.LogisticsSettings.AsNoTracking().Where(s => s.FK_WebsiteId == site && !s.IsDeleted).OrderBy(s => s.Id).ToListAsync(token);
        var plans = rows.Select(s => new
        {
            s.Id, 摘要 = FreightRules.Describe(FreightRules.From(s)), 名稱 = s.Title, 物流型別 = s.LogisticsType.ToString(), 計費方式 = s.FreightType.ToString(),
            單筆運費 = s.Freight, 折抵低消 = s.Low_Con, 折抵方式 = s.DiscountFreightType?.ToString(), 折抵金額 = s.Dis_Freight,
            狀態 = s.FreightStatusType.ToString(), 預設 = s.Set_Default
        }).ToArray();
        // 小模型常在查完清單後回頭問使用者；下一步該怎麼做直接寫在結果裡。
        return new("read", "本站有 " + plans.Length + " 組運費方案（上限 " + FreightRules.MaxPlans + " 組）。只讀取，未修改資料。" +
            "若使用者要修改運費：下一步直接呼叫 freight.propose，對要改的方案填 id 與新數值（沒指定方案時，所有狀態為一般的方案都填入同一個提案，每一筆都填使用者要的新數值），不要先問使用者；確認卡可逐筆取消勾選。" +
            "若使用者要新增方案：title 沒指定就依物流與溫層自己取名，logisticsType 從可用物流型別挑最接近的，直接提案，不要先問。",
            new { plans, 可用物流型別 = Enum.GetNames<ShippingTypeEnum>(), 計費方式 = new[] { "免運費", "單筆計算", "依箱計費" }, 折抵方式 = Enum.GetNames<DiscountFreightType>() });
    }
}

/// <summary>
/// 運費方案提案：修改既有方案的名稱、計費方式（免運費／單筆計算）、單筆運費、折抵與狀態（一般／停用），或新增一組免運費／單筆計算的方案。
/// 依箱計費（需要箱型與箱型運費）、特殊狀態（需要指定商品）、付款方式限制與預設運費仍請管理者在運費設定頁處理。
/// </summary>
public sealed class FreightProposalTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "新增或修改運費方案（需按鈕確認）";
    public const string Action = "freight.set";
    public string? Feature => "FreightSettings";
    public bool RequiresUpdate => true;
    public AssistantToolDefinition Definition { get; } = new("freight.propose",
        "提出運費方案的新增或修改提案，先用 freight.list 取得 Id 與目前設定。" +
        "修改：id 必填，只填要改的欄位，確認後立即生效。新增：不填 id，title 與 logisticsType 必填（logisticsType 用 freight.list 的可用物流型別名稱），本站最多 " + FreightRules.MaxPlans + " 組；新增的方案一律先建立為停用，管理者確認後要自行到運費設定啟用。" +
        "欄位：title；freightType（免運費＝不論金額一律免運，或 單筆計算）；freight（單筆運費，元）；lowCon（折抵低消，元，0 表示取消折抵）；" +
        "discountType（指定折抵後運費＝達門檻後運費改成 discountFreight，或 折抵固定運費金額＝從原運費扣掉 discountFreight）；discountFreight（元）；status（一般 或 停用）。" +
        "滿額免運（例如滿 1000 免運）：freightType 維持原本的單筆計算或依箱計費，lowCon=1000、discountType=指定折抵後運費、discountFreight=0。" +
        "使用者沒指定哪個方案時，把所有狀態為一般的方案都放進同一個提案（每一筆都填使用者要的新數值），不要先問；確認卡可逐筆取消勾選。新增時 title 沒指定就自己取名。" +
        "依箱計費的箱型運費、特殊狀態（指定商品專用）、付款方式限制與預設運費不能代改，請用 feature.navigate 帶使用者前往。reason 簡述使用者的要求。提案後由管理者在確認卡勾選並按確認才會寫入。",
        "{\"items\":[{\"id\":12,\"lowCon\":1000,\"discountType\":\"指定折抵後運費\",\"discountFreight\":0,\"reason\":\"使用者要滿 1000 免運\"}]}", AssistantToolKind.Propose);

    private static int? Money(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number) || number is < 0 or > 1_000_000)
            throw new AssistantToolException(name + " 必須是 0 到 1000000 的整數（元）。");
        return number;
    }

    private static TEnum? Choice<TEnum>(JsonElement item, string name, params TEnum[] allowed) where TEnum : struct, Enum
    {
        var text = CokerAssistantToolbox.Text(item, name, 50);
        if (text == null) return null;
        if (Enum.TryParse<TEnum>(text.Replace('／', '_').Replace('/', '_'), out var value) && !int.TryParse(text, out _) &&
            (allowed.Length == 0 || allowed.Contains(value))) return value;
        throw new AssistantToolException(name + " 只能是：" + string.Join("、", (allowed.Length == 0 ? Enum.GetValues<TEnum>() : allowed).Select(v => v.ToString())) + "。");
    }

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "FreightSettings", true, token);
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array ||
            list.GetArrayLength() is < 1 or > FreightRules.MaxPlans)
            throw new AssistantToolException("items 必須是 1 到 " + FreightRules.MaxPlans + " 筆的陣列。");
        var site = context.Caller.SiteId;
        var settings = await db.LogisticsSettings.AsNoTracking().Where(s => s.FK_WebsiteId == site && !s.IsDeleted).ToDictionaryAsync(s => s.Id, token);
        // 錯誤訊息附上現有方案，讓模型下一步就能改成「填 id 修改既有方案」，不必再多查一次。
        var planHint = settings.Count == 0 ? "本站目前沒有運費方案。"
            : "本站現有方案：" + string.Join("；", settings.Values.OrderBy(x => x.Id).Select(x => "id " + x.Id + "＝" + FreightRules.Describe(FreightRules.From(x)))) +
              "。滿額免運或調整運費通常是對這些方案填 id 修改（可一次放多筆），不是新增方案；使用者沒指定方案時，直接把狀態為一般的方案都放進提案（確認卡可逐筆取消勾選），不要先問。";
        var changes = new List<FreightChange>();
        var creates = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw new AssistantToolException("items 每一筆都必須是物件。");
            long? id = item.TryGetProperty("id", out var rawId) && rawId.ValueKind == JsonValueKind.Number && rawId.TryGetInt64(out var parsed) ? parsed : null;
            var title = CokerAssistantToolbox.Text(item, "title", 50);
            var freightType = Choice(item, "freightType", FreightTypeEnum.免運費, FreightTypeEnum.單筆計算);
            var status = Choice(item, "status", FreightStatusTypeEnum.一般, FreightStatusTypeEnum.停用);
            var discountType = Choice<DiscountFreightType>(item, "discountType");
            var freight = Money(item, "freight");
            var lowCon = Money(item, "lowCon");
            var discountFreight = Money(item, "discountFreight");
            var reason = CokerAssistantToolbox.Text(item, "reason", 200) ?? "";

            FreightValues? before = null; FreightValues after; DateTime? snapshot = null;
            if (id != null)
            {
                if (!settings.TryGetValue(id.Value, out var row))
                    throw new AssistantToolException("本站找不到運費方案 id " + id + "。" + planHint);
                if (row.FreightStatusType == FreightStatusTypeEnum.特殊 && status != null)
                    throw new AssistantToolException("「" + row.Title + "」是特殊（指定商品專用）方案，狀態請管理者在運費設定頁調整。");
                before = FreightRules.From(row); snapshot = row.LastModificationTime;
                after = before with
                {
                    Title = title ?? before.Title, FreightType = freightType ?? before.FreightType, Status = status ?? before.Status,
                    Freight = freight ?? before.Freight, LowCon = lowCon ?? before.LowCon,
                    DiscountType = discountType ?? (lowCon is > 0 && before.DiscountType == null ? DiscountFreightType.指定折抵後運費 : before.DiscountType),
                    DiscountFreight = discountFreight ?? before.DiscountFreight
                };
            }
            else
            {
                // 沒填 id 就是新增；任何新增欄位錯誤都附上現有方案，模型常把「滿額免運」誤當新增，看到 id 才會改成修改既有方案。
                ShippingTypeEnum? parsedType;
                try { parsedType = Choice<ShippingTypeEnum>(item, "logisticsType"); }
                catch (AssistantToolException ex) { throw new AssistantToolException("沒有填 id，所以會被當成新增方案；" + ex.Message + planHint); }
                var logisticsType = parsedType
                    ?? throw new AssistantToolException("沒有填 id，所以會被當成新增方案，但新增需要 logisticsType（物流型別名稱，例如 " + string.Join("、", Enum.GetNames<ShippingTypeEnum>().Take(6)) + "）。" + planHint);
                if (title == null) throw new AssistantToolException("新增運費方案需要 title。" + planHint);
                if (freightType == null) throw new AssistantToolException("新增運費方案需要 freightType（免運費 或 單筆計算）。" + planHint);
                creates++;
                // 小助手新增的方案一律先停用，由管理者確認內容後自行啟用，避免未檢查的運費直接出現在結帳頁。
                after = new(title, logisticsType, freightType.Value, FreightStatusTypeEnum.停用, freight, lowCon,
                    discountType ?? (lowCon is > 0 ? DiscountFreightType.指定折抵後運費 : null), discountFreight);
            }
            if (after.FreightType == FreightTypeEnum.單筆計算 && after.Freight == null)
                throw new AssistantToolException("單筆計算需要 freight（單筆運費）。");
            after = FreightRules.Normalize(after);
            if (before != null && after == before) continue;
            changes.Add(new(changes.Count + 1, id == null ? "create" : "update", id, before, after, reason, snapshot));
        }
        if (settings.Count + creates > FreightRules.MaxPlans)
            throw new AssistantToolException("本站已有 " + settings.Count + " 組運費方案，最多 " + FreightRules.MaxPlans + " 組，不能再新增 " + creates + " 組；可改為修改既有方案。");
        if (changes.Count == 0) return new("no-change", "這次填的數值和各方案目前設定完全相同，沒有產生提案。若使用者要的數值和你填的不同（例如要滿 1000 免運，你卻填了目前的 2500），請改填使用者要的數值再呼叫一次；不可說成已完成設定。");

        var proposal = await proposals.Create(context, Action, "FreightSettings", "運費方案（" + changes.Count + " 筆）", changes, token);
        return new("proposed", "已產生運費方案提案，尚未寫入。請使用者在下方確認卡核對後按確認。" +
            (creates > 0 ? "回覆必須提醒：新增的運費方案確認後會先是「停用」，前台還看不到，請管理者檢查後到運費設定把狀態改成「一般」才會啟用。" : "修改的方案確認後立即生效。"),
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.Action, c.SettingId, before = c.Before == null ? null : FreightRules.Describe(c.Before), after = FreightRules.Describe(c.After), c.Reason }) },
            [new AssistantUiAction("FreightSettings", "核對並確認運費修改", "proposal", proposal.Id, proposal.Revision)]);
    }
}
