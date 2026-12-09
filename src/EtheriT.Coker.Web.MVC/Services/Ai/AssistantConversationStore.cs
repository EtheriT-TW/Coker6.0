using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AssistantSavedTurn(Guid RequestId, string DisplayText, AiMessage User,
    AssistantAttachment[] Files, string? Reply, DateTime CreatedAtUtc, AssistantEngineAction[]? Actions = null);
public sealed record AssistantConversationPage(object[] Items, int Page, bool HasMore);
public sealed record AssistantConversationLease(Guid ConversationId, Guid RequestId, Guid Version,
    AiMessage[] Messages, string? CachedReply);
public sealed class AssistantHistoryException(int status, string message, bool newConversation = false) : Exception(message)
{
    public int Status { get; } = status;
    /// <summary>這段對話無法再繼續，前端會顯示「開始新對話」按鈕。</summary>
    public bool NewConversation { get; } = newConversation;
}

// Separate DbContexts keep model latency and history writes out of unrelated units of work.
// Binary originals stay inside a size-bounded DB aggregate; deletion cannot orphan attachments.
public sealed class AssistantConversationStore(IServiceScopeFactory scopes, IOptions<AssistantChatRetentionOptions> options)
{
    public int RetentionDays => Math.Clamp(options.Value.ConversationDays, 1, 3650);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static AssistantSavedTurn[] Turns(AssistantChatConversation row) =>
        JsonSerializer.Deserialize<AssistantSavedTurn[]>(row.TranscriptJson, Json) ?? [];
    private static IQueryable<AssistantChatConversation> Owned(CokerDbContext db, long site, long person) =>
        db.AssistantChatConversations.Where(x => site > 0 && person > 0 && x.WebsiteId == site && x.UserId == person);
    private static async Task<AssistantChatConversation> Find(CokerDbContext db, long site, long person, Guid id, CancellationToken token) =>
        await Owned(db, site, person).SingleOrDefaultAsync(x => x.Id == id && x.ExpiresAtUtc > DateTime.UtcNow, token)
        ?? throw new AssistantHistoryException(404, "這段對話已刪除或過期，無法繼續。請按「開始新對話」，你剛才輸入的內容會保留。", true);
    private static AiMessage ModelMessage(AssistantSavedTurn turn) => turn.User with {
        Images = turn.Files.Where(f => f.MediaType.StartsWith("image/", StringComparison.Ordinal))
            .Select(f => new AiImage(f.MediaType, f.Base64Data)).ToArray() };

    public async Task Create(long site, long person, Guid id, string title, CancellationToken token)
    {
        if (id == Guid.Empty || site <= 0 || person <= 0) throw new AssistantHistoryException(400, "對話資料無效。");
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var found = await db.AssistantChatConversations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
        if (found != null) { await Find(db, site, person, id, token); return; }
        var now = DateTime.UtcNow;
        title = title.Trim();
        db.AssistantChatConversations.Add(new() { Id = id, WebsiteId = site, UserId = person,
            Title = string.IsNullOrEmpty(title) ? "新對話" : title[..Math.Min(title.Length, 120)],
            CreatedAtUtc = now, UpdatedAtUtc = now, ExpiresAtUtc = now.AddDays(RetentionDays), ConcurrencyToken = Guid.NewGuid() });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException) { throw new AssistantHistoryException(409, "對話建立中，請稍後重新送出。"); }
    }

    internal static string SearchKeyword(string? keyword)
    {
        keyword = keyword?.Trim() ?? "";
        if (keyword.Length > 100 || keyword.Any(char.IsControl))
            throw new AssistantHistoryException(400, "搜尋關鍵字最多100字，請勿包含控制字元。");
        return keyword;
    }

    internal static bool MatchesSearch(string title, string transcript, string keyword) =>
        title.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
        (JsonSerializer.Deserialize<AssistantSavedTurn[]>(transcript, Json) ?? []).Any(turn =>
            turn.DisplayText.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
            (turn.Reply?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));

    public async Task<AssistantConversationPage> List(long site, long person, int page, CancellationToken token, string? keyword = null)
    {
        keyword = SearchKeyword(keyword);
        if (site <= 0 || person <= 0) return new([], 1, false);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        page = Math.Clamp(page, 1, 10000);
        var now = DateTime.UtcNow;
        var query = Owned(db, site, person).AsNoTracking().Where(x => x.ExpiresAtUtc > now);
        if (keyword.Length > 0)
        {
            if (db.Database.IsSqlServer())
            {
                // Parameterized literal substring search. OPENJSON selects display text only:
                // no matching of attachment Base64, file names or extracted document contents.
                // The final projection returns metadata, never transcript/attachment bodies.
                query = db.AssistantChatConversations.FromSqlInterpolated($"""
                    SELECT c.* FROM [AssistantChatConversations] AS c
                    WHERE c.[WebsiteId] = {site} AND c.[UserId] = {person} AND c.[ExpiresAtUtc] > {now}
                      AND (CHARINDEX({keyword}, c.[Title] COLLATE Latin1_General_100_CI_AS) > 0
                        OR EXISTS (SELECT 1 FROM OPENJSON(c.[TranscriptJson])
                          WITH ([DisplayText] nvarchar(max) '$.displayText', [Reply] nvarchar(max) '$.reply') AS t
                          WHERE CHARINDEX({keyword}, t.[DisplayText] COLLATE Latin1_General_100_CI_AS) > 0
                             OR CHARINDEX({keyword}, t.[Reply] COLLATE Latin1_General_100_CI_AS) > 0))
                    """).AsNoTracking();
            }
            else if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            {
                // Isolated diagnostics only. Production search stays inside SQL Server.
                var fixtures = await query.OrderByDescending(x => x.UpdatedAtUtc).ThenBy(x => x.Id)
                    .Select(x => new { x.Id, x.Title, x.TranscriptJson, x.UpdatedAtUtc, x.ExpiresAtUtc }).ToArrayAsync(token);
                var matched = fixtures.Where(x => MatchesSearch(x.Title, x.TranscriptJson, keyword))
                    .Skip((page - 1) * 20).Take(21).ToArray();
                return new(matched.Take(20).Select(x => (object)new { x.Id, x.Title, x.UpdatedAtUtc, x.ExpiresAtUtc }).ToArray(),
                    page, matched.Length > 20);
            }
            else throw new AssistantHistoryException(503, "目前資料庫尚未支援對話搜尋。");
        }
        var rows = await query.OrderByDescending(x => x.UpdatedAtUtc).ThenBy(x => x.Id).Skip((page - 1) * 20).Take(21)
            .Select(x => new { x.Id, x.Title, x.UpdatedAtUtc, x.ExpiresAtUtc }).ToArrayAsync(token);
        return new(rows.Take(20).Cast<object>().ToArray(), page, rows.Length > 20);
    }

    public async Task<(AssistantChatConversation Row, AssistantSavedTurn[] Turns)> Get(long site, long person, Guid id, CancellationToken token)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var row = await Find(db, site, person, id, token);
        return (row, Turns(row));
    }

    public async Task Delete(long site, long person, Guid id, CancellationToken token)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var row = await Find(db, site, person, id, token);
        db.Remove(row);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new AssistantHistoryException(409, "對話正在更新，請重新載入後再刪除。"); }
    }

    public async Task<AssistantConversationLease> Begin(long site, long person, Guid id, Guid requestId,
        string displayText, PreparedAssistantMessage prepared, IReadOnlyList<AssistantAttachment>? files, Guid? expectedVersion, CancellationToken token)
    {
        if (requestId == Guid.Empty) throw new AssistantHistoryException(400, "缺少訊息識別資料，請重新整理。");
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var row = await Find(db, site, person, id, token);
        var turns = Turns(row);
        var cached = turns.FirstOrDefault(x => x.RequestId == requestId && x.Reply != null);
        if (cached != null)
        {
            var images = prepared.Message.Images ?? [];
            if (cached.User.Text != prepared.Message.Text ||
                cached.Files.Count(f => f.MediaType.StartsWith("image/", StringComparison.Ordinal)) != images.Count ||
                images.Any(i => !cached.Files.Any(f => f.MediaType == i.MediaType && f.Base64Data == i.Base64Data)) ||
                (files ?? []).Any(f => !cached.Files.Any(c => c.Base64Data == f.Base64Data)))
                throw new AssistantHistoryException(409, "這則訊息已送出，請重新開啟歷史對話。");
            return new(id, requestId, row.ConcurrencyToken, [], cached.Reply);
        }
        if (expectedVersion != row.ConcurrencyToken) throw new AssistantHistoryException(409, "對話已在其他分頁更新，請從歷史紀錄重新開啟。");
        var now = DateTime.UtcNow;
        if (row.ActiveUntilUtc > now) throw new AssistantHistoryException(409, "這段對話正在回覆，請稍後再試。");
        var normalized = new List<AssistantAttachment>();
        foreach (var file in files ?? [])
        {
            var name = Path.GetFileName(file.Name.Replace('\\', '/'));
            var ext = Path.GetExtension(name).ToLowerInvariant();
            var type = ext switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".webp" => "image/webp",
                ".txt" => "text/plain", ".md" => "text/markdown", ".csv" => "text/csv",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document", _ => "application/octet-stream" };
            normalized.Add(new(name, type, file.Base64Data));
        }
        // Also preserve validated images supplied through the shared image contract.
        foreach (var image in prepared.Message.Images ?? [])
            if (!normalized.Any(f => f.MediaType == image.MediaType && f.Base64Data == image.Base64Data))
                normalized.Add(new("圖片-" + (normalized.Count + 1) + (image.MediaType == "image/png" ? ".png" : image.MediaType == "image/webp" ? ".webp" : ".jpg"), image.MediaType, image.Base64Data));
        var next = new AssistantSavedTurn(requestId, displayText, prepared.Message with { Images = null }, normalized.ToArray(), null, now);
        var completed = turns.Where(x => x.Reply != null).ToArray();
        // 完整對話照常保存；送給模型的只取最近、仍在長度／圖片上限內的幾輪（滑動視窗），
        // 長對話不再整段失敗，只是較早的內容不再提供給模型。
        var messages = new[] { ModelMessage(next) };
        if (!Controllers.api.AssistantChatController.ValidMessages(messages))
            throw new AssistantHistoryException(400, "這則訊息太長或附件太大，AI 無法讀取。請把文字縮短、或減少圖片後再送出。");
        for (var i = completed.Length - 1; i >= 0; i--)
        {
            var candidate = new[] { ModelMessage(completed[i]), new AiMessage("assistant", completed[i].Reply!) }.Concat(messages).ToArray();
            if (!Controllers.api.AssistantChatController.ValidMessages(candidate)) break;
            messages = candidate;
        }
        AssistantAttachments.ValidateImages(messages);
        var saved = completed.Append(next).ToArray();
        if (saved.Sum(x => x.Files.Sum(f => (long)f.Base64Data.Length)) > 24L * 1024 * 1024)
            throw new AssistantHistoryException(400, "這段對話累積的附件已滿（上限 24 MB），無法再加入。請按下方「開始新對話」繼續，你剛才輸入的內容會保留。", true);
        row.TranscriptJson = JsonSerializer.Serialize(saved, Json);
        row.ActiveRequestId = requestId; row.ActiveUntilUtc = now.AddMinutes(6);
        row.ConcurrencyToken = Guid.NewGuid(); row.UpdatedAtUtc = now; row.ExpiresAtUtc = now.AddDays(RetentionDays);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new AssistantHistoryException(409, "對話已在其他分頁更新，請重新開啟歷史對話。"); }
        return new(id, requestId, row.ConcurrencyToken, messages, null);
    }

    public async Task<Guid> Finish(long site, long person, AssistantConversationLease lease, string? reply, CancellationToken token, AssistantEngineAction[]? actions = null)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var row = await Find(db, site, person, lease.ConversationId, token);
        if (row.ConcurrencyToken != lease.Version || row.ActiveRequestId != lease.RequestId)
            throw new AssistantHistoryException(409, "對話已更新，請重新載入歷史紀錄。");
        if (reply != null)
        {
            if (string.IsNullOrWhiteSpace(reply) || reply.Length > 12000) throw new AssistantHistoryException(422, "AI 回覆過長或不完整，請縮小問題範圍。");
            row.TranscriptJson = JsonSerializer.Serialize(Turns(row).Select(x => x.RequestId == lease.RequestId ? x with { Reply = reply, Actions = actions } : x), Json);
            row.UpdatedAtUtc = DateTime.UtcNow; row.ExpiresAtUtc = row.UpdatedAtUtc.AddDays(RetentionDays);
        }
        row.ActiveRequestId = null; row.ActiveUntilUtc = null; row.ConcurrencyToken = Guid.NewGuid();
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new AssistantHistoryException(409, "對話已更新，請重新載入歷史紀錄。"); }
        return row.ConcurrencyToken;
    }
}
