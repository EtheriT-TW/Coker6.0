using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 頁面、文章、商品、檔案編輯畫面底下的舊網址對照；權限跟著各頁面原本的編輯權限。
[ApiController, Authorize, Route("api/[controller]/[action]")]
public sealed class OldUrlController(LoginUserData user, OldUrlEditor editor, NavigationProvider navigation,
    IArticleAppService articles, IWebMenuApplication menus, IAntiforgery antiforgery, ILogger<OldUrlController> logger) : ControllerBase
{
    private const string StateUnavailable = "無法讀取網站匯入對照，請確認站台 Upload 目錄與權限。";

    // rows 為 null＝不顯示這個區塊（站台沒有匯入過，或沒有編輯權限）。
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> List(long websiteId, OldUrlKind kind, long targetId)
    {
        if (!await CanEditAsync(websiteId, kind, targetId)) return Ok(new { rows = (object?)null });
        try
        {
            return Ok(new { rows = await editor.ListAsync(websiteId, kind, targetId, HttpContext.RequestAborted) });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read old URLs for site {WebsiteId}", websiteId);
            return StatusCode(503, new { message = StateUnavailable });
        }
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RequestToken(long websiteId, OldUrlKind kind, long targetId)
    {
        if (!await CanEditAsync(websiteId, kind, targetId)) return NoPermission();
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken, headerName = tokens.HeaderName });
    }

    // id 有值＝編輯那一筆，沒給＝新增。
    [HttpPost]
    public Task<IActionResult> Save(long websiteId, OldUrlKind kind, long targetId, long? id, SaveRequest input) =>
        SaveAsync(websiteId, kind, targetId, () => editor.SaveAsync(websiteId, kind, targetId, input.Url, id, HttpContext.RequestAborted));

    [HttpPost]
    public Task<IActionResult> Delete(long websiteId, OldUrlKind kind, long targetId, long id) =>
        SaveAsync(websiteId, kind, targetId, () => editor.DeleteAsync(websiteId, kind, targetId, id, HttpContext.RequestAborted));

    private async Task<IActionResult> SaveAsync(long websiteId, OldUrlKind kind, long targetId, Func<Task<OldUrlSaveResult>> save)
    {
        if (!await CanEditAsync(websiteId, kind, targetId)) return NoPermission();
        try
        {
            await antiforgery.ValidateRequestAsync(HttpContext);
            var result = await save();
            return result.Error == null ? Ok(new { warning = result.Warning }) : BadRequest(new { message = result.Error });
        }
        catch (AntiforgeryValidationException)
        {
            return BadRequest(new { message = "防偽驗證失敗。請確認使用 HTTPS 且瀏覽器允許本站 Cookie。" });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not save old URL for site {WebsiteId}", websiteId);
            return StatusCode(503, new { message = StateUnavailable });
        }
    }

    private async Task<bool> CanEditAsync(long websiteId, OldUrlKind kind, long targetId)
    {
        if (websiteId <= 0 || targetId <= 0 || websiteId != await user.GetWebsiteId()
            || !await user.CheckedWebSiteId(await user.GetUserId(), websiteId)) return false;
        // 不寫回目前頁面的權限快取，只查需要的頁面。
        var jobs = (await navigation.BuildAuthorizedSiteAsync(false)).Jobs;
        bool CanUpdate(string controller, string action) =>
            navigation.FindJob(jobs, controller, action) is { Enable: true, CanVisble: true, CanUpdate: true };
        return kind switch
        {
            OldUrlKind.Menu => CanUpdate("Page", "Index") && (await menus.GetEditorDetail(targetId)).Success,
            // 文章在目錄管理和文章管理都能編輯，另外還要有這篇文章的儲存權限。
            OldUrlKind.Article => (CanUpdate("ContentManagement", "Directory") || CanUpdate("ContentManagement", "Article"))
                && (await articles.GetDataOne(targetId))?.CanSave == true,
            OldUrlKind.Product => CanUpdate("ProductManagement", "ProductList"),
            OldUrlKind.File => CanUpdate("FileManagement", "Index"),
            _ => false
        };
    }

    private IActionResult NoPermission() =>
        StatusCode(StatusCodes.Status403Forbidden, new { message = "您沒有編輯的權限，或目前站台已切換。" });

    public sealed record SaveRequest(string? Url);
}
