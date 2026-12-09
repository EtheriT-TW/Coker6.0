using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace EtheriT.Coker.EntityFrameworkCore.Configurations;

public sealed class AssistantProductOperationConfiguration : IEntityTypeConfiguration<AssistantProductOperation>
{
    public void Configure(EntityTypeBuilder<AssistantProductOperation> b)
    {
        b.ToTable("AssistantProductOperations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.Property(x => x.State).HasMaxLength(24).IsUnicode(false);
        b.Property(x => x.Currency).HasMaxLength(12).IsUnicode(false);
        b.Property(x => x.SettingsHash).HasMaxLength(64).IsUnicode(false);
        b.Property(x => x.DataJson).IsRequired();
        b.Property(x => x.PhotosJson).IsRequired();
        b.Property(x => x.UploadedJson).IsRequired();
        b.Property(x => x.PreviewText).IsRequired();
        b.Property(x => x.LastReply).IsRequired();
        b.HasIndex(x => new { x.ConversationId, x.WebsiteId, x.UserId, x.CreatedAtUtc });
        b.HasIndex(x => new { x.WebsiteId, x.ProductId });
        b.HasOne<Website>().WithMany().HasForeignKey(x => x.WebsiteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        // No cascade to conversations: deleting chat must not erase a completed creation receipt.
    }
}
