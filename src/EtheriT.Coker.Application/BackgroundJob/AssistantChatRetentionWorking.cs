using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Hangfire;

namespace EtheriT.Coker.Application.BackgroundJob;

public sealed class AssistantChatRetentionWorking(CokerDbContext db, IOptions<AssistantChatRetentionOptions> options)
{
    [DisableConcurrentExecution(600)]
    public async Task CleanupExpiredAsync()
    {
        var now = DateTime.UtcNow;
        var cutoff = now.AddDays(-Math.Clamp(options.Value.ExecutionDays, 1, 3650));
        var size = Math.Clamp(options.Value.BatchSize, 1, 100);
        for (var batch = 0; batch < Math.Clamp(options.Value.MaxBatches, 1, 100); batch++)
        {
            // Project IDs only; never load attachment bodies during retention cleanup.
            var ids = await db.AssistantChatConversations.AsNoTracking()
                .Where(x => x.ExpiresAtUtc <= now && (x.ActiveUntilUtc == null || x.ActiveUntilUtc <= now))
                .OrderBy(x => x.ExpiresAtUtc).Select(x => x.Id).Take(size).ToArrayAsync();
            if (ids.Length == 0) break;
            var query = db.AssistantChatConversations.Where(x => ids.Contains(x.Id) && x.ExpiresAtUtc <= now &&
                (x.ActiveUntilUtc == null || x.ActiveUntilUtc <= now));
            if (db.Database.IsRelational()) await query.ExecuteDeleteAsync();
            else { db.RemoveRange(await query.ToListAsync()); await db.SaveChangesAsync(); }
        }
        // Workflow receipts use the conversation retention horizon. Products and media are never cascade-deleted.
        var operationCutoff = now.AddDays(-Math.Clamp(options.Value.ConversationDays, 1, 3650));
        for (var batch = 0; batch < Math.Clamp(options.Value.MaxBatches, 1, 100); batch++)
        {
            var query = db.AssistantProductOperations.Where(x => x.UpdatedAtUtc <= operationCutoff &&
                !db.AssistantChatConversations.Any(c => c.Id == x.ConversationId && (c.ExpiresAtUtc > now || c.ActiveUntilUtc > now)));
            var ids = await query.OrderBy(x => x.UpdatedAtUtc).Select(x => x.Id).Take(size).ToArrayAsync();
            if (ids.Length == 0) break;
            var expired = query.Where(x => ids.Contains(x.Id));
            if (db.Database.IsRelational()) await expired.ExecuteDeleteAsync();
            else { db.RemoveRange(await expired.ToListAsync()); await db.SaveChangesAsync(); }
        }
        for (var batch = 0; batch < Math.Clamp(options.Value.MaxBatches, 1, 100); batch++)
        {
            var ids = await db.AiMemoryEntries.AsNoTracking().Where(x => x.ScopeKind == 2 &&
                x.Feature == "assistant" && x.Category == "execution-log" && x.UpdatedAtUtc <= cutoff)
                .OrderBy(x => x.UpdatedAtUtc).Select(x => x.Id).Take(size).ToArrayAsync();
            if (ids.Length == 0) break;
            var query = db.AiMemoryEntries.Where(x => ids.Contains(x.Id) && x.ScopeKind == 2 &&
                x.Feature == "assistant" && x.Category == "execution-log" && x.UpdatedAtUtc <= cutoff);
            // Relational FK cascade removes immutable revisions too. InMemory needs explicit removal.
            if (db.Database.IsRelational()) await query.ExecuteDeleteAsync();
            else
            {
                db.RemoveRange(await db.AiMemoryRevisions.Where(x => ids.Contains(x.EntryId)).ToListAsync());
                db.RemoveRange(await query.ToListAsync());
                await db.SaveChangesAsync();
            }
        }
    }
}
