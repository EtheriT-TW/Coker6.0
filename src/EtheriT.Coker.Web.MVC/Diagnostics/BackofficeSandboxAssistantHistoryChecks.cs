using System.Text;
using System.Text.Json;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AssistantHistoryContracts(BackofficeSandbox box)
    {
        const long site = 999000001, person = 999000001;
        var options = Options.Create(new AssistantChatRetentionOptions { BatchSize = 2, MaxBatches = 1 });
        var factory = box.Services.GetRequiredService<IServiceScopeFactory>();
        var store = new AssistantConversationStore(factory, options);
        async Task Reject(Func<Task> action, int status)
        {
            try { await action(); }
            catch (AssistantHistoryException ex) when (ex.Status == status) { return; }
            throw new InvalidOperationException("History must reject this scope, revision or request state.");
        }
        var id = Guid.NewGuid();
        await store.Create(site, person, id, "機油商品規劃", default);
        var created = await store.Get(site, person, id, default);
        Require(created.Turns.Length == 0 && created.Row.ExpiresAtUtc > DateTime.UtcNow.AddDays(89),
            "New history has a bounded ninety-day expiration and no fabricated messages.");
        await Reject(async () => { await store.Get(site + 1, person, id, default); }, 404);
        await Reject(async () => { await store.Get(site, person + 1, id, default); }, 404);
        await Reject(() => store.Delete(site, person + 1, id, default), 404);
        Require((await store.List(site + 1, person, 1, default)).Items.Length == 0 &&
            (await store.List(site, person + 1, 1, default)).Items.Length == 0, "History list must filter owner and site before paging.");
        using var pixel = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, 2, 2);
        AssistantAttachment[] files = [new("商品.txt", "text/plain", Convert.ToBase64String(Encoding.UTF8.GetBytes("機油規格"))),
            new("商品.png", "image/png", Convert.ToBase64String(pixel.ToByteArray(ImageMagick.MagickFormat.Png)))];
        var prepared = AssistantAttachments.Prepare(new("user", "幫我規劃"), files);
        Require((await store.Get(site, person, id, default)).Row.ExpiresAtUtc == created.Row.ExpiresAtUtc,
            "Opening history must not extend its retention period.");
        var request = Guid.NewGuid();
        var lease = await store.Begin(site, person, id, request, "幫我規劃", prepared, files, created.Row.ConcurrencyToken, default);
        Require(lease.Messages.Length == 1 && lease.Messages[0].Images?.Count == 1 && lease.Messages[0].Text.Contains("機油規格"),
            "The model context must contain the extracted document and original image.");
        var active = await store.Get(site, person, id, default);
        await Reject(async () => { await store.Begin(site, person, id, Guid.NewGuid(), "幫我規劃", prepared, files, active.Row.ConcurrencyToken, default); }, 409);
        var version = await store.Finish(site, person, lease, "先整理商品與特色。", default);
        var restarted = new AssistantConversationStore(factory, options);
        var saved = await restarted.Get(site, person, id, default);
        Require(saved.Turns.Single().Reply == "先整理商品與特色。" && saved.Turns.Single().Files.Select(x => x.Base64Data).SequenceEqual(files.Select(x => x.Base64Data)),
            "A new service instance must restore the complete reply and original attachment bytes from the database.");
        var replay = await restarted.Begin(site, person, id, request, "幫我規劃", prepared, files, created.Row.ConcurrencyToken, default);
        Require(replay.CachedReply == "先整理商品與特色。" && (await restarted.Get(site, person, id, default)).Turns.Length == 1,
            "A completed request must return its saved reply without appending another turn or calling a model.");
        var changed = AssistantAttachments.Prepare(new("user", "不同內容"), files);
        await Reject(async () => { await store.Begin(site, person, id, request, "不同內容", changed, files, version, default); }, 409);
        await Reject(async () => { await store.Begin(site, person, id, Guid.NewGuid(), "幫我規劃", prepared, files, created.Row.ConcurrencyToken, default); }, 409);
        var question = AssistantAttachments.Prepare(new("user", "繼續"), null);
        var nextRequest = Guid.NewGuid();
        var second = await store.Begin(site, person, id, nextRequest, "繼續", question, null, version, default);
        Require(second.Messages.Length == 3 && second.Messages[0].Images?.Single().Base64Data == files[1].Base64Data &&
            second.Messages[1].Text == saved.Turns[0].Reply, "Follow-up context must come from saved server history including images.");
        var failureVersion = await store.Finish(site, person, second, null, default);
        Require((await store.Get(site, person, id, default)).Turns.Last().Reply == null,
            "Failed generation must preserve the unfinished question for restoration.");
        var retry = await store.Begin(site, person, id, nextRequest, "繼續", question, null, failureVersion, default);
        await store.Finish(site, person, retry, "接續回答。", default);
        Require((await store.Get(site, person, id, default)).Turns.Length == 2, "Retry must replace the unfinished draft, not duplicate it.");
        await store.Delete(site, person, id, default);
        await Reject(async () => { await store.Get(site, person, id, default); }, 404);
        using (var scope = factory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
            Require(!await db.AssistantChatConversations.AnyAsync(x => x.Id == id), "Deletion must atomically remove the conversation and embedded originals.");
        }
        var removed = Guid.NewGuid();
        await store.Create(site, person, removed, "刪除中的對話", default);
        var before = await store.Get(site, person, removed, default);
        var running = await store.Begin(site, person, removed, Guid.NewGuid(), "繼續", question, null, before.Row.ConcurrencyToken, default);
        await store.Delete(site, person, removed, default);
        await Reject(async () => { await store.Finish(site, person, running, "延遲回答", default); }, 404);

        var expiredIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var activeId = Guid.NewGuid(); var recentId = Guid.NewGuid();
        foreach (var rowId in expiredIds.Append(activeId).Append(recentId)) await store.Create(site, person, rowId, "到期檢查", default);
        var memory = box.Services.GetRequiredService<IAiMemoryStore>();
        var oldKey = new string('a', 64); var recentKey = new string('b', 64);
        var runScope = new AiMemoryScope(2, site, person, "assistant", "execution-log");
        await memory.WriteAsync(runScope, oldKey, "{}", null, person);
        await memory.WriteAsync(runScope, recentKey, "{}", null, person);
        await memory.WriteAsync(AssistantConversationStyle.Scope(site), AssistantConversationStyle.MemoryKey, "{}", null, person);
        await memory.WriteAsync(AssistantPreference.PersonalScope(site, person), AssistantPreference.Key, "{}", null, person);
        await memory.WriteAsync(AssistantPreference.SystemScope, AssistantPreference.Key, "{}", null, person);
        await memory.WriteAsync(new(0, null, null, "canvas", "source"), new string('c', 64), "{}", null, person);
        using (var scope = factory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
            foreach (var row in await db.AssistantChatConversations.Where(x => expiredIds.Contains(x.Id) || x.Id == activeId).ToListAsync())
            { row.ExpiresAtUtc = DateTime.UtcNow.AddDays(-1); row.TranscriptJson = saved.Row.TranscriptJson; }
            var inFlight = await db.AssistantChatConversations.SingleAsync(x => x.Id == activeId);
            inFlight.ActiveUntilUtc = DateTime.UtcNow.AddMinutes(5);
            foreach (var entry in await db.AiMemoryEntries.Where(x => x.MemoryKey != recentKey).ToListAsync()) entry.UpdatedAtUtc = DateTime.UtcNow.AddDays(-31);
            await db.SaveChangesAsync();
            Require((await new AiObservationService(db, options).Runs(site, person, 1, default)).Total == 1,
                "Expired execution metadata must be hidden before cleanup runs.");
            await Reject(async () => { await store.Get(site, person, expiredIds[0], default); }, 404);
            Require((await store.List(site, person, 1, default)).Items.Length == 1, "Expired history must disappear before physical cleanup.");
            var oldOperation = new AssistantProductOperation { Id = Guid.NewGuid(), ConversationId = expiredIds[0], WebsiteId = site, UserId = person,
                Revision = Guid.NewGuid(), State = "completed", ProductId = 123, UpdatedAtUtc = DateTime.UtcNow.AddDays(-3660), CreatedAtUtc = DateTime.UtcNow.AddDays(-3660) };
            var liveOperation = new AssistantProductOperation { Id = Guid.NewGuid(), ConversationId = activeId, WebsiteId = site, UserId = person,
                Revision = Guid.NewGuid(), UpdatedAtUtc = DateTime.UtcNow.AddDays(-3660), CreatedAtUtc = DateTime.UtcNow.AddDays(-3660) };
            db.AssistantProductOperations.AddRange(oldOperation, liveOperation);
            await db.SaveChangesAsync();
            var job = new AssistantChatRetentionWorking(db, options);
            await job.CleanupExpiredAsync();
            Require(!await db.AssistantProductOperations.AsNoTracking().AnyAsync(x => x.Id == oldOperation.Id) &&
                await db.AssistantProductOperations.AsNoTracking().AnyAsync(x => x.Id == liveOperation.Id),
                "Expired orphan product receipts must be cleaned while live conversation leases retain their operations; business products are never part of this cleanup.");
            Require(await db.AssistantChatConversations.AsNoTracking().CountAsync(x => expiredIds.Contains(x.Id)) == 1,
                "Cleanup must honor the configured batch limit.");
            await job.CleanupExpiredAsync();
            Require(!await db.AssistantChatConversations.AsNoTracking().AnyAsync(x => expiredIds.Contains(x.Id)) &&
                await db.AssistantChatConversations.AsNoTracking().AnyAsync(x => x.Id == activeId) &&
                await db.AssistantChatConversations.AsNoTracking().AnyAsync(x => x.Id == recentId),
                "Cleanup must delete expired originals while retaining active leases and recent history.");
            Require(!await db.AiMemoryEntries.AsNoTracking().AnyAsync(x => x.Category == "execution-log" && x.MemoryKey == oldKey) &&
                await db.AiMemoryEntries.AsNoTracking().AnyAsync(x => x.Category == "execution-log" && x.MemoryKey == recentKey) &&
                await db.AiMemoryEntries.AsNoTracking().CountAsync(x => x.Category != "execution-log") == 4 &&
                await db.AiMemoryRevisions.AsNoTracking().CountAsync() == 5,
                "Thirty-day execution cleanup must remove revisions and preserve all site, personal, system and source preferences.");
        }
        var entity = box.Db.Model.FindEntityType(typeof(AssistantChatConversation))!;
        Require(entity.FindProperty(nameof(AssistantChatConversation.ConcurrencyToken))!.IsConcurrencyToken &&
            entity.GetIndexes().Any(x => x.Properties.Select(p => p.Name).SequenceEqual(new[] { "WebsiteId", "UserId", "UpdatedAtUtc" })),
            "History model must have concurrency protection and an owner/site paging index.");
        await AssistantHistorySearchContracts(box);
    }

    private static async Task AssistantHistorySearchContracts(BackofficeSandbox box)
    {
        const long site = 999000001, person = 999000001;
        var store = new AssistantConversationStore(box.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AssistantChatRetentionOptions()));
        var marker = "搜尋" + Guid.NewGuid().ToString("N");
        var literal = marker + "%_[]'";
        var titleId = Guid.NewGuid(); var userId = Guid.NewGuid(); var replyId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid(); var otherSiteId = Guid.NewGuid(); var otherPersonId = Guid.NewGuid(); var expiredId = Guid.NewGuid();
        foreach (var id in new[] { titleId, userId, replyId, attachmentId, expiredId })
            await store.Create(site, person, id, id == titleId ? literal + " QwEn" : "測試對話", default);
        await store.Create(site + 1, person, otherSiteId, literal, default);
        await store.Create(site, person + 1, otherPersonId, literal, default);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var scope = box.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        string Transcript(string display, string reply, string extracted = "附件擷取文字", string binary = "YWJj") =>
            JsonSerializer.Serialize(new[] { new AssistantSavedTurn(Guid.NewGuid(), display,
                new AiMessage("user", extracted), [new AssistantAttachment("資料.txt", "text/plain", binary)], reply, DateTime.UtcNow) }, json);
        (await db.AssistantChatConversations.SingleAsync(x => x.Id == userId)).TranscriptJson = Transcript(literal + "訊息", "一般回覆");
        (await db.AssistantChatConversations.SingleAsync(x => x.Id == replyId)).TranscriptJson = Transcript("一般提問", literal + "回覆");
        (await db.AssistantChatConversations.SingleAsync(x => x.Id == attachmentId)).TranscriptJson = Transcript("一般提問", "一般回覆", literal, literal);
        var expired = await db.AssistantChatConversations.SingleAsync(x => x.Id == expiredId);
        expired.Title = literal; expired.ExpiresAtUtc = DateTime.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();
        static Guid[] Ids(AssistantConversationPage page) => page.Items.Select(x => JsonSerializer.SerializeToElement(x).GetProperty("Id").GetGuid()).ToArray();
        var matches = await store.List(site, person, 1, default, "  " + literal + "  ");
        Require(Ids(matches).Order().SequenceEqual(new[] { titleId, userId, replyId }.Order()) && !matches.HasMore,
            "Search must find titles, original user messages and replies after trimming, excluding attachments, expired, other-site and other-person data.");
        Require(Ids(await store.List(site, person, 1, default, "qwen")).Contains(titleId),
            "ASCII letter casing must not prevent a title match.");
        Require((await store.List(site, person, 1, default, literal + "missing")).Items.Length == 0 &&
            (await store.List(0, person, 1, default, literal)).Items.Length == 0,
            "No-match and invalid scope searches must return no history.");
        var serialized = JsonSerializer.Serialize(matches);
        Require(!serialized.Contains("TranscriptJson") && !serialized.Contains("Base64Data") && !serialized.Contains("DisplayText"),
            "Search results must project metadata only, never message or attachment bodies.");
        Require(AssistantConversationStore.MatchesSearch("標題", Transcript("含\"引號\"與\n換行" + marker, "回覆"), marker),
            "Search must decode JSON strings rather than matching their escaped representation.");
        foreach (var invalid in new[] { new string('x', 101), "bad\u0000input" })
        {
            var rejected = false;
            try { await store.List(site, person, 1, default, invalid); }
            catch (AssistantHistoryException ex) when (ex.Status == 400) { rejected = true; }
            Require(rejected, "Oversized or control-character keywords must be rejected.");
        }
        var paging = marker + "分頁";
        for (var i = 0; i < 22; i++) await store.Create(site, person, Guid.NewGuid(), paging + i, default);
        var first = await store.List(site, person, 1, default, paging);
        var second = await store.List(site, person, 2, default, paging);
        Require(first.Items.Length == 20 && first.HasMore && second.Items.Length == 2 && !second.HasMore &&
            !Ids(first).Intersect(Ids(second)).Any(), "Filtering must occur before stable pagination with no duplicate rows.");
        var blank = await store.List(site, person, 1, default, "   ");
        var all = await store.List(site, person, 1, default);
        Require(Ids(blank).SequenceEqual(Ids(all)), "Clearing the keyword must restore unfiltered history.");
    }

}
