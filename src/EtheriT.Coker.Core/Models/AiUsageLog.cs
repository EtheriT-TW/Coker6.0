namespace EtheriT.Coker.Core.Models;

public sealed class AiUsageLog
{
    public long Id { get; set; }
    public long FK_WebsiteId { get; set; }
    public string Feature { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public int HttpStatus { get; set; }
    public byte Outcome { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public int? CacheReadTokens { get; set; }
    public int? CacheWriteTokens { get; set; }
    public int? ReasoningTokens { get; set; }
    public int DurationMs { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    public const byte Completed = 1;
    public const byte NoUsableContent = 2;
    public const byte Canceled = 3;
}
