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
public sealed class AnnouncementsController(CokerDbContext db, PlatformAuditor auditor) : ControllerBase
{
    [HttpGet]
    public async Task<List<AnnouncementListItemDto>> GetList()
    {
        var systemUser = await IsSystemUserAsync();
        return await db.SystemAnnouncements
            .AsNoTracking()
            .Where(item => !item.IsDeleted && (!item.SystemAdministratorsOnly || systemUser))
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
        var systemUser = await IsSystemUserAsync();
        var detail = await db.SystemAnnouncements
            .AsNoTracking()
            .Where(item => item.Id == id && !item.IsDeleted && (!item.SystemAdministratorsOnly || systemUser))
            .Select(item => new AnnouncementDetailDto(item.Id, item.Title, item.Content, item.PublishDate, item.Status, item.UseHtmlSource))
            .FirstOrDefaultAsync(HttpContext.RequestAborted);

        return detail is null ? NotFound() : detail;
    }

    [HttpPost]
    public async Task<ActionResult<AnnouncementDetailDto>> Create(AnnouncementSaveRequest request)
    {
        var content = ValidateContent(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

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
            .FirstOrDefaultAsync(item => item.Id == id && !item.IsDeleted, HttpContext.RequestAborted);
        if (announcement is null)
            return NotFound();
        if (announcement.SystemAdministratorsOnly && !await IsSystemUserAsync()) return Forbid();

        var content = ValidateContent(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        Apply(request, content, announcement);
        await auditor.SaveChangesAsync(HttpContext.RequestAborted);

        return ToDetail(announcement);
    }

    /// <summary>回傳清理後的內容；清理後沒有文字時寫入 ModelState。</summary>
    private string ValidateContent(AnnouncementSaveRequest request)
    {
        var content = AnnouncementHtml.Sanitize(request.Content);
        if (!AnnouncementHtml.HasVisibleContent(content))
            ModelState.AddModelError(nameof(request.Content), "請輸入公告內容。");
        return content;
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

    private async Task<bool> IsSystemUserAsync()
    {
        var userId = await auditor.GetCurrentUserIdAsync(HttpContext.RequestAborted);
        return await db.MappingUserAndRoles.AnyAsync(x => x.UserId == userId && !x.IsDeleted
            && x.Role != null && !x.Role.IsDeleted
            && x.Role.Type == EtheriT.Coker.Application.Shared.Dto.enumType.RoleTypeEnum.系統維護,
            HttpContext.RequestAborted);
    }
}
