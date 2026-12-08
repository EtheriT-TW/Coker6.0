using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Authentication.Backoffice;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Core.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Json;

namespace EtheriT.Coker.Web.Platform.Security;

public sealed record PlatformSignInResult(
    bool Success,
    string? Error = null,
    bool RequiresAccountSetup = false);

/// <summary>
/// 登入頁與重新驗證共用：驗證密碼、建立共用 Session、發出後台 Cookie。規則比照 MVC 的後台登入。
/// </summary>
public sealed class PlatformSignInService(
    CokerDbContext db,
    IConfiguration configuration,
    PlatformAuthorizationService platformAuthorizationService,
    IOptions<BackofficeSessionOptions> sessionOptions,
    ILogger<PlatformSignInService> logger)
{
    private static readonly PasswordHasher<User> PasswordHasher = new();

    public async Task<PlatformSignInResult> LoginAsync(
        HttpContext context,
        string userName,
        string password,
        CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate =>
            !candidate.IsDeleted &&
            (candidate.Account == userName ||
             candidate.CellPhone == userName ||
             candidate.Email == userName),
            cancellationToken);

        var (result, websiteId) = await TryLoginAsync(context, user, password, cancellationToken);
        await WriteLoginLogAsync(context, userName, user, websiteId, result);
        return result;
    }

    /// <summary>建立 Session 並發出 Cookie；回傳綁定的站台 ID，沒有可用站台時回傳 null。</summary>
    public async Task<long?> SignInAsync(
        HttpContext context,
        User user,
        CancellationToken cancellationToken = default)
    {
        var websiteId = await ResolveWebsiteIdAsync(context, user.Id, cancellationToken);
        if (websiteId <= 0)
        {
            return null;
        }

        var now = DateTime.Now;
        var session = new Token
        {
            id = Guid.NewGuid(),
            ip = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            UserID = user.Id,
            StartTime = now,
            EndTime = now.Add(
                sessionOptions.Value.IdleTimeout > TimeSpan.Zero
                    ? sessionOptions.Value.IdleTimeout
                    : TimeSpan.FromMinutes(30)),
            websiteId = websiteId
        };

        db.Tokens.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        var identity = new ClaimsIdentity(
            CookieAuthenticationDefaults.AuthenticationScheme,
            ClaimTypes.Name,
            ClaimTypes.Role);
        identity.AddClaim(new Claim(ClaimTypes.Name, user.Account!));
        identity.AddClaim(new Claim(ClaimTypes.Sid, session.id.ToString()));
        identity.AddClaim(new Claim("websiteId", websiteId.ToString()));

        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(1)
            });

        var cookieDomain = configuration["BackofficeAuthentication:CookieDomain"];
        context.Response.Cookies.Append(
            "BackstageRefreshToken",
            session.id.ToString(),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                Expires = DateTimeOffset.Now.AddDays(30),
                Domain = string.IsNullOrWhiteSpace(cookieDomain) ? null : cookieDomain
            });
        context.Response.Cookies.Append(
            "LastWebSite",
            websiteId.ToString(),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                Expires = DateTimeOffset.Now.AddDays(180)
            });

        return websiteId;
    }

    public static bool VerifyPassword(User user, string password)
    {
        try
        {
            return PasswordHasher.VerifyHashedPassword(user, user.Password, password) !=
                PasswordVerificationResult.Failed;
        }
        catch
        {
            return false;
        }
    }

    private async Task<(PlatformSignInResult Result, long? WebsiteId)> TryLoginAsync(
        HttpContext context,
        User? user,
        string password,
        CancellationToken cancellationToken)
    {
        if (user == null || !VerifyPassword(user, password))
        {
            return (new PlatformSignInResult(false, "帳號或密碼錯誤"), null);
        }

        if (!await HasPlatformAccessAsync(user.Id, cancellationToken))
        {
            return (new PlatformSignInResult(false, "此帳號沒有客戶管理平台權限"), null);
        }

        if (string.IsNullOrWhiteSpace(user.Account))
        {
            return (new PlatformSignInResult(
                false,
                "請先透過電子信箱驗證，完成後台帳號及獨立密碼設定。",
                RequiresAccountSetup: true), null);
        }

        // 已登入者的授權以 Account 查詢，這裡用同一個來源再確認一次，避免登入成功卻立刻 403。
        if (!await platformAuthorizationService.HasAnyRoleAsync(
            user.Account,
            PlatformRoleCodes.All,
            cancellationToken))
        {
            return (new PlatformSignInResult(false, "此帳號沒有客戶管理平台權限"), null);
        }

        var websiteId = await SignInAsync(context, user, cancellationToken);
        return websiteId == null
            ? (new PlatformSignInResult(false, "目前沒有可用的管理站台"), null)
            : (new PlatformSignInResult(true), websiteId);
    }

    private Task<bool> HasPlatformAccessAsync(long userId, CancellationToken cancellationToken)
    {
        // Account 可能還沒設定，所以只能用使用者 ID 查。
        var acceptedRoleCodes = PlatformRoleCodes.All.ToArray();
        return db.MappingUserAndPlatformRoles.AnyAsync(mapping =>
            !mapping.IsDeleted &&
            mapping.UserId == userId &&
            mapping.PlatformRole != null &&
            !mapping.PlatformRole.IsDeleted &&
            mapping.PlatformRole.IsEnabled &&
            acceptedRoleCodes.Contains(mapping.PlatformRole.Code),
            cancellationToken);
    }

    private async Task<long> ResolveWebsiteIdAsync(
        HttpContext context,
        long userId,
        CancellationToken cancellationToken)
    {
        var activeWebsites = db.Websites.Where(website => !website.IsDeleted);

        var isSystemUser = await db.MappingUserAndRoles.AnyAsync(mapping =>
            !mapping.IsDeleted &&
            mapping.UserId == userId &&
            mapping.Role != null &&
            !mapping.Role.IsDeleted &&
            mapping.Role.Type == RoleTypeEnum.系統維護,
            cancellationToken);

        // Session 與 MVC 共用，一般後台使用者只能綁自己有後台角色的站台，否則切到 MVC 會沒有可用站台。
        var manageableWebsites = isSystemUser
            ? activeWebsites
            : activeWebsites.Where(website =>
                db.MappingUserAndWebsites.Any(binding =>
                    !binding.IsDeleted &&
                    binding.UserId == userId &&
                    binding.WebsiteId == website.Id) &&
                db.MappingUserAndRoles.Any(mapping =>
                    !mapping.IsDeleted &&
                    mapping.UserId == userId &&
                    mapping.Role != null &&
                    !mapping.Role.IsDeleted &&
                    mapping.Role.Type == RoleTypeEnum.後台 &&
                    mapping.Role.FK_WebsiteId == website.Id));

        if (long.TryParse(context.Request.Cookies["LastWebSite"], out var lastWebsiteId) &&
            await manageableWebsites.AnyAsync(
                website => website.Id == lastWebsiteId,
                cancellationToken))
        {
            return lastWebsiteId;
        }

        if (!isSystemUser)
        {
            var manageableWebsiteId = await manageableWebsites
                .OrderByDescending(website => website.Id)
                .Select(website => website.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (manageableWebsiteId > 0)
            {
                return manageableWebsiteId;
            }
        }

        // 系統維護者，或只有平台權限的人（Session 本身不會給予 MVC 站台權限）。
        return await activeWebsites
            .OrderBy(website => website.Id)
            .Select(website => website.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task WriteLoginLogAsync(
        HttpContext context,
        string userName,
        User? user,
        long? websiteId,
        PlatformSignInResult result)
    {
        try
        {
            // 不可寫入密碼或 Session ID。
            db.AuditLogs.Add(new AuditLog
            {
                ClientIpAddress = context.Connection.RemoteIpAddress?.ToString(),
                BrowserInfo = Truncate(context.Request.Headers.UserAgent.ToString(), 512),
                ExecutionTime = DateTime.Now,
                ServiceName = "PlatformAccount",
                MethodName = "Login",
                Parameters = JsonSerializer.Serialize(new { UserName = userName, Password = "******" }),
                ReturnValue = JsonSerializer.Serialize(result),
                UserId = user?.Id,
                ClientName = Truncate(user?.Name ?? string.Empty, 128),
                FK_WebsiteId = websiteId
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // 紀錄寫入失敗不影響登入結果。
            logger.LogError(exception, "Platform login audit log could not be written.");
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
