namespace EtheriT.Coker.Web.MVC.Diagnostics;

public sealed record BackofficeUserGuide(BackofficeTestPage? Page, string Steps, string Expected, string Note);

public static class BackofficeUserGuidance
{
    public static BackofficeUserGuide For(BackofficeTestPage page, BackofficeTestCase test,
        IReadOnlyList<BackofficeTestPage> applicablePages)
    {
        // 只從目前站台適用的頁面產生連結，不接受任意網址或暴露 API／內部測試步驟。
        if (test.Executor == "browser/guards")
            return new(page, "系統會在專用測試頁產生可預期的錯誤，確認自動檢測能發現頁面問題。",
                "錯誤偵測機制正常運作。", "這是檢測工具的自我檢查，不需要操作人員製造錯誤。");
        if (test.Executor?.StartsWith("browser/", StringComparison.Ordinal) == true)
            return new(page, test.Executor == "browser/product-list"
                ? "系統會自動開啟商品列表，輸入及清除搜尋條件、點擊欄位排序，再切換頁碼確認資料。"
                : "系統會自動開啟此功能頁面，等待程式與資料載入並檢查執行錯誤。",
                "瀏覽器完成此項所列操作且沒有發現錯誤。", "不需要把已通過的項目再手動重做一次。");
        if (test.Verification is { } verification)
        {
            var target = applicablePages.FirstOrDefault(item => item.Id == verification.PageId);
            if (target == null)
                return new(null, "此項為內部自動檢查，目前站台沒有適用的人工操作頁面。", "",
                    "不能依這項結果推定未啟用功能可供使用。");
            return new(target, verification.Steps, verification.Expected,
                test.Mode == "review" ? "這是人工對照操作，不會重新執行自動檢測。" :
                    "以下是需要進一步確認時的操作指引，不要求把已通過的項目全部手動重做。");
        }

        if (test.Mode != "review")
            return new(page, "此項由系統自動檢查功能規則，不需要逐項手動重做。沒有可在單一頁面直接重現的操作；若未通過，請由維護人員依檢測紀錄處理。",
                "", "實際頁面操作的結果會另外標示為瀏覽器操作檢查。");

        var operation = test.Executor?.Split('/').LastOrDefault();
        var steps = operation switch
        {
            "paging" => "開啟此頁列表，切換下一頁再返回上一頁，比對資料順序及是否重複或遺漏；需有足夠資料可分頁。",
            "sort" => "開啟此頁列表，對可排序欄位切換遞增及遞減，確認順序有正確改變。",
            "filter" => "開啟此頁列表，使用既有搜尋或篩選欄位輸入一筆已知資料的條件，再清除條件。",
            "empty" => "開啟此頁列表，以不會符合現有資料的條件搜尋，確認顯示無資料後，再清除條件。",
            _ => "開啟此頁列表，確認資料能載入，並核對顯示欄位與已知資料是否一致。"
        };
        return new(page, steps, "畫面正確反映操作結果，沒有錯誤提示或其他站台的資料；資料不足時無法確認分頁或排序。",
            "人工頁面操作是功能對照，自動檢測的失敗原因仍須依內部紀錄確認。");
    }
}
