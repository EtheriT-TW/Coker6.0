using EtheriT.Coker.Application;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.SiteCrawl;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 網站匯入的清除與版本還原。versionId 沒給＝清除所有匯入資料。
[ApiController, Authorize, Route("api/SiteCrawl/[action]")]
public sealed class SiteImportHistoryController(LoginUserData user, SiteImportHistory history, SiteImportRestoreService restore,
    IAntiforgery antiforgery, ILogger<SiteImportHistoryController> logger) : ControllerBase
{
    private const int MaxSelected = 50000;

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> History(long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        return Ok(new { rows = await history.ListAsync(websiteId, HttpContext.RequestAborted) });
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RestorePreview(long websiteId, long? versionId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        try
        {
            return Ok(await restore.PreviewAsync(websiteId, versionId, HttpContext.RequestAborted));
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not preview site import restore for site {WebsiteId}", websiteId);
            return StatusCode(503, new { message = "無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。" });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Restore(long websiteId, long? versionId, RestoreRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        try
        {
            await antiforgery.ValidateRequestAsync(HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return BadRequest(new { message = "防偽驗證失敗。請確認使用 HTTPS 且瀏覽器允許本站 Cookie。" });
        }
        if (input.Selected is not { Length: <= MaxSelected } selected || selected.Any(x => x is not { Length: > 0 and <= 150 }))
            return BadRequest(new { message = "選擇的項目不正確，請重新操作。" });
        try
        {
            return Ok(await restore.ApplyAsync(websiteId, versionId, selected.ToHashSet(StringComparer.Ordinal), HttpContext.RequestAborted));
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Site import restore failed for site {WebsiteId}", websiteId);
            return StatusCode(500, new { message = "處理失敗，資料沒有變更，請查看系統紀錄。" });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Site import restore could not update files for site {WebsiteId}", websiteId);
            return StatusCode(503, new { message = "無法更新網站匯入對照，請確認站台 Upload 目錄與權限後再執行一次。" });
        }
    }

    private async Task<bool> CanAccessAsync(long websiteId)
        => websiteId > 0 && websiteId == await user.GetWebsiteId() && await user.isSystemUser()
            && await user.CheckedWebSiteId(await user.GetUserId(), websiteId);

    public sealed record RestoreRequest(string[]? Selected);
}
