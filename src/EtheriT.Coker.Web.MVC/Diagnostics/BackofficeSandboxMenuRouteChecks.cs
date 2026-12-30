using EtheriT.Coker.Application.Shared.Common;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void MenuRouteHistory()
    {
        // 只有名稱真的改了才記錄；大小寫不同、空白、首頁都不記。
        Require(MenuRouteHistoryRules.ShouldRecord("oil", "engine-oil") &&
            !MenuRouteHistoryRules.ShouldRecord("Oil", " oil ") &&
            !MenuRouteHistoryRules.ShouldRecord("", "oil") &&
            !MenuRouteHistoryRules.ShouldRecord("oil", "") &&
            !MenuRouteHistoryRules.ShouldRecord("home", "index"),
            "Only a real router-name change of a normal page may be recorded.");

        // 舊名稱換成新名稱，保留網站代號與後段。
        Require(MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/oil", "C8SHOP", "oil", "engine-oil") == "/C8SHOP/engine-oil" &&
            MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/OIL/product/35769", "C8SHOP", "oil", "engine-oil") == "/C8SHOP/engine-oil/product/35769" &&
            MenuRouteHistoryRules.ReplaceRoute("/oil", "C8SHOP", "oil", "engine-oil") == "/engine-oil",
            "The old router segment must be replaced and the rest of the path kept.");

        // 網站代號剛好與舊名稱不同時不會被換掉；新舊相同或找不到時不轉，避免循環。
        Require(MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/news", "C8SHOP", "C8SHOP", "shop") == "/shop/news" &&
            MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/news", "C8SHOP", "news", "News") == null &&
            MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/other", "C8SHOP", "oil", "engine-oil") == null &&
            MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/oil", "C8SHOP", "oil", null) == null,
            "Same-name, missing or unknown routes must not redirect.");

        // 中文路由名稱要編碼。
        Require(MenuRouteHistoryRules.ReplaceRoute("/C8SHOP/%E6%A9%9F%E6%B2%B9", "C8SHOP", "機油", "機油品牌") ==
            "/C8SHOP/" + Uri.EscapeDataString("機油品牌"),
            "Encoded non-ASCII router names must match and be re-encoded.");

        // 保留名稱：系統頁與商品／文章網址不給一般頁面用；功能版型名稱（Catalog 等）可用。
        Require(MenuRouteHistoryRules.IsReserved(" Member ") && MenuRouteHistoryRules.IsReserved("PRODUCT") &&
            MenuRouteHistoryRules.IsReserved("shoppingcar") && !MenuRouteHistoryRules.IsReserved("Catalog") &&
            !MenuRouteHistoryRules.IsReserved("Favorites") && !MenuRouteHistoryRules.IsReserved("member-news"),
            "Reserved names must block system routes only, case-insensitively.");

        // 跳頁：站內目標 301，外站或協定相對網址 302。
        Require(JumpRedirectRules.IsPermanent("/C8SHOP/news", "shop.test") &&
            JumpRedirectRules.IsPermanent("https://SHOP.test/a", "shop.test") &&
            !JumpRedirectRules.IsPermanent("https://www.facebook.com/event", "shop.test") &&
            !JumpRedirectRules.IsPermanent("//other.test/a", "shop.test") &&
            !JumpRedirectRules.IsPermanent(" ", "shop.test"),
            "Jump pages must 301 only to the same site.");

        // 只有新增或真的改名才檢查，舊資料只改其他欄位仍可儲存。
        Require(MenuRouteHistoryRules.NeedsNameCheck(true, null, "news") &&
            MenuRouteHistoryRules.NeedsNameCheck(false, "news", "news-2") &&
            !MenuRouteHistoryRules.NeedsNameCheck(false, "Search", "search") &&
            !MenuRouteHistoryRules.NeedsNameCheck(true, null, " "),
            "Name checks must run only for new pages or real renames.");
    }
}
