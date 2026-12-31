using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models;

public enum UserGuideStatus
{
    下次再提醒 = 0,
    學過 = 1,
    不需要提醒 = 2
}

/// <summary>
/// 帳號的操作教學紀錄，決定第一次使用時要不要詢問。跟著帳號，不分網站；每個帳號的每種教學只有一筆。
/// </summary>
public sealed class UserGuideRecord : FullAuditedEntity
{
    public long FK_UserId { get; set; }
    [StringLength(50)] public string GuideKey { get; set; } = "";
    public UserGuideStatus Status { get; set; }
    // 下次再提醒時，到這個時間之後才再詢問。
    public DateTime? RemindTime { get; set; }
}
