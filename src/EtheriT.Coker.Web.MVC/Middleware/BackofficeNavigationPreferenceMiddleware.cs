using EtheriT.Coker.Authentication.Backoffice;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace EtheriT.Coker.Web.MVC.Middleware;

public sealed class BackofficeNavigationPreferenceMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        BackofficeNavigationPreferenceCookie preferenceCookie)
    {
        var controllerAction = context.GetEndpoint()?
            .Metadata
            .GetMetadata<ControllerActionDescriptor>();
        var controllerName = controllerAction?.ControllerName;
        var isAccountRoute = string.Equals(
            controllerName,
            "Account",
            StringComparison.OrdinalIgnoreCase);

        // 只記錄瀏覽器實際開啟的頁面，不記錄圖片、AJAX 等背景請求。
        // 未送出 Sec-Fetch-Dest 的舊瀏覽器維持原本判斷。
        var fetchDestination = context.Request.Headers["Sec-Fetch-Dest"].ToString();
        var isPageNavigation = string.IsNullOrEmpty(fetchDestination) ||
            string.Equals(fetchDestination, "document", StringComparison.OrdinalIgnoreCase);

        if (HttpMethods.IsGet(context.Request.Method) &&
            isPageNavigation &&
            context.User.Identity?.IsAuthenticated == true &&
            controllerAction != null &&
            !isAccountRoute &&
            !context.Request.Path.StartsWithSegments("/api") &&
            !context.Request.Path.StartsWithSegments("/Account"))
        {
            var account = context.User.Identity.Name;
            var path = $"{context.Request.PathBase}{context.Request.Path}{context.Request.QueryString}";
            preferenceCookie.Write(context, account ?? string.Empty, BackofficeSystem.Mvc, path);
        }

        await next(context);
    }
}
