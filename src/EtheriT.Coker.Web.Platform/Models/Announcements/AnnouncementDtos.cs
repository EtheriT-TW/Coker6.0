using EtheriT.Coker.Application.Shared.Dto.enumType;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Web.Platform.Models.Announcements;

// ───────────────────────── 回傳 ─────────────────────────

public sealed record AnnouncementListItemDto(
    long Id,
    string Title,
    DateTime PublishDate,
    DateTime CreationTime,
    DateTime? LastModificationTime,
    SystemAnnouncementStatusEnum Status);

public sealed record AnnouncementDetailDto(
    long Id,
    string Title,
    string Content,
    DateTime PublishDate,
    SystemAnnouncementStatusEnum Status,
    bool UseHtmlSource);

// ───────────────────────── 送出 ─────────────────────────

public sealed class AnnouncementSaveRequest
{
    [Required(ErrorMessage = "請輸入標題。")]
    [StringLength(100, ErrorMessage = "標題不可超過 100 個字元。")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "請輸入公告內容。")]
    [StringLength(200000, ErrorMessage = "公告內容過長，請精簡後再儲存。")]
    public string Content { get; set; } = string.Empty;

    [Required(ErrorMessage = "請選擇發布日期。")]
    public DateTime? PublishDate { get; set; }

    [Required(ErrorMessage = "請選擇狀態。")]
    [EnumDataType(typeof(SystemAnnouncementStatusEnum), ErrorMessage = "狀態不正確。")]
    public SystemAnnouncementStatusEnum? Status { get; set; }

    /// <summary>true＝以 HTML 原始碼模式編寫；沒傳視為可視化。</summary>
    public bool UseHtmlSource { get; set; }
}
