namespace EtheriT.Coker.Core.Models;

// Transcript and bounded original attachments form one atomic retention/deletion unit.
public sealed class AssistantChatConversation
{
    public Guid Id { get; set; }
    public long WebsiteId { get; set; }
    public long UserId { get; set; }
    public string Title { get; set; } = "";
    public string TranscriptJson { get; set; } = "[]";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public Guid ConcurrencyToken { get; set; }
    public Guid? ActiveRequestId { get; set; }
    public DateTime? ActiveUntilUtc { get; set; }
}
