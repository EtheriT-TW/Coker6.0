using EtheriT.Coker.Application;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using Hangfire;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

[ApiController, Authorize, Route("api/[controller]/[action]")]
public sealed class SiteCrawlController(LoginUserData user, BackgroundTaskService tasks,
    IBackgroundJobClient jobs, IAntiforgery antiforgery, SiteCrawlStateStore stateStore, SiteCrawlConflictService conflicts,
    SiteCrawlRemovalService removals, SiteRouteNamer routeNamer, ILogger<SiteCrawlController> logger) : ControllerBase
{
    private const int MaxSuggestTitleLength = 200;
    private const int MaxSuggestPathLength = 2000;
    private const int MaxProductLists = 2000;
    private const int MaxListKeyLength = 2100;
    private const int MaxMenus = 2000;
    private const int MaxMenuKeyLength = 2000;
    private const int MaxAdjustmentLength = 5000;
    // WebMenu.RouterName 的資料庫欄位長度。
    private const int MaxRouterNameLength = 50;
    // 任務一建立就標上 mode 和來源網址：畫面在排隊中就知道是第 2 步（偵測）還是第 5 步（匯入），
    // 中途切換站台再回來也能把網址填回網址欄。
    private static string TaskTag(string mode, string url) =>
        System.Text.Json.JsonSerializer.Serialize(new { mode, sourceUrl = url });

    // productLists：確認畫面標成商品的列表（偵測結果的 key）；menus：舊站主選單的勾選與路徑名稱；adjustments：勾選的建議調整。
    [HttpPost]
    public async Task<IActionResult> Start(long websiteId, StartRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (!await ValidateRequestTokenAsync()) return InvalidRequestToken();
        if (ParseSource(input.Url) is not { } url)
            return BadRequest(new { message = "請輸入有效的 HTTP 或 HTTPS 網址。" });
        var productLists = (input.ProductLists ?? []).Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => key.Trim()).Distinct(StringComparer.Ordinal).ToArray();
        if (productLists.Length > MaxProductLists || productLists.Any(key => key.Length > MaxListKeyLength))
            return BadRequest(new { message = "商品列表資料不正確，請重新偵測。" });
        if (ParseMenus(input.Menus, out var menus) is { } menuError)
            return BadRequest(new { message = menuError });
        var adjustments = input.Adjustments ?? [];
        if (adjustments.Length > MaxMenus || adjustments.Any(id => id is not { Length: > 0 and <= MaxAdjustmentLength }))
            return BadRequest(new { message = "建議調整的資料不正確，請重新偵測。" });
        return await CreateAndScheduleAsync(websiteId,
            task => jobs.Enqueue<SiteCrawlBackgroundJob>(job => job.Run(task, url, productLists, menus, adjustments, CancellationToken.None)),
            TaskTag("import", url));
    }

    private static string? ParseMenus(SiteMenuChoice[]? input, out SiteMenuChoice[] menus)
    {
        menus = (input ?? []).Where(menu => menu is { Key.Length: > 0 })
            .DistinctBy(menu => menu.Key, StringComparer.Ordinal).ToArray();
        if (menus.Length > MaxMenus || menus.Any(menu => menu.Key.Length > MaxMenuKeyLength))
            return "選單資料不正確，請重新偵測。";
        // 使用者輸入的路徑名稱不設格式限制（使用者 2026-11-30 決定），只擋超過資料庫欄位長度的名稱。
        if (menus.FirstOrDefault(menu => menu.Include && menu.RouterName?.Trim().Length > MaxRouterNameLength) is { } tooLong)
            return $"路徑名稱「{tooLong.RouterName!.Trim()}」超過 {MaxRouterNameLength} 字。";
        return null;
    }

    // 匯入前偵測列表（只讀舊站、不寫入新站），結果在任務的 resultJson（mode = detect）。
    [HttpPost]
    public async Task<IActionResult> Detect(long websiteId, DetectRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (!await ValidateRequestTokenAsync()) return InvalidRequestToken();
        if (ParseSource(input.Url) is not { } url)
            return BadRequest(new { message = "請輸入有效的 HTTP 或 HTTPS 網址。" });
        try
        {
            await stateStore.LoadAsync(await user.GetWebsiteOrgName(websiteId), new Uri(url), HttpContext.RequestAborted);
        }
        catch (SiteCrawlSourceMismatchException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (DirectoryNotFoundException)
        {
            // 站台還沒有 Upload 目錄時沒有對照可查，仍可偵測來源網站。
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not load site crawl import state for site {WebsiteId}", websiteId);
            return StatusCode(503, new { message = "無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。" });
        }
        return await CreateAndScheduleAsync(websiteId,
            task => jobs.Enqueue<SiteCrawlBackgroundJob>(job => job.Detect(task, url, CancellationToken.None)), TaskTag("detect", url));
    }

    // 確認畫面單列「重新建議」：請 AI 依頁面標題重新取路徑名稱，避開畫面上已用的名稱與網站既有的路徑名稱。
    // 只回傳建議，不寫入新站；name 為 null 時 message 說明原因，由使用者自己填。
    [HttpPost]
    public async Task<IActionResult> SuggestRouterName(long websiteId, SuggestRouterNameRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (!await ValidateRequestTokenAsync()) return InvalidRequestToken();
        var title = input.Title?.Trim();
        var taken = input.Taken ?? [];
        if (string.IsNullOrEmpty(title) || title.Length > MaxSuggestTitleLength
            || input.Path?.Length > MaxSuggestPathLength || input.Url?.Length > 2048
            || taken.Length > MaxMenus || taken.Any(name => name is not { Length: <= 50 }))
            return BadRequest(new { message = "重新建議的資料不正確，請重新偵測。" });
        var named = await routeNamer.SuggestAsync(websiteId, new SiteRouteNameRequest("page", title, input.Path, input.Url),
            taken, HttpContext.RequestAborted);
        if (named.QuotaExhausted) return StatusCode(429, new { message = named.Error });
        if (named.Names.TryGetValue("page", out var name))
            return Ok(new { name, message = (string?)null });
        var why = named.Rejected?.GetValueOrDefault("page");
        return Ok(new
        {
            name = (string?)null,
            message = named.Error ?? (why == null ? "AI 建議的名稱重複或不符規則，請自行填寫。" : $"AI 建議 {why}，請自行填寫或再試一次。")
        });
    }

    private static string? ParseSource(string? input)
    {
        var source = input?.Trim();
        if (string.IsNullOrEmpty(source) || source.Length > 2048 ||
            !Uri.TryCreate(source, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host) ||
            uri.Port is not (80 or 443) || !string.IsNullOrEmpty(uri.UserInfo))
            return null;
        return new UriBuilder(uri) { Fragment = "" }.Uri.AbsoluteUri;
    }

    private async Task<IActionResult> CreateAndScheduleAsync(long websiteId, Func<long, string> enqueue,
        string? initialResult = null)
    {
        BackgroundTaskRecord task;
        try
        {
            await tasks.CloseInterruptedSiteCrawlAsync(websiteId);
            task = await tasks.CreateSiteCrawlTaskAsync(websiteId, await user.GetUserId(), initialResult);
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        return await ScheduleAsync(task, enqueue);
    }

    private async Task<IActionResult> ScheduleAsync(BackgroundTaskRecord task, Func<long, string> enqueue)
    {
        string jobId;
        try
        {
            jobId = enqueue(task.Id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not enqueue site crawl {TaskId}", task.Id);
            await tasks.FinishSiteCrawlAsync(task, BackgroundTaskStatusEnum.Queued, BackgroundTaskStatusEnum.Failed,
                "無法排程網站匯入", SiteCrawlBackgroundJob.EmptyResult, "無法排程網站匯入，請稍後再試。");
            return StatusCode(503, new { message = "無法排程網站匯入，請稍後再試。" });
        }

        try
        {
            await tasks.SetHangfireJobIdAsync(task.Id, jobId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not save Hangfire job ID {JobId} for site crawl {TaskId}", jobId, task.Id);
        }
        return Accepted(new { taskId = task.Id.ToString() });
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Latest(long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        await tasks.CloseInterruptedSiteCrawlAsync(websiteId);
        var task = await tasks.GetLatestSiteCrawlAsync(websiteId, await user.GetUserId());
        return task is null ? NoContent() : Ok(ToStatus(task));
    }

    // 已匯入過的來源網址；url 為 null 表示還沒匯入，可以自由輸入。
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Source(long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        try
        {
            var url = await stateStore.FindSourceUrlAsync(await user.GetWebsiteOrgName(websiteId), HttpContext.RequestAborted);
            return Ok(new { url });
        }
        catch (DirectoryNotFoundException)
        {
            return Ok(new { url = (string?)null });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read site crawl source for site {WebsiteId}", websiteId);
            return StatusCode(503, new { message = "無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。" });
        }
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetStatus(long taskId, long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        await tasks.CloseInterruptedSiteCrawlAsync(websiteId);
        var task = await GetOwnTaskAsync(taskId, websiteId);
        return task is null ? NotFound() : Ok(ToStatus(task));
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Pending(long taskId, long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (await GetOwnTaskAsync(taskId, websiteId) is not { Status: BackgroundTaskStatusEnum.Succeeded }) return NotFound();
        try
        {
            var pendingConflicts = await conflicts.ListAsync(taskId, HttpContext.RequestAborted);
            var pendingRemovals = await removals.ListAsync(taskId, HttpContext.RequestAborted);
            return Ok(new { conflicts = pendingConflicts, removed = pendingRemovals.Removed, notScanned = pendingRemovals.NotScanned });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Could not read pending site crawl conflicts for task {TaskId}", taskId);
            return StatusCode(503, new { message = "無法讀取網站匯入衝突，請稍後再試。" });
        }
    }

    [HttpPost]
    public async Task<IActionResult> ApplyConflicts(long taskId, long websiteId, ApplyConflictsRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (!await ValidateRequestTokenAsync()) return InvalidRequestToken();
        if (await GetOwnTaskAsync(taskId, websiteId) is not { Status: BackgroundTaskStatusEnum.Succeeded }) return NotFound();
        if (input.Overwrite is not { Length: <= 10000 } overwrite || overwrite.Any(x => x is not { Length: > 0 and <= 40 }))
            return BadRequest(new { message = "衝突選擇資料不正確。" });
        try
        {
            return Ok(new { outcomes = await conflicts.ApplyAsync(taskId, overwrite.ToHashSet(StringComparer.Ordinal), HttpContext.RequestAborted) });
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (SiteCrawlSourceMismatchException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Could not apply pending site crawl conflicts for task {TaskId}", taskId);
            return StatusCode(503, new { message = "無法套用網站匯入衝突，請稍後再試。" });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Unpublish(long taskId, long websiteId, UnpublishRequest input)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (!await ValidateRequestTokenAsync()) return InvalidRequestToken();
        if (await GetOwnTaskAsync(taskId, websiteId) is not { Status: BackgroundTaskStatusEnum.Succeeded }) return NotFound();
        if (input.Selected is not { Length: > 0 and <= 10000 } selected
            || selected.Any(id => id is not { Length: > 0 and <= 12 } || !id.All(char.IsAsciiDigit)))
            return BadRequest(new { message = "請選擇有效的下架項目。" });
        try
        {
            return Ok(new { outcomes = await removals.UnpublishAsync(taskId, selected.ToHashSet(StringComparer.Ordinal), HttpContext.RequestAborted) });
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Could not unpublish site crawl items for task {TaskId}", taskId);
            return StatusCode(503, new { message = "無法套用網站匯入下架，請稍後再試。" });
        }
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RequestToken(long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken, headerName = tokens.HeaderName });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(long taskId, long websiteId)
    {
        if (!await CanAccessAsync(websiteId)) return Forbid();
        if (!await ValidateRequestTokenAsync()) return InvalidRequestToken();
        var task = await GetOwnTaskAsync(taskId, websiteId);
        if (task is null) return NotFound();
        await tasks.RequestSiteCrawlCancellationAsync(task);
        await tasks.CloseInterruptedSiteCrawlAsync(websiteId);
        var current = await GetOwnTaskAsync(taskId, websiteId);
        return current is null ? NotFound() : Ok(ToStatus(current));
    }

    private async Task<bool> ValidateRequestTokenAsync()
    {
        try
        {
            await antiforgery.ValidateRequestAsync(HttpContext);
            return true;
        }
        catch (AntiforgeryValidationException ex)
        {
            logger.LogWarning("Site crawl antiforgery validation failed on {Path}: {Reason}", Request.Path, ex.Message);
            return false;
        }
    }

    private IActionResult InvalidRequestToken() =>
        BadRequest(new { message = "防偽驗證失敗。請確認使用 HTTPS 且瀏覽器允許本站 Cookie。" });

    private async Task<bool> CanAccessAsync(long websiteId)
        => websiteId > 0 && websiteId == await user.GetWebsiteId() && await user.isSystemUser()
            && await user.CheckedWebSiteId(await user.GetUserId(), websiteId);

    private async Task<BackgroundTaskRecord?> GetOwnTaskAsync(long taskId, long websiteId)
    {
        var task = await tasks.GetForUserAsync(taskId, websiteId, await user.GetUserId());
        return task is { Type: BackgroundTaskTypeEnum.SiteCrawl, IsDeleted: false } ? task : null;
    }

    private static object ToStatus(BackgroundTaskRecord task) => new
    {
        taskId = task.Id.ToString(), status = task.Status.ToString(),
        progress = task.Progress, message = task.Message, error = task.Error, resultJson = task.ResultJson
    };

    public sealed record StartRequest(string? Url, string[]? ProductLists, SiteMenuChoice[]? Menus, string[]? Adjustments = null);
    public sealed record DetectRequest(string? Url);
    public sealed record SuggestRouterNameRequest(string? Title, string? Path, string? Url, string[]? Taken);
    public sealed record ApplyConflictsRequest(string[]? Overwrite);
    public sealed record UnpublishRequest(string[]? Selected);
}
