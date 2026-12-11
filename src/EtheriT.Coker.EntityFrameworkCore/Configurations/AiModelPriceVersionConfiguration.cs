using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EtheriT.Coker.EntityFrameworkCore.Configurations;

public sealed class AiModelPriceVersionConfiguration : IEntityTypeConfiguration<AiModelPriceVersion>
{
    public void Configure(EntityTypeBuilder<AiModelPriceVersion> builder)
    {
        builder.Property(x => x.Provider).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(150).IsRequired();
        builder.Property(x => x.SourceUrl).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Input).HasPrecision(19, 8);
        builder.Property(x => x.Output).HasPrecision(19, 8);
        builder.Property(x => x.CacheRead).HasPrecision(19, 8);
        builder.Property(x => x.CacheWrite).HasPrecision(19, 8);
        builder.HasIndex(x => new { x.Provider, x.Model, x.EffectiveAtUtc }).IsUnique()
            .HasFilter("[FK_WebsiteId] IS NULL");
        builder.HasIndex(x => new { x.FK_WebsiteId, x.Provider, x.Model, x.EffectiveAtUtc }).IsUnique()
            .HasFilter("[FK_WebsiteId] IS NOT NULL");
        builder.HasOne<Website>().WithMany().HasForeignKey(x => x.FK_WebsiteId);
    }
}
