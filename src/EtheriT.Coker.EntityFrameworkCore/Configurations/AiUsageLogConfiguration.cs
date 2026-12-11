using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EtheriT.Coker.EntityFrameworkCore.Configurations;

public sealed class AiUsageLogConfiguration : IEntityTypeConfiguration<AiUsageLog>
{
    public void Configure(EntityTypeBuilder<AiUsageLog> builder)
    {
        builder.Property(x => x.Feature).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Provider).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => new { x.FK_WebsiteId, x.CreatedAtUtc });
    }
}
