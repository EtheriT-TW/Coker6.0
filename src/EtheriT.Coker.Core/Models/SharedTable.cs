using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models;

/// <summary>
/// 我的表格：多個頁面共用的表格。頁面只存 data-coker-table="Key" 的空殼，前台輸出時填入已發布的內容。
/// </summary>
public sealed class SharedTable : FullAuditedEntity
{
    public long FK_WebsiteId { get; set; }
    public Guid Key { get; set; }
    [StringLength(100)] public string Title { get; set; } = "";
    public string? SaveHtml { get; set; }
    // 只有 --ct- 開頭的樣式變數，不是完整的 CSS 規則。
    public string? SaveCss { get; set; }
    public string? Html { get; set; }
    public string? Css { get; set; }
    public DateTime? PublishedTime { get; set; }
    // 草稿比前台的內容新。
    public bool HasDraft { get; set; }
}
