using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EtheriT.Coker.EntityFrameworkCore.Configurations;

public sealed class AssistantChatConversationConfiguration : IEntityTypeConfiguration<AssistantChatConversation>
{
    public void Configure(EntityTypeBuilder<AssistantChatConversation> b)
    {
        b.ToTable("AssistantChatConversations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Title).HasMaxLength(120).IsRequired();
        b.Property(x => x.TranscriptJson).IsRequired();
        b.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
        b.HasIndex(x => new { x.WebsiteId, x.UserId, x.UpdatedAtUtc });
        b.HasIndex(x => x.ExpiresAtUtc);
        b.HasOne<Website>().WithMany().HasForeignKey(x => x.WebsiteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
