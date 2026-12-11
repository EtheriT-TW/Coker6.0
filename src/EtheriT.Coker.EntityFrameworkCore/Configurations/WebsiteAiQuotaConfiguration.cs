using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.EntityFrameworkCore.Configurations;

internal static class WebsiteAiQuotaConfiguration
{
    internal static void Configure(ModelBuilder modelBuilder)
    {
        var state = modelBuilder.Entity<WebsiteAiQuotaState>();
        state.HasIndex(x => x.FK_WebsiteId).IsUnique().HasFilter("[IsDeleted] = 0");
        state.Property(x => x.Balance).HasPrecision(19, 8);
        state.Property(x => x.WarningThreshold).HasPrecision(19, 8);
        state.Property(x => x.CalibrationAccount).HasMaxLength(64);
        state.Property(x => x.SuspensionReason).HasMaxLength(30);
        state.Property(x => x.Version).IsConcurrencyToken();
        state.HasIndex(x => x.SuspendedAtUtc);
        state.HasOne<Website>().WithMany().HasForeignKey(x => x.FK_WebsiteId);

        var price = modelBuilder.Entity<WebsiteAiModelPrice>();
        price.Property(x => x.Provider).HasMaxLength(20);
        price.Property(x => x.Model).HasMaxLength(150);
        price.Property(x => x.LastModificationTime).IsConcurrencyToken();
        price.Property(x => x.Input).HasPrecision(19, 8);
        price.Property(x => x.Output).HasPrecision(19, 8);
        price.Property(x => x.CacheRead).HasPrecision(19, 8);
        price.Property(x => x.CacheWrite).HasPrecision(19, 8);
        price.HasIndex(x => new { x.FK_WebsiteId, x.Provider, x.Model }).IsUnique().HasFilter("[IsDeleted] = 0");
        price.HasOne<Website>().WithMany().HasForeignKey(x => x.FK_WebsiteId);

        var notice = modelBuilder.Entity<WebsiteAiQuotaNotification>();
        notice.Property(x => x.Subject).HasMaxLength(150);
        notice.HasIndex(x => new { x.SentAtUtc, x.RetryAfterUtc });
        notice.HasOne<Website>().WithMany().HasForeignKey(x => x.FK_WebsiteId);
    }
}
