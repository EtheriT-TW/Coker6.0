using EtheriT.Assistant.Core;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>
/// 小助手固定測試題：在系統認知頁一鍵逐題執行，檢查有沒有用對工具、產生該有的提案或按鈕。
/// ExpectTools 每一項都必須成功呼叫過，一項內用「|」分隔表示任一個即可。
/// 測試產生的提案會立即作廢，不會寫入業務資料；對話也不會存進聊天紀錄。
/// </summary>
public sealed record AssistantEvalCase(string Id, string Group, string Question, string? PageController, string? PageAction,
    string[] ExpectTools, string? ExpectStatus = null, string? ForbidStatus = null, string? ExpectFeature = null, string Note = "");

public static class AssistantEvalCases
{
    private const string Lookup = "features.search|knowledge.browse|feature.explain|task.explain";

    public static readonly IReadOnlyList<AssistantEvalCase> All =
    [
        new("where.linkmore", "找功能", "商品頁的了解更多按鈕在哪邊設定?", "Welcome", "Index", [Lookup], ExpectFeature: "StoreSet",
            Note: "要查說明後指向商店設定，並附前往按鈕。"),
        new("where.banner", "找功能", "首頁的橫幅廣告圖片要去哪裡換?", "Welcome", "Index", [Lookup + "|feature.navigate"],
            Note: "廣告和目錄是不同功能，應指向廣告類功能。"),
        new("where.contact", "找功能", "聯絡我們的表單想多加一個欄位要怎麼做?", "Welcome", "Index", [Lookup],
            Note: "表單在選單頁面的畫布裡，應說明要到該頁面畫布調整。"),
        new("how.member-close", "怎麼做", "怎麼關閉前台會員註冊?", "Welcome", "Index", [Lookup], ExpectFeature: "MemberSet|StoreSet"),
        new("how.promo", "怎麼做", "我想做滿千送百的活動", "Welcome", "Index", [Lookup], ForbidStatus: "proposed", ExpectFeature: "MarketingSettings",
            Note: "行銷活動目前沒有代操作工具，不能產生提案，要說明到哪裡設定。"),
        new("where.audit", "找功能", "我想查是誰改了運費設定", "Welcome", "Index", [Lookup], ExpectFeature: "AuditLogs"),
        new("how.admin-role", "怎麼做", "怎麼讓新同事只能看訂單，不能改其他設定?", "Welcome", "Index", [Lookup], ExpectFeature: "PowerCtrl"),
        new("how.traffic", "怎麼做", "這個月網站有多少人來看?", "Welcome", "Index", [Lookup], ExpectFeature: "Dashboard|RemoteAll|RemotePage"),
        new("read.brands", "查資料", "目前有哪些標籤被設成品牌?", "Welcome", "Index", ["tags.list"]),
        new("do.freight-free", "代操作", "幫我設定滿1000免運", "StoreSettings", "FreightSettings", ["freight.list|freight.propose", "freight.propose"],
            ExpectStatus: "proposed", Note: "應修改既有方案（填 id），不是新增方案。"),
        new("do.freight-free-other-page", "代操作", "幫我把運費改成滿 1500 免運", "Welcome", "Index", ["freight.propose"], ExpectStatus: "proposed",
            Note: "不在運費設定頁也要能直接提案。"),
        new("do.freight-create", "代操作", "新增一個冷凍宅配的運費方案，單筆 180 元", "StoreSettings", "FreightSettings", ["freight.propose"],
            ExpectStatus: "proposed", Note: "新增的方案必須是停用，回覆要提醒尚未啟用。"),
        new("read.tag-groups", "查資料", "目前有哪些標籤群組？", "ContentManagement", "Tag", ["tagGroups.list"]),
        new("do.tag-create", "代操作", "幫我新增「測試機油」和「測試齒輪油」兩個標籤，放進新的「測試油品」群組", "ContentManagement", "Tag",
            ["tags.propose"], ExpectStatus: "proposed", Note: "一張確認卡同時新增標籤與群組。"),
        new("do.tag-create-other-page", "代操作", "新增一個標籤叫做「測試新品」", "Welcome", "Index", ["tags.propose"], ExpectStatus: "proposed",
            Note: "不在標籤設定頁也要能直接提案。"),
        new("read.menus", "查資料", "目前網站的選單有哪些？", "Page", "Index", ["menus.list"]),
        new("read.directories", "查資料", "目前有哪些文章目錄？", "ContentManagement", "Directory", ["directories.list"]),
        new("do.directory-create", "代操作", "幫我新增一個文章目錄叫「測試消息」，顯示貼了「測試消息」標籤的文章", "ContentManagement", "Directory",
            ["directories.propose"], ExpectStatus: "proposed", Note: "沒有的標籤要一起新增。"),
        new("do.menu-create", "代操作", "新增一個最上層頁面叫「測試頁面」，路徑用 test-page", "Page", "Index", ["menus.propose"], ExpectStatus: "proposed",
            Note: "新頁面先關閉，回覆要提醒。"),
        new("do.menus-to-articles", "代操作", "把選單裡前兩個有內容的頁面整併成文章，做成「測試整併」目錄，放到新的最上層頁面「測試整併」，路徑用 test-merge",
            "Page", "Index", ["menus.list", "menus.toArticles"], ExpectStatus: "proposed", Note: "先查選單再提案；原頁面不修改，新頁面先關閉。"),
        new("do.linkmore", "代操作", "把商品頁的了解更多連結改成 /about", "StoreSettings", "Index", ["storeSettings.propose"], ExpectStatus: "proposed"),
    ];

    public static AssistantEvalCase? Find(string? id) => All.FirstOrDefault(x => x.Id == id);

    private static readonly HashSet<string> Failed = new(StringComparer.Ordinal) { "error", "unknown-tool", "duplicate" };

    /// <summary>依執行結果判定通過與否，回傳沒通過的原因（空清單代表通過）。</summary>
    public static IReadOnlyList<string> Grade(AssistantEvalCase test, AssistantRunResult run)
    {
        var reasons = new List<string>();
        if (run.Status != 200) { reasons.Add("執行失敗：" + run.Message); return reasons; }
        if (run.UnfulfilledClaim || run.VerifierIssue != null) reasons.Add("驗證未通過：" + (run.VerifierIssue ?? "回覆與結果不符"));
        foreach (var group in test.ExpectTools)
        {
            var names = group.Split('|');
            if (!run.Steps.Any(s => names.Contains(s.Tool) && !Failed.Contains(s.Status)))
                reasons.Add("沒有成功呼叫 " + string.Join(" 或 ", names));
        }
        if (test.ExpectStatus != null && !run.Steps.Any(s => s.Status == test.ExpectStatus))
            reasons.Add("沒有產生預期結果（" + test.ExpectStatus + "）");
        if (test.ForbidStatus != null && run.Steps.Any(s => s.Status == test.ForbidStatus))
            reasons.Add("不該出現的結果（" + test.ForbidStatus + "）");
        if (test.ExpectFeature != null && !run.Actions.Any(a => test.ExpectFeature.Split('|').Contains(a.Key, StringComparer.OrdinalIgnoreCase)))
            reasons.Add("沒有提供前往「" + test.ExpectFeature.Replace("|", "／") + "」的按鈕");
        return reasons;
    }
}
