using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed class AiUsageRecorder(IServiceScopeFactory scopes, ILogger<AiUsageRecorder> logger)
{
    internal async Task RecordAsync(WebsiteAiSettings settings, string feature, int httpStatus, byte outcome, AiUsage? usage, TimeSpan duration)
    {
        try
        {
            if (settings.WebsiteId <= 0)
            {
                logger.LogWarning("AI usage was skipped because the website ID was missing.");
                return;
            }

            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
            db.AiUsageLogs.Add(new AiUsageLog
            {
                FK_WebsiteId = settings.WebsiteId,
                Feature = string.IsNullOrWhiteSpace(feature) ? AiUsageFeatures.Unknown : feature,
                Provider = settings.EffectiveProvider,
                Model = settings.Model,
                HttpStatus = httpStatus,
                Outcome = outcome,
                InputTokens = usage?.Input,
                OutputTokens = usage?.Output,
                CacheReadTokens = usage?.CacheRead,
                CacheWriteTokens = usage?.CacheWrite,
                ReasoningTokens = usage?.Reasoning,
                DurationMs = (int)Math.Min(duration.TotalMilliseconds, int.MaxValue),
                CreatedAtUtc = DateTime.UtcNow
            });
            // Intentionally bypass LoginUserData.SaveChanges(): background jobs have no signed-in user,
            // and this append-only table has no audit fields.
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning("AI usage could not be saved. WebsiteId={WebsiteId}, ErrorType={ErrorType}",
                settings.WebsiteId, ex.GetType().Name);
        }
    }
}
