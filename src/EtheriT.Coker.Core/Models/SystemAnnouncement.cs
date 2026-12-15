using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models
{
    public static class SystemAnnouncementVisibility
    {
        public static System.Linq.Expressions.Expression<Func<SystemAnnouncement, bool>> Platform =>
            item => !item.IsDeleted && !item.SystemAdministratorsOnly && item.SecurityCve == null;
    }
    /// <summary>
    /// 系統公告：Platform 發布、所有客戶後台共用同一批。
    /// 刻意沒有 FK_WebsiteId（不是單一站台的資料）。
    /// </summary>
    public class SystemAnnouncement : FullAuditedEntity
    {
        public bool SystemAdministratorsOnly { get; set; }
        [StringLength(50)] public string? SecurityCve { get; set; }
        [StringLength(64)] public string? SecurityFingerprint { get; set; }
        [StringLength(100)]
        public string Title { get; set; } = string.Empty;       // 標題
        public string Content { get; set; } = string.Empty;     // 富文字內容（已在 Platform 存檔時清理）
        public DateTime PublishDate { get; set; }               // 發布日期（只顯示，不控制上下架）
        public SystemAnnouncementStatusEnum Status { get; set; } = SystemAnnouncementStatusEnum.草稿; // 只有發佈會出現在客戶後台
        public bool UseHtmlSource { get; set; }                 // Platform 是否以 HTML 原始碼模式編寫（下次打開直接進原始碼模式，避免被可視化編輯器改寫）
    }
}
