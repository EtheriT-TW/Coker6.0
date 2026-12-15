using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models;

public sealed class SecurityInventoryRecord
{
    public long Id { get; set; }
    [MaxLength(100)] public string ServerId { get; set; } = "";
    [MaxLength(64)] public string Fingerprint { get; set; } = "";
    public string SnapshotJson { get; set; } = "";
    public DateTime CollectedAtUtc { get; set; }
    public DateTime LastReportedAtUtc { get; set; }
    public string? LastError { get; set; }
}

public sealed class SecurityScan
{
    public long Id { get; set; }
    public long? RequestedBy { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Queued";
    public string Summary { get; set; } = "等待檢查";
    // One durable slot shared by all APs and manual/scheduled triggers.
    [MaxLength(40)] public string? ActiveKey { get; set; }
}

public sealed class SecurityFinding
{
    [MaxLength(30)] public string AssessmentKind { get; set; } = "";
    public bool IsClosed { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public string? CloseReason { get; set; }
    public DateTime? EvaluatedAtUtc { get; set; }
    public string? FixedVersions { get; set; }
    public string? FixKnowledgeBases { get; set; }
    public bool NotificationEligible { get; set; }
    public long Id { get; set; }
    [MaxLength(64)] public string FindingKey { get; set; } = "";
    [MaxLength(100)] public string ServerId { get; set; } = "";
    [MaxLength(50)] public string Cve { get; set; } = "";
    public string Title { get; set; } = "";
    public string Product { get; set; } = "";
    public string Severity { get; set; } = "";
    public string Assessment { get; set; } = "待確認：公告符合產品範圍，尚未核對修補狀態";
    public string SourceUrl { get; set; } = "";
    public DateTime SourceUpdatedAtUtc { get; set; }
    public DateTime LastSeenAtUtc { get; set; }
    public DateTime? NotifiedAtUtc { get; set; }
    public long ScanId { get; set; }
    public string Revision { get; set; } = "";
}

public sealed class SecurityFindingEvent
{
    public long Id { get; set; }
    public long FindingId { get; set; }
    public SecurityFinding Finding { get; set; } = null!;
    public long ScanId { get; set; }
    public DateTime AtUtc { get; set; }
    public bool IsClosed { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class SecuritySourceDocument
{
    [MaxLength(30)] public string Id { get; set; } = "";
    public DateTime RevisionAtUtc { get; set; }
    public string Json { get; set; } = "";
}
