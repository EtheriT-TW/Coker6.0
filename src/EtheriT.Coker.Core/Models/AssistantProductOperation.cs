namespace EtheriT.Coker.Core.Models;

// Durable user-owned workflow, not AI knowledge or a permission grant.
public sealed class AssistantProductOperation
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public long WebsiteId { get; set; }
    public long UserId { get; set; }
    public Guid Revision { get; set; }
    public string State { get; set; } = "collecting";
    public string DataJson { get; set; } = "{}";
    public string PhotosJson { get; set; } = "[]";
    public string UploadedJson { get; set; } = "[]";
    public Guid PreviewRevision { get; set; }
    public Guid? ApprovedRevision { get; set; }
    public string PreviewText { get; set; } = "";
    public string Currency { get; set; } = "";
    public string SettingsHash { get; set; } = "";
    public DateTime? PreviewExpiresAtUtc { get; set; }
    public long? ProductId { get; set; }
    public bool CanvasSaved { get; set; }
    public Guid? LastRequestId { get; set; }
    public string LastReply { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
