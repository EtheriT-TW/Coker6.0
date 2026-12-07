using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Platform.Models;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.Platform.Security;

public sealed class PlatformReauthenticationService(
    CokerDbContext db,
    IHttpContextAccessor httpContextAccessor,
    PlatformReauthenticationTicketService ticketService,
    PlatformAuthorizationService platformAuthorizationService,
    PlatformSignInService signInService)
{
    public async Task<ReauthenticateResponse> ReauthenticateAsync(
        ReauthenticateRequest request,
        CancellationToken cancellationToken = default)
    {
        var context = httpContextAccessor.HttpContext;
        if (context == null)
        {
            return new ReauthenticateResponse(false, "無法取得目前的連線狀態。");
        }

        if (!ticketService.TryRead(request.Ticket, out var account))
        {
            return new ReauthenticateResponse(false, "重新驗證資訊已失效，請重新整理頁面後登入。");
        }

        var user = await db.Users.FirstOrDefaultAsync(candidate =>
            !candidate.IsDeleted &&
            candidate.Account == account,
            cancellationToken);

        if (user == null)
        {
            return new ReauthenticateResponse(false, "目前帳號已不存在或已刪除，請重新整理頁面後登入。");
        }

        // Match MVC login and Platform access/session validation: backoffice
        // access is determined by the non-deleted user and assigned roles.
        if (!PlatformSignInService.VerifyPassword(user, request.Password))
        {
            return new ReauthenticateResponse(false, "密碼不正確，請重新輸入。");
        }

        var canAccessPlatform = await platformAuthorizationService.HasAnyRoleAsync(
            user.Account,
            EtheriT.Coker.Core.Models.PlatformRoleCodes.All,
            cancellationToken);

        if (!canAccessPlatform)
        {
            return new ReauthenticateResponse(false, "目前帳號沒有客戶管理平台權限。");
        }

        if (await signInService.SignInAsync(context, user, cancellationToken) == null)
        {
            return new ReauthenticateResponse(false, "目前沒有可用的管理站台。");
        }

        return new ReauthenticateResponse(true);
    }
}
