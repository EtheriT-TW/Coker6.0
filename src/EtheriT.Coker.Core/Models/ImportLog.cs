using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models
{
    // 網站匯入、文章匯入遇到的問題，一個問題一筆；同一次匯入用 FK_BackgroundTaskId 歸在一起。
    public class ImportLog : FullAuditedEntity
    {
        public long FK_WebsiteId { get; set; }
        public long FK_UserId { get; set; }
        public long FK_BackgroundTaskId { get; set; }
        public BackgroundTaskTypeEnum Type { get; set; }
        public ImportLogLevelEnum Level { get; set; }

        // 匯入來源：舊站網址或 Excel 檔名
        [StringLength(255)]
        public string SourceName { get; set; } = "";

        [StringLength(50)]
        public string Stage { get; set; } = "";

        [StringLength(255)]
        public string? Subject { get; set; }

        [StringLength(1000)]
        public string Message { get; set; } = "";

        // 發生問題的舊站頁面網址（文章匯入沒有）
        [StringLength(1000)]
        public string? PageUrl { get; set; }

        // 完整例外，只給系統人員看
        public string? Detail { get; set; }
    }
}
