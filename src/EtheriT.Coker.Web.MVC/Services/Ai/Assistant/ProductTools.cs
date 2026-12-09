using System.Text.Json;
using EtheriT.Assistant.Core;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>依商品 Id 讀取售價、各規格價格與庫存、上架狀態（唯讀，需有商品管理檢視權）。</summary>
public sealed class ProductDetailTool(CokerDbContext db, AssistantEngine engine) : ICokerAssistantTool
{
    public string? Feature => "ProductList";
    public bool RequiresUpdate => false;
    public string Title => "查看商品售價、規格與庫存";
    public AssistantToolDefinition Definition { get; } = new("products.get",
        "依商品 Id 讀取售價、折扣、各規格（品項）的價格與庫存、上架與顯示狀態，以及簡介與說明文字。使用者問價格、庫存、有沒有貨，或要依商品資料撰寫文案時用這個；不知道 Id 時先用 products.search 找。一次最多 10 個 Id。",
        "{\"ids\":[36310]}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "ProductList", false, token);
        var ids = new List<long>();
        if (args.ValueKind == JsonValueKind.Object)
        {
            if (args.TryGetProperty("ids", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var item in list.EnumerateArray()) if (Id(item) is long id) ids.Add(id);
            if (args.TryGetProperty("id", out var single) && Id(single) is long one) ids.Add(one);
        }
        ids = ids.Distinct().Take(10).ToList();
        if (ids.Count == 0) throw new AssistantToolException("請在 ids 提供商品 Id（數字），不知道 Id 時先用 products.search。");
        var site = context.Caller.SiteId;
        var products = await db.Prods.AsNoTracking().Where(p => p.FK_WebsiteId == site && !p.IsDeleted && ids.Contains(p.Id))
            .Select(p => new
            {
                p.Id, p.Title, p.ItemNo, p.Introduction, p.Description, p.Visible, p.RemovedFromShelves, p.Status, p.Discount, p.NoStockManagement, p.permanent, p.StartTime, p.EndTime,
                Stocks = p.Prod_Stocks.Where(s => !s.IsDeleted).OrderBy(s => s.Ser_No).Take(30)
                    .Select(s => new { s.SubItemNo, s.SpecDescription, s.FK_S1id, s.FK_S2id, s.Price, s.Stock, s.Visible, s.IsTimePrice }).ToList()
            }).ToListAsync(token);
        var specIds = products.SelectMany(p => p.Stocks).SelectMany(s => new[] { s.FK_S1id, s.FK_S2id }).OfType<long>().Distinct().ToArray();
        var specNames = specIds.Length == 0 ? new Dictionary<long, string>()
            : await db.Prod_Specs.AsNoTracking().Where(s => specIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Title, token);
        string? Spec(long? id) => id is long value && specNames.TryGetValue(value, out var name) ? name : null;
        var data = products.Select(p => new
        {
            p.Id, 名稱 = p.Title, 型號 = p.ItemNo,
            狀態 = p.RemovedFromShelves ? "已下架" : !p.Visible ? "不顯示" : p.Status.ToString(),
            上架期間 = p.permanent ? "永久" : (p.StartTime?.ToString("yyyy/MM/dd") ?? "未設定") + "～" + (p.EndTime?.ToString("yyyy/MM/dd") ?? "未設定"),
            折扣 = p.Discount,
            簡介 = PlainText(p.Introduction, 1000), 說明 = PlainText(p.Description, 1500),
            庫存管理 = p.NoStockManagement ? "不需管理庫存" : "管理庫存",
            規格 = p.Stocks.Select(s => new
            {
                規格 = string.Join(" / ", new[] { Spec(s.FK_S1id), Spec(s.FK_S2id) }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } name ? name : (s.SpecDescription ?? "單一規格"),
                子型號 = s.SubItemNo, 售價 = s.Price, 庫存 = p.NoStockManagement ? null : s.Stock, 顯示 = s.Visible, 有時段價格 = s.IsTimePrice
            }).ToArray()
        }).ToArray();
        var missing = ids.Except(products.Select(p => p.Id)).ToArray();
        var summary = "已讀取 " + data.Length + " 筆商品的售價與庫存（目前站台）。" + (missing.Length > 0 ? "找不到 Id：" + string.Join("、", missing) + "。" : "") +
            "售價為各規格的設定價格；有時段價格或折扣時，實際結帳價可能不同。";
        var actions = products.Select(p => new AssistantUiAction("ProductList", p.Title, "edit", TargetId: p.Id)).Take(CokerAssistantToolbox.MaxActions).ToArray();
        return new("read", summary, data, actions);
    }

    /// <summary>移除 HTML 標籤並截斷，供撰稿參考。</summary>
    internal static string? PlainText(string? html, int max)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var text = System.Text.RegularExpressions.Regex.Replace(System.Net.WebUtility.HtmlDecode(
            System.Text.RegularExpressions.Regex.Replace(html, "<[^>]*>", " ")), @"\s+", " ").Trim();
        return text.Length == 0 ? null : text.Length <= max ? text : text[..max] + "…";
    }

    private static long? Id(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var n) && n > 0 => n,
        JsonValueKind.String when long.TryParse(value.GetString(), out var n) && n > 0 => n,
        _ => null
    };
}
