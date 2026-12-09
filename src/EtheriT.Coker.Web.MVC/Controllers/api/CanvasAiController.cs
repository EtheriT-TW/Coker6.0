using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Common;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 舊的畫布 AI 端點（api/CanvasAi/Chat）已併入後台 AI 助理（canvas.edit 工具）。
// 這裡只保留畫布請求的語系與大小規則，供 CanvasEditTool 與既有檢測共用。
public static class CanvasAiController
{
    internal static bool AllowsPlanDiagnostics(string environment, System.Net.IPAddress? remoteAddress) =>
        string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase) ||
        (string.Equals(environment, "Local", StringComparison.OrdinalIgnoreCase) && remoteAddress != null && System.Net.IPAddress.IsLoopback(remoteAddress));

    internal static string ResolveReplyLocale(string? browserLocale, string? acceptLanguage, string websiteLocale)
    {
        static string? Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 80 ||
                !System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[a-zA-Z]{2,8}(?:-[a-zA-Z0-9]{1,8})*\z")) return null;
            try { return System.Globalization.CultureInfo.GetCultureInfo(value).Name; }
            catch (System.Globalization.CultureNotFoundException) { return null; }
        }
        var explicitLocale = Normalize(browserLocale);
        if (explicitLocale != null) return explicitLocale;
        var preferences = new List<(string Locale, decimal Quality)>();
        foreach (var entry in (acceptLanguage ?? "").Split(',').Take(20))
        {
            var parts = entry.Trim().Split(';');
            var locale = Normalize(parts[0].Trim());
            if (locale == null) continue;
            var quality = 1m;
            if (parts.Length > 1 && (!parts[1].Trim().StartsWith("q=", StringComparison.OrdinalIgnoreCase) ||
                !decimal.TryParse(parts[1].Trim()[2..], System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out quality))) continue;
            if (quality > 0 && quality <= 1) preferences.Add((locale, quality));
        }
        return preferences.OrderByDescending(p => p.Quality).Select(p => p.Locale).FirstOrDefault() ?? Normalize(websiteLocale) ?? "en-US";
    }

    internal static string? ValidatePayload(CanvasAiRequest input)
    {
        if (input.Controller == null || input.Action == null || input.Html == null || input.Css == null || input.History == null || input.StyleContext == null ||
            input.Controller.Length > 80 || input.Action.Length > 80)
            return "編輯頁面資訊不完整，請重新開啟編輯頁面。";
        if (input.Scope is not ("canvas" or "selected" or "new") || (input.Scope == "new" && input.PreserveContent))
            return "修改範圍無效，請重新選取區塊後重試。";
        if (string.IsNullOrWhiteSpace(input.Prompt)) return "請輸入需求。";
        if (input.Prompt.Length > 4000) return "需求太長，請縮短後重試。";
        if (input.SelectedId == null || input.SelectedId.Length > 200) return "選取目標資訊不正確，請重新選取區塊。";
        if (input.BrowserLocale == null || input.BrowserLocale.Length > 80) return "瀏覽器語系資訊不正確。";
        if (input.ConversationLocale == null || input.ConversationLocale.Length > 80) return "對話語系資訊不正確。";
        if (input.AvailableSettings == null || input.AvailableSettings.Length > 2 ||
            input.AvailableSettings.Distinct().Count() != input.AvailableSettings.Length ||
            input.AvailableSettings.Any(kind => kind is not ("link" or "directory"))) return "設定功能資訊不正確。";
        if (input.Resources == null || input.Resources.Length > 32 || input.Resources.Any(path => path == null || path.Length > 500))
            return "畫布資源資訊不正確。";
        if (input.Html.Length > 64000) return "選取區塊的內容太長，請選取較小的區塊後重試。";
        if (input.Css.Length > 32000) return "選取區塊的樣式太多，請選取較小的區塊後重試。";
        if (input.History.Length > 8000) return "對話內容太長，請清除本機對話後重試。";
        if (input.StyleContext.Length > 16000) return "區塊樣式參考資料太多，請更新編輯器後重試。";
        if (input.RuntimeContext == null || input.RuntimeContext.Length > 12000) return "輪播執行參考資料不正確。";
        return null;
    }
}
