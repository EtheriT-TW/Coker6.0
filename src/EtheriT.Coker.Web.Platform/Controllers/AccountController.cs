using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.Platform.Models;
using EtheriT.Coker.Web.Platform.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EtheriT.Coker.Web.Platform.Controllers;

[AllowAnonymous]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AccountController(
    PlatformSignInService signInService,
    PlatformAuthorizationService platformAuthorizationService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Login(string? returnUrl, CancellationToken cancellationToken)
    {
        // 已登入但沒有平台角色的人仍要看得到登入頁，才能換帳號。
        if (User.Identity?.IsAuthenticated == true &&
            await platformAuthorizationService.HasAnyRoleAsync(
                User.Identity.Name,
                PlatformRoleCodes.All,
                cancellationToken))
        {
            return LocalRedirect(GetSafeReturnUrl(returnUrl));
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [EnableRateLimiting("platform-login")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await signInService.LoginAsync(
            HttpContext,
            model.UserName,
            model.Password,
            cancellationToken);

        if (result.Success)
        {
            return LocalRedirect(GetSafeReturnUrl(model.ReturnUrl));
        }

        ModelState.AddModelError(string.Empty, result.Error ?? "登入失敗，請稍後再試。");
        ViewData["RequiresAccountSetup"] = result.RequiresAccountSetup;
        return View(model);
    }

    private string GetSafeReturnUrl(string? returnUrl)
    {
        // 只接受站內路徑，且不回到登入頁、403、錯誤頁或 API。
        if (!Url.IsLocalUrl(returnUrl) || !returnUrl!.StartsWith('/'))
        {
            return "/";
        }

        var path = new PathString(returnUrl.Split('?', '#')[0]);
        return path.StartsWithSegments("/Account") ||
            path.StartsWithSegments("/Home") ||
            path.StartsWithSegments("/api")
                ? "/"
                : returnUrl;
    }
}
