using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models;

/// <summary>
/// 選單改過的舊路由名稱。前台找不到 /{org}/{舊名稱} 時，301 到這個選單目前的網址，
/// 避免客戶改網址後舊連結與搜尋排名失效。只記選單 Id，目的地永遠是選單「現在」的名稱，不會串成轉址鏈。
/// </summary>
public sealed class WebMenuRouteHistory : FullAuditedEntity
{
    public long FK_WebsiteId { get; set; }
    public long FK_WebMenuId { get; set; }
    [StringLength(50)] public string RouterName { get; set; } = "";
}
