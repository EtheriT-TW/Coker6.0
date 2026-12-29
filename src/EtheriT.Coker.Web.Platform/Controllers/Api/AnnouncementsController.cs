using EtheriT.Coker.Application.Shared.Announcement;
using EtheriT.Coker.Authentication.Backoffice;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Platform.Models.Announcements;
using EtheriT.Coker.Web.Platform.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.Platform.Controllers.Api;

// 系統公告：全系統共用（沒有 FK_WebsiteId），所有客戶後台看到同一批。
// 不提供 DELETE（使用者決定）。編輯不會讓公告重新變成未讀：未讀狀態存在後台使用者的瀏覽器。
[ApiController]
[Route("api/announcements")]
[Authorize(Policy = BackofficeAuthorizationPolicies.PlatformDataManagement)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AnnouncementsController(
    CokerDbContext db,
    PlatformAuditor auditor,
    AnnouncementImageStore images) : ControllerBase
{
    private const int ContentMaxLength = 200000;

    [HttpGet]
    public async Task<List<AnnouncementListItemDto>> GetList()
    {
        return await db.SystemAnnouncements
            .AsNoTracking()
            .Where(SystemAnnouncementVisibility.Platform)
            .OrderByDescending(item => item.PublishDate)
            .ThenByDescending(item => item.Id)
            .Select(item => new AnnouncementListItemDto(
                item.Id,
                item.Title,
                item.PublishDate,
                item.CreationTime,
                item.LastModificationTime,
                item.Status))
            .ToListAsync(HttpContext.RequestAborted);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<AnnouncementDetailDto>> GetDetail(long id)
    {
        var detail = await db.SystemAnnouncements
            .AsNoTracking()
            .Where(SystemAnnouncementVisibility.Platform).Where(item => item.Id == id)
            .Select(item => new AnnouncementDetailDto(item.Id, item.Title, item.Content, item.PublishDate, item.Status, item.UseHtmlSource))
            .FirstOrDefaultAsync(HttpContext.RequestAborted);

        return detail is null ? NotFound() : detail;
    }

    [HttpPost]
    public async Task<ActionResult<AnnouncementDetailDto>> Create(AnnouncementSaveRequest request)
    {
        var content = await ValidateContentAsync(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        images.Renew(content);
        var announcement = new SystemAnnouncement();
        Apply(request, content, announcement);
        // 新增時最後編輯＝建立當下，清單「最後編輯」欄才不會是空的
        announcement.LastModifierUserId = await auditor.GetCurrentUserIdAsync(HttpContext.RequestAborted);
        announcement.LastModificationTime = DateTime.Now;
        db.SystemAnnouncements.Add(announcement);
        await auditor.SaveChangesAsync(HttpContext.RequestAborted);

        return ToDetail(announcement);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<AnnouncementDetailDto>> Update(long id, AnnouncementSaveRequest request)
    {
        var announcement = await db.SystemAnnouncements
            .Where(SystemAnnouncementVisibility.Platform).FirstOrDefaultAsync(item => item.Id == id, HttpContext.RequestAborted);
        if (announcement is null)
            return NotFound();

        var content = await ValidateContentAsync(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        images.Renew(announcement.Content);
        images.Renew(content);
        Apply(request, content, announcement);
        await auditor.SaveChangesAsync(HttpContext.RequestAborted);

        return ToDetail(announcement);
    }

    /// <summary>上傳公告圖片，回傳寫進內容的相對網址。</summary>
    [HttpPost("images")]
    [RequestSizeLimit(AnnouncementImageStore.MaxBytes + 1024 * 1024)]
    public async Task<ActionResult<AnnouncementImageDto>> UploadImage(IFormFile file)
    {
        using var stream = new MemoryStream();
        await file.CopyToAsync(stream, HttpContext.RequestAborted);
        try
        {
            return new AnnouncementImageDto(await images.SaveAsync(stream.ToArray(), HttpContext.RequestAborted));
        }
        catch (AnnouncementImageException exception)
        {
            ModelState.AddModelError(nameof(file), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>回傳可存檔的內容：內嵌圖片轉成檔案，再清理 HTML；有問題時寫入 ModelState。</summary>
    private async Task<string> ValidateContentAsync(AnnouncementSaveRequest request)
    {
        try
        {
            var html = await images.StoreInlineImagesAsync(request.Content, HttpContext.RequestAborted);
            var result = AnnouncementHtml.Sanitize(html);
            foreach (var error in result.ImageErrors)
                ModelState.AddModelError(nameof(request.Content), error);

            if (result.ImageErrors.Count == 0 && !AnnouncementHtml.HasVisibleContent(result.Content))
                ModelState.AddModelError(nameof(request.Content), "請輸入公告內容。");
            if (result.Content.Length > ContentMaxLength)
                ModelState.AddModelError(nameof(request.Content), "公告內容過長，請精簡後再儲存。");
            return result.Content;
        }
        catch (AnnouncementImageException exception)
        {
            ModelState.AddModelError(nameof(request.Content), exception.Message);
            return string.Empty;
        }
    }

    private static void Apply(AnnouncementSaveRequest request, string content, SystemAnnouncement announcement)
    {
        announcement.Title = request.Title.Trim();
        announcement.Content = content;
        announcement.PublishDate = request.PublishDate!.Value.Date;
        announcement.Status = request.Status!.Value;
        announcement.UseHtmlSource = request.UseHtmlSource;
    }

    private static AnnouncementDetailDto ToDetail(SystemAnnouncement announcement) =>
        new(announcement.Id, announcement.Title, announcement.Content, announcement.PublishDate, announcement.Status,
            announcement.UseHtmlSource);

}
