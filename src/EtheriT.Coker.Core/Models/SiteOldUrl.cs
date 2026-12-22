using EtheriT.Coker.Core.Entity;

namespace EtheriT.Coker.Core.Models;

public enum OldUrlKind { Menu, Article, Product, File }

public sealed class SiteOldUrl : FullAuditedEntity
{
    public long FK_WebsiteId { get; set; }
    public string OriginalUrl { get; set; } = "";
    public string MatchKey { get; set; } = "";
    public string Hash { get; set; } = "";
    public string? DetailHash { get; set; }
    public OldUrlKind Kind { get; set; }
    public long TargetId { get; set; }
    public long? ListMenuId { get; set; }
    // 在編輯畫面新增或刪除過；目的地還在時，重新匯入不會改回來。
    public bool IsManual { get; set; }
}
