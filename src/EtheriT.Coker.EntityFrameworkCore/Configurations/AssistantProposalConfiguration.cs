using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace EtheriT.Coker.EntityFrameworkCore.Configurations;

public sealed class AssistantProposalConfiguration : IEntityTypeConfiguration<AssistantProposal>
{
    public void Configure(EntityTypeBuilder<AssistantProposal> b)
    {
        b.ToTable("AssistantProposals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.Property(x => x.Tool).HasMaxLength(64).IsUnicode(false).IsRequired();
        b.Property(x => x.Feature).HasMaxLength(100).IsUnicode(false).IsRequired();
        b.Property(x => x.State).HasMaxLength(24).IsUnicode(false).IsRequired();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.UserMessage).HasMaxLength(4000).IsRequired();
        b.Property(x => x.Provider).HasMaxLength(24).IsUnicode(false).IsRequired();
        b.Property(x => x.Model).HasMaxLength(150).IsUnicode(false).IsRequired();
        b.Property(x => x.ItemsJson).IsRequired();
        b.Property(x => x.TraceJson).IsRequired();
        b.HasIndex(x => new { x.WebsiteId, x.UserId, x.CreatedAtUtc });
        b.HasIndex(x => new { x.ConversationId, x.RequestId });
        b.HasOne<Website>().WithMany().HasForeignKey(x => x.WebsiteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
