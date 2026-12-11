using EtheriT.Coker.Core.Entity;

namespace EtheriT.Coker.Core.Models;

public sealed class WebsiteAiQuotaState : FullAuditedEntity
{
    public long FK_WebsiteId { get; set; }
    public decimal? Balance { get; set; }
    public decimal? WarningThreshold { get; set; }
    public DateTime? CalibratedAtUtc { get; set; }
    public string? CalibrationAccount { get; set; }
    public bool EstimateInvalid { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public DateTime? NextProbeAtUtc { get; set; }
    public DateTime? WarnedForCalibrationUtc { get; set; }
    public Guid Version { get; set; }
}

public sealed class WebsiteAiModelPrice : FullAuditedEntity
{
    public long FK_WebsiteId { get; set; }
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public decimal Input { get; set; }
    public decimal Output { get; set; }
    public decimal CacheRead { get; set; }
    public decimal CacheWrite { get; set; }
}

public sealed class WebsiteAiQuotaNotification
{
    public Guid Id { get; set; }
    public long FK_WebsiteId { get; set; }
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public DateTime? RetryAfterUtc { get; set; }
}
