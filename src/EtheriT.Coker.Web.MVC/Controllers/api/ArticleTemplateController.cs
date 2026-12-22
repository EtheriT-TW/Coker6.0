using EtheriT.Coker.Application;
using EtheriT.Coker.Application.ArticleTemplates;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Dto.ArticleTemplate;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Startup;
using Hangfire;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 目錄文章樣板：下拉選單清單、套用前的影響範圍、背景套用（單一目錄或批次）。
[ApiController, Authorize, Route("api/[controller]/[action]")]
public sealed class ArticleTemplateController(
    LoginUserData user,
    ArticleTemplateAppService articleTemplates,
    BackgroundTaskService tasks,
    IBackgroundJobClient jobs,
    IAntiforgery antiforgery,
    NavigationProvider navigation,
    ILogger<ArticleTemplateController> logger) : ControllerBase
{
    [HttpGet]
    public IActionResult GetList() => Ok(articleTemplates.GetTemplates());

    [HttpGet]
    public async Task<IActionResult> GetChangeInfo(long directoryId, string? templateKey, string? fromTemplateKey)
    {
        try
        {
            return Ok(await articleTemplates.GetChangeInfoAsync(directoryId, templateKey, fromTemplateKey));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetDirectories() =>
        await CanUpdateDirectoryAsync() ? Ok(await articleTemplates.GetDirectoriesAsync()) : NoPermission();

    // 把多個目錄改成同一個樣板；目錄內有匯入文章時，另外排入背景套用。
    [HttpPost]
    public async Task<IActionResult> ApplyBatch(ArticleTemplateBatchApplyInputDto input)
    {
        if (!await antiforgery.IsRequestValidAsync(HttpContext)) return PageExpired();
        if (!await CanUpdateDirectoryAsync()) return NoPermission();
        if (!ArticleTemplateCatalog.Exists(input.TemplateKey))
            return BadRequest(new { message = "請先選擇文章樣板。" });

        var selectedIds = input.DirectoryIds.ToHashSet();
        var directories = (await articleTemplates.GetDirectoriesAsync()).Where(d => selectedIds.Contains(d.Id)).ToList();
        if (directories.Count == 0 || directories.Count != selectedIds.Count)
            return BadRequest(new { message = "選取的目錄不存在或沒有權限，請重新選擇。" });

        var queuedCount = 0;
        var failures = new List<object>();
        string? previousJobId = null;
        foreach (var directory in directories)
        {
            try
            {
                var info = await articleTemplates.GetChangeInfoAsync(directory.Id, input.TemplateKey, null);
                if (info.ApplicableCount == 0)
                {
                    await articleTemplates.SetTemplateAsync(directory.Id, input.TemplateKey);
                    continue;
                }

                // 一個接一個執行：同一篇文章可能在多個目錄裡，同時套用會互相覆寫。
                previousJobId = (await QueueApplyAsync(directory.Id, input.TemplateKey, previousJobId)).JobId;
                queuedCount++;
            }
            catch (Exception ex) when (ex is BackgroundTaskConflictException or InvalidOperationException)
            {
                failures.Add(new { title = directory.Title, message = ex.Message });
            }
            catch (Exception ex)
            {
                // 前面的目錄已經生效，單一目錄失敗不中斷，讓畫面能列出哪些沒完成。
                logger.LogError(ex, "批次套用文章樣板失敗，DirectoryId={DirectoryId}", directory.Id);
                failures.Add(new { title = directory.Title, message = "發生未知錯誤，請稍後再試。" });
            }
        }
        return Ok(new { updatedCount = directories.Count - failures.Count, queuedCount, failures });
    }

    [HttpPost]
    public async Task<IActionResult> Apply(ArticleTemplateApplyInputDto input)
    {
        if (!await antiforgery.IsRequestValidAsync(HttpContext)) return PageExpired();

        try
        {
            var info = await articleTemplates.GetChangeInfoAsync(input.DirectoryId, null, null);
            if (info.ApplicableCount == 0)
                return BadRequest(new { message = "這個目錄沒有可套用樣板的匯入文章。" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        try
        {
            var queued = await QueueApplyAsync(input.DirectoryId);
            return Accepted(new { taskId = queued.TaskId });
        }
        catch (BackgroundTaskConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    // newTemplateKey 有值時先換目錄的樣板；要在建立任務之後才換，目錄正在套用中時樣板才不會被改掉。
    private async Task<(long TaskId, string JobId)> QueueApplyAsync(
        long directoryId, string? newTemplateKey = null, string? afterJobId = null)
    {
        var task = await tasks.CreateArticleTemplateApplyTaskAsync(
            await user.GetWebsiteId(), await user.GetUserId(), directoryId);
        try
        {
            if (newTemplateKey != null) await articleTemplates.SetTemplateAsync(directoryId, newTemplateKey);
            var jobId = afterJobId == null
                ? jobs.Enqueue<ArticleTemplateApplyBackgroundJob>(job => job.Run(task.Id, directoryId))
                : jobs.ContinueJobWith<ArticleTemplateApplyBackgroundJob>(
                    afterJobId, job => job.Run(task.Id, directoryId), options: JobContinuationOptions.OnAnyFinishedState);
            await tasks.SetHangfireJobIdAsync(task.Id, jobId);
            return (task.Id, jobId);
        }
        catch (Exception ex)
        {
            await tasks.FailAsync(task.Id, ex.Message);
            throw;
        }
    }

    private async Task<bool> CanUpdateDirectoryAsync()
    {
        await navigation.BuildAuthorizedSiteAsync(controllerName: "ContentManagement", actionName: "Directory");
        var permission = HttpContext.GetPermission();
        return permission.CanVisble && permission.CanUpdate;
    }

    private IActionResult NoPermission() =>
        StatusCode(StatusCodes.Status403Forbidden, new { message = "您沒有編輯目錄的權限。" });

    private IActionResult PageExpired() => BadRequest(new { message = "頁面已過期，請重新整理後再試。" });
}