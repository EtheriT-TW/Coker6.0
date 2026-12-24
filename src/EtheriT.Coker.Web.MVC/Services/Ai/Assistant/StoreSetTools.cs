using System.Text.Json;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>商店設定提案的一筆修改；Before 用來在確認時判斷是否已被別人改過。</summary>
/// Note 記錄小助手如何換算（例如完整網址轉成站內路徑、選單名稱換成網址），顯示在確認卡上。
public sealed record StoreSetChange(long Id, string Key, string Label, string? Before, string? After, string Reason, string? Note = null);

/// <summary>
/// 商店設定的修改提案。第一版只開放「商品頁與連結」的兩個連結欄位：
/// 販售設定（切換時會轉換商品時價）、幣別、發票等會連動其他資料的欄位，仍請管理者到商店設定頁自行修改。
/// </summary>
public sealed class StoreSetProposalTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "修改商店設定的連結（需按鈕確認）";
    public const string Action = "storeSettings.set";
    public string? Feature => "StoreSet";
    public bool RequiresUpdate => true;

    /// <summary>可代改的欄位：Key → 畫面上的名稱。</summary>
    internal static readonly IReadOnlyDictionary<string, string> Editable = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["linkMore"] = "了解更多",
        ["prodCatalog"] = "商品目錄（購物車「我要再選購」）"
    };
    public const int MaxLength = 500;

    public AssistantToolDefinition Definition { get; } = new("storeSettings.propose",
        "提出商店設定「商品頁與連結」區塊的修改提案，目前只能改兩個連結：linkMore（了解更多：填了之後所有商品頁出現「了解更多」按鈕）、" +
        "prodCatalog（商品目錄：購物車「我要再選購」按鈕回到哪裡）。value 原樣填使用者給的內容：完整網址、站內路徑（/…）、選單的 RouterName 或選單名稱都可以，" +
        "系統會把本站網域的完整網址轉成站內路徑、把選單換成網址；選單名稱重複或找不到時會回傳候選，請使用者擇一。填空字串代表清除；" +
        "reason 簡述使用者的要求。其他商店設定（販售方式、幣別、價格順序、商品頁版型、推薦商品、結帳與發票）目前不能代改，請改用 feature.navigate 帶使用者前往。" +
        "提案後由管理者在確認卡勾選並按確認才會寫入。",
        "{\"items\":[{\"key\":\"linkMore\",\"value\":\"https://www.example.com/about\",\"reason\":\"使用者要商品頁的了解更多連到購物須知\"}]}", AssistantToolKind.Propose);

    private static string Host(string host) => host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;

    internal static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "StoreSet", true, token);
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array ||
            list.GetArrayLength() is < 1 or > 2)
            throw new AssistantToolException("items 必須是 1 到 2 筆的陣列。");
        var site = context.Caller.SiteId;
        var website = await db.Websites.AsNoTracking().Where(w => w.Id == site && !w.IsDeleted)
            .Select(w => new { w.OrgName, w.DefaultUrl }).SingleOrDefaultAsync(token)
            ?? throw new AssistantToolException("目前站台不存在。");
        var alternates = await db.WebsiteAlternateUrls.AsNoTracking().Where(u => u.FK_WebsiteId == site && !u.IsDeleted)
            .Select(u => u.Url).ToListAsync(token);
        var hosts = alternates.Append(website.DefaultUrl ?? "")
            .Select(u => Uri.TryCreate(u, UriKind.Absolute, out var root) ? Host(root.Host) : null)
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var requested = new Dictionary<string, (string? Value, string Reason, string? Note)>(StringComparer.Ordinal);
        foreach (var item in list.EnumerateArray())
        {
            var key = item.ValueKind == JsonValueKind.Object ? CokerAssistantToolbox.Text(item, "key", 50) : null;
            if (key == null || !Editable.ContainsKey(key))
                throw new AssistantToolException("key 只能是 " + string.Join("、", Editable.Keys) + "；其他商店設定目前不能代改，請用 feature.navigate 帶使用者前往商店設定。");
            if (!item.TryGetProperty("value", out var raw) || raw.ValueKind != JsonValueKind.String)
                throw new AssistantToolException("value 必須是字串（填空字串代表清除）。");
            var input = Normalize(raw.GetString());
            string? value = null, note = null;
            if (input != null)
            {
                if (input.Length > MaxLength || input.Any(char.IsControl))
                    throw new AssistantToolException("value 過長或含有控制字元。");
                if (Uri.TryCreate(input, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                {
                    // 本站網域（主要網址或其他網址，www 有無都算）的連結改存站內路徑，換網域時不會失效。
                    if (hosts.Contains(Host(uri.Host)))
                    { value = uri.PathAndQuery + uri.Fragment; note = "本站網址，已轉成站內路徑（原輸入：" + input + "）"; }
                    else { value = uri.AbsoluteUri; note = "外部網站連結"; }
                }
                else if (input.StartsWith('/') && !input.StartsWith("//", StringComparison.Ordinal))
                {
                    if (input.Any(char.IsWhiteSpace)) throw new AssistantToolException("站內路徑不能含空白。");
                    value = input;
                }
                else
                {
                    // 不是網址：當作選單的 RouterName 或選單名稱，換成該選單頁的站內路徑。
                    var name = input.Trim('/');
                    var menus = await db.WebMenus.AsNoTracking()
                        .Where(m => m.FK_WebsiteId == site && !m.IsDeleted && (m.RouterName == name || m.Title == name))
                        .Select(m => new { m.Id, m.Title, m.RouterName }).Take(10).ToListAsync(token);
                    var exact = menus.Where(m => string.Equals(m.RouterName, name, StringComparison.OrdinalIgnoreCase)).ToList();
                    var chosen = exact.Count == 1 ? exact : menus;
                    if (chosen.Count == 0)
                        throw new AssistantToolException("本站找不到 RouterName 或名稱是「" + name + "」的選單頁。請使用者提供完整網址，或確認選單名稱。");
                    if (chosen.Count > 1)
                        throw new AssistantToolException("有 " + chosen.Count + " 個選單符合「" + name + "」，請使用者擇一：" +
                            string.Join("；", chosen.Select(m => m.Title + "（RouterName：" + m.RouterName + "）")) + "。之後用 RouterName 再提案。");
                    value = "/" + PublicUrlRules.MenuPath(website.OrgName, chosen[0].RouterName);
                    note = "選單「" + chosen[0].Title + "」（RouterName：" + chosen[0].RouterName + "）";
                }
            }
            requested[key] = (value, CokerAssistantToolbox.Text(item, "reason", 200) ?? "", note);
        }
        var keys = requested.Keys.ToArray();
        var current = await db.StoreSetDetail.AsNoTracking()
            .Where(d => d.FK_WebsiteId == site && !d.IsDeleted && keys.Contains(d.StoreSet.key))
            .Select(d => new { d.StoreSet.key, d.value }).ToListAsync(token);
        var changes = Editable.Keys.Where(requested.ContainsKey).Select((key, index) =>
            {
                var before = Normalize(current.FirstOrDefault(c => c.key == key)?.value);
                return new StoreSetChange(index + 1, key, Editable[key], before, requested[key].Value, requested[key].Reason, requested[key].Note);
            })
            .Where(c => c.Before != c.After).ToArray();
        if (changes.Length == 0)
            return new("no-change", "商店設定目前的值已經和要求相同，不需要修改。");

        var proposal = await proposals.Create(context, Action, "StoreSet", "商店設定（" + string.Join("、", changes.Select(c => c.Label)) + "）", changes, token);
        return new("proposed", "已產生商店設定修改提案，尚未寫入。" + CokerAssistantToolbox.ProposalReply,
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.Key, c.Label, c.Before, c.After, c.Note, c.Reason }) },
            [new AssistantUiAction("StoreSet", "核對並確認商店設定修改", "proposal", proposal.Id, proposal.Revision)]);
    }
}
