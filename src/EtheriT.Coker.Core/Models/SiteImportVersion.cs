using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models
{
    public enum SiteImportVersionKind
    {
        Import = 1,
        Clear = 2,
        Restore = 3
    }

    // 網站匯入的一個版本。清除與還原也各記一個版本，所以按錯時能再退回來。
    public class SiteImportVersion : FullAuditedEntity
    {
        public long FK_WebsiteId { get; set; }
        public long? FK_BackgroundTaskId { get; set; }
        public SiteImportVersionKind Kind { get; set; }

        [StringLength(2048)]
        public string? SourceUrl { get; set; }

        [StringLength(200)]
        public string? Note { get; set; }

        // 這個版本開始前的 _crawl/import-state.json；null＝當時沒有匯入資料。
        public string? StateJson { get; set; }
    }

    // 版本改過的一筆資料。只會往後新增，還原就是從最新的往回套用 BeforeJson。
    public class SiteImportChange
    {
        public long Id { get; set; }
        public long FK_VersionId { get; set; }
        public long FK_WebsiteId { get; set; }

        [StringLength(100)]
        public string EntityName { get; set; } = "";
        public long EntityId { get; set; }
        // 主鍵不是 Id 的資料（FileBind 用 Guid）記在這裡；其他為 null。
        public Guid? EntityGuid { get; set; }
        public bool IsCreated { get; set; }

        // 欄位名稱 → 值。新建的沒有 BeforeJson。
        public string? BeforeJson { get; set; }
        public string AfterJson { get; set; } = "{}";
    }
}
