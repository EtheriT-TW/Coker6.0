using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using Hangfire;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 網站匯入的清除與版本還原。versionId 沒給＝清除所有匯入資料。
// FullClear／FullRestore 開頭的是清除全站資料與還原全站清除，在背景執行，用 DataClearStatus 查進度。
// PartialClear 開頭的是只清除指定類別（文章、商品、檔案），還原一樣用 FullRestore。
[ApiController, Authorize, Route("api/SiteCrawl/[action]")]
public sealed class SiteImportHistoryController(LoginUserData user, SiteImportHistory history, SiteImportRestoreService restore,
    SiteFullClearService fullClear, BackgroundTaskService tasks, IBackgroundJobClient jobs,
    IAntiforgery antiforgery, ILogger<SiteImportHistoryController> logger) : ControllerBase
{
    private const int MaxSelected = 50000;
    private const int MaxConfirmLength = 200;
    private const int MaxKeywordLength = 2048;
    // 還原只會列出同名衝突，不需要和清除匯入資料一樣大的上限；勾選的項目會存進背景任務的參數。
    private const int MaxFullRestoreSelected = 20000;

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> History(long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        return Ok(new { rows = await history.ListAsync(websiteId, HttpContext.RequestAborted) });
    }

    // 舊站網址與目前新站網址的對照，只讀。
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> OldUrls(long websiteId, string? keyword, OldUrlKind? kind, int page = 1)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (keyword?.Length > MaxKeywordLength) return BadRequest(new { message = "搜尋文字太長。" });
        return Ok(await history.OldUrlsAsync(websiteId, keyword, kind, page, HttpContext.RequestAborted));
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

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> FullClearPreview(long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        return Ok(await fullClear.PreviewClearAsync(websiteId, HttpContext.RequestAborted));
    }

    // 要輸入站台名稱才會開始，避免按錯。
    [HttpPost]
    public async Task<IActionResult> FullClear(long websiteId, FullClearRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (await ValidateTokenAsync() is { } invalid) return invalid;
        var preview = await fullClear.PreviewClearAsync(websiteId, HttpContext.RequestAborted);
        if (input.ConfirmName is not { Length: > 0 and <= MaxConfirmLength } name || name.Trim() != preview.SiteTitle.Trim())
            return BadRequest(new { message = "輸入的站台名稱不正確。" });
        return await ScheduleAsync(websiteId, "{\"mode\":\"clear\"}",
            taskId => jobs.Enqueue<SiteDataClearBackgroundJob>(job => job.Clear(taskId, CancellationToken.None)));
    }

    // targets：SiteClearTargets 的組合（1 文章、2 商品、4 檔案）。
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PartialClearPreview(long websiteId, int targets)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (ParseTargets(targets) is not { } parsed) return BadRequest(new { message = "請選擇要清除的類別。" });
        return Ok(await fullClear.PreviewPartialClearAsync(websiteId, parsed, HttpContext.RequestAborted));
    }

    // 一律要輸入站台名稱；清除檔案會連使用中的一起清，還要另外勾選確認。
    [HttpPost]
    public async Task<IActionResult> PartialClear(long websiteId, PartialClearRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (await ValidateTokenAsync() is { } invalid) return invalid;
        if (ParseTargets(input.Targets) is not { } targets) return BadRequest(new { message = "請選擇要清除的類別。" });
        if (targets.HasFlag(SiteClearTargets.File) && !input.ConfirmInUseFiles)
            return BadRequest(new { message = "請先確認正在使用的檔案也會一併清除。" });
        var title = await fullClear.GetSiteTitleAsync(websiteId, HttpContext.RequestAborted);
        if (input.ConfirmName is not { Length: > 0 and <= MaxConfirmLength } name || name.Trim() != title.Trim())
            return BadRequest(new { message = "輸入的站台名稱不正確。" });
        return await ScheduleAsync(websiteId, "{\"mode\":\"clear\"}",
            taskId => jobs.Enqueue<SiteDataClearBackgroundJob>(job => job.ClearPartial(taskId, targets, CancellationToken.None)));
    }

    private static SiteClearTargets? ParseTargets(int value) =>
        value > 0 && (value & ~(int)SiteClearTargets.All) == 0 ? (SiteClearTargets)value : null;

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> FullRestorePreview(long websiteId, long versionId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        try
        {
            return Ok(await fullClear.PreviewRestoreAsync(websiteId, versionId, HttpContext.RequestAborted));
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> FullRestore(long websiteId, long versionId, RestoreRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (await ValidateTokenAsync() is { } invalid) return invalid;
        if (input.Selected is not { Length: <= MaxFullRestoreSelected } selected || selected.Any(x => x is not { Length: > 0 and <= 150 }))
            return BadRequest(new { message = "選擇的項目不正確，請重新操作。" });
        try
        {
            // 先檢查一次，已經還原過或過期的不必排進背景。
            await fullClear.PreviewRestoreAsync(websiteId, versionId, HttpContext.RequestAborted);
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        return await ScheduleAsync(websiteId, JsonSerializer.Serialize(new { mode = "restore", versionId = versionId.ToString() }),
            taskId => jobs.Enqueue<SiteDataClearBackgroundJob>(job => job.Restore(taskId, versionId, selected, CancellationToken.None)));
    }

    // taskId 沒給＝這個使用者在這個站最近一次的清除或還原（重新整理頁面後接著顯示進度）。
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> DataClearStatus(long websiteId, long? taskId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        await tasks.CloseInterruptedSiteDataClearAsync(websiteId);
        var userId = await user.GetUserId();
        var task = taskId is { } id ? await tasks.GetForUserAsync(id, websiteId, userId)
            : await tasks.GetLatestSiteDataClearAsync(websiteId, userId);
        if (task is not { Type: BackgroundTaskTypeEnum.SiteDataClear, IsDeleted: false }) return NoContent();
        return Ok(new
        {
            taskId = task.Id.ToString(), status = task.Status.ToString(), progress = task.Progress,
            message = task.Message, error = task.Error, resultJson = task.ResultJson
        });
    }

    private async Task<IActionResult> ScheduleAsync(long websiteId, string initialResult, Func<long, string> enqueue)
    {
        BackgroundTaskRecord task;
        try
        {
            await tasks.CloseInterruptedSiteCrawlAsync(websiteId);
            await tasks.CloseInterruptedSiteDataClearAsync(websiteId);
            task = await tasks.CreateSiteDataClearTaskAsync(websiteId, await user.GetUserId(), initialResult);
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        string jobId;
        try
        {
            jobId = enqueue(task.Id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not enqueue site data clear {TaskId}", task.Id);
            await tasks.FinishSiteDataClearAsync(task.Id, false, "無法排程", "{}", "無法排程背景任務，請稍後再試。");
            return StatusCode(503, new { message = "無法排程背景任務，請稍後再試。" });
        }
        try
        {
            await tasks.SetHangfireJobIdAsync(task.Id, jobId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not save Hangfire job ID {JobId} for site data clear {TaskId}", jobId, task.Id);
        }
        return Accepted(new { taskId = task.Id.ToString() });
    }

    private async Task<IActionResult?> ValidateTokenAsync()
    {
        try
        {
            await antiforgery.ValidateRequestAsync(HttpContext);
            return null;
        }
        catch (AntiforgeryValidationException)
        {
            return BadRequest(new { message = "防偽驗證失敗。請確認使用 HTTPS 且瀏覽器允許本站 Cookie。" });
        }
    }

    private async Task<bool> CanAccessAsync(long websiteId)
        => websiteId > 0 && websiteId == await user.GetWebsiteId() && await user.isSystemUser()
            && await user.CheckedWebSiteId(await user.GetUserId(), websiteId);

    public sealed record RestoreRequest(string[]? Selected);
    public sealed record FullClearRequest(string? ConfirmName);
    public sealed record PartialClearRequest(int Targets, string? ConfirmName, bool ConfirmInUseFiles);
}
