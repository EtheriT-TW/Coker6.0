using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Hangfire;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AssistantCapabilityState(AssistantCapability Definition, string SourceHash, string Lifecycle,
    string KnowledgeState, string Note, string? Replacement, DateTime CheckedAtUtc);
public sealed record AssistantKnowledgeGap(string Feature, string Version, string State, int Occurrences, DateTime UpdatedAtUtc, string? Topic = null, string? Note = null, DateTime? ConfirmedAtUtc = null, Guid? ConfirmationId = null,
    string? Validation = null, string? EvidenceHash = null);
public sealed record AssistantCapabilityBlocker(string Key, string Name, string Code, string? Replacement = null);
public sealed record AssistantRegistryRow(AssistantCapabilityState State, Guid Token, long Revision);
public sealed record AssistantGapDetail(string Feature, string Topic, string State, DateTime UpdatedAtUtc,
    string Key, Guid Token, string FeatureKey, string Status, string Note, string Validation, Guid? ConfirmationId);
public sealed record AssistantGapSummary(string Feature, int Reports, DateTime UpdatedAtUtc);
public sealed record AssistantRegistryPage(string Version, IReadOnlyList<AssistantRegistryRow> Items, int PendingGaps, DateTime? LastCheckedAtUtc, IReadOnlyList<AssistantGapSummary> Gaps);

public sealed class AssistantKnowledgeRegistry(IAiMemoryStore memory, CokerDbContext db)
{
    internal static readonly AiMemoryScope Scope = new(0, null, null, "assistant-engine", "capability");
    internal static string Key(string feature) => AssistantCapabilityCatalog.Hash(feature);
    internal static AssistantCapabilityState Parse(AiMemoryDocument document) => JsonSerializer.Deserialize<AssistantCapabilityState>(document.Payload)!;

    internal static AssistantCapabilityState Recognize(AssistantCapability definition, DateTime at) =>
        new(definition, definition.Fingerprint, "active", definition.Detailed ? "verified" : "overview",
            "", null, at);

    public Task<IReadOnlyDictionary<string, AssistantCapabilityState>> Active(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var definitions = AssistantCapabilityCatalog.Build().ToDictionary(x => x.Key);
        var states = definitions.ToDictionary(x => x.Key, x => Recognize(x.Value, DateTime.UtcNow));
        return Task.FromResult<IReadOnlyDictionary<string, AssistantCapabilityState>>(states
            .Where(x => FindBlocker(x.Key, definitions, states, []) == null).ToDictionary(x => x.Key, x => x.Value));
    }

    internal static AssistantCapabilityBlocker? FindBlocker(string key, IReadOnlyDictionary<string, AssistantCapability> definitions,
        IReadOnlyDictionary<string, AssistantCapabilityState> states, HashSet<string> path)
    {
        if (!definitions.TryGetValue(key, out var definition)) return new(key, "功能", "source-missing");
        if (!path.Add(key)) return new(key, definition.Name, "invalid-dependency");
        // Deployment definitions are authoritative; stored observations never grant or gate access.
        foreach (var dependency in definition.Dependencies)
        {
            var blocker = FindBlocker(dependency, definitions, states, new HashSet<string>(path));
            if (blocker != null) return blocker;
        }
        return null;
    }
    public Task<AssistantCapabilityBlocker?> Blocker(string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var definitions = AssistantCapabilityCatalog.Build().ToDictionary(x => x.Key);
        return Task.FromResult(FindBlocker(key, definitions, new Dictionary<string, AssistantCapabilityState>(), []));
    }

    public async Task<AssistantCapabilityState?> Describe(string key, CancellationToken token)
    {
        var definition = AssistantCapabilityCatalog.Build().SingleOrDefault(x => x.Key == key);
        if (definition != null) return Recognize(definition, DateTime.UtcNow);
        var document = await memory.ReadAsync(Scope, Key(key), token);
        return document == null ? null : Parse(document);
    }
    public async Task<AssistantCapabilityState?> Current(string key, CancellationToken token)
    {
        var states = await Active(token);
        return states.TryGetValue(key, out var state) ? state : null;
    }

    public async Task Synchronize(CancellationToken token)
    {
        _ = EtheriT.Coker.Web.MVC.Diagnostics.BackofficeSourceInventory.InitializedPages;
        var definitions = AssistantCapabilityCatalog.Build();
        foreach (var definition in definitions)
        {
            var row = await memory.ReadAsync(Scope, Key(definition.Key), token);
            if (row != null && Parse(row).SourceHash == definition.Fingerprint && (Parse(row).KnowledgeState is "verified" or "overview") && Parse(row).Lifecycle == "active" && Parse(row).Replacement == null && Parse(row).Note == "") continue;
            var state = Recognize(definition, DateTime.UtcNow);
            var saved = await memory.WriteAsync(Scope, Key(definition.Key), JsonSerializer.Serialize(state), row?.Token, null, token);
            if (!saved.Applied) throw new InvalidOperationException("Capability synchronization conflicted; retry required.");
        }
        // A missing source disables use immediately (Current also checks the live catalog).
        var rows = await db.AiMemoryEntries.AsNoTracking().Where(x => x.ScopeKind == 0 && x.Feature == "assistant-engine" && x.Category == "capability")
            .Select(x => new { x.Payload, x.ConcurrencyToken, x.Version }).ToListAsync(token);
        foreach (var row in rows)
        {
            var document = new AiMemoryDocument(row.Payload, row.ConcurrencyToken, row.Version); var state = Parse(document);
            if (definitions.Any(x => x.Key == state.Definition.Key) || state.KnowledgeState == "source-missing") continue;
            var next = state with { KnowledgeState = "source-missing", Note = "來源缺失，已停止提供工具；尚未判定業務功能已下架。", CheckedAtUtc = DateTime.UtcNow };
            var saved = await memory.WriteAsync(Scope, Key(state.Definition.Key), JsonSerializer.Serialize(next), row.ConcurrencyToken, null, token);
            if (!saved.Applied) throw new InvalidOperationException("Capability removal synchronization conflicted.");
        }
        await DeleteInvalidGaps(token);
        var definitionsByKey = definitions.ToDictionary(x => x.Key);
        var pending = await db.AiMemoryEntries.AsNoTracking().Where(x => x.ScopeKind == 2 && x.Feature == "assistant-engine" && x.Category == "knowledge-gap")
            .OrderByDescending(x => x.UpdatedAtUtc).Take(1000).ToArrayAsync(token);
        foreach (var row in pending)
        {
            var gap = JsonSerializer.Deserialize<AssistantKnowledgeGap>(row.Payload)!;
            if (string.IsNullOrWhiteSpace(gap.Topic) && definitionsByKey.ContainsKey(gap.Feature) && gap.State != "dismissed")
            {
                if (gap.State != "resolved") await memory.WriteAsync(new(2, row.WebsiteId, row.UserId, "assistant-engine", "knowledge-gap"), row.MemoryKey,
                    JsonSerializer.Serialize(gap with { State = "resolved", Validation = "已取得功能用途，原紀錄沒有具體待補問題，已移出清單。", UpdatedAtUtc = DateTime.UtcNow }), row.ConcurrencyToken, null, token);
                continue;
            }
            if (!ShouldRecheck(gap, definitionsByKey.GetValueOrDefault(gap.Feature))) continue;
            var scope = new AiMemoryScope(2, row.WebsiteId, row.UserId, "assistant-engine", "knowledge-gap");
            var next = gap with { State = "queued", ConfirmationId = Guid.NewGuid(), ConfirmedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow, Validation = "來源已更新，系統正在重新比對此缺口。" };
            var saved = await memory.WriteAsync(scope, row.MemoryKey, JsonSerializer.Serialize(next), row.ConcurrencyToken, null, token);
            if (!saved.Applied) continue; // A concurrent edit or dismissal wins.
        }
        var checkpointScope = Scope with { Category = "synchronization" };
        var checkpointKey = Key("last-sync"); var checkpoint = await memory.ReadAsync(checkpointScope, checkpointKey, token);
        var check = await memory.WriteAsync(checkpointScope, checkpointKey,
            JsonSerializer.Serialize(new { Version = AssistantCapabilityCatalog.Version, CheckedAtUtc = DateTime.UtcNow }), checkpoint?.Token, null, token);
        if (!check.Applied) throw new InvalidOperationException("Knowledge checkpoint conflicted.");

    }

    internal static bool ShouldRecheck(AssistantKnowledgeGap gap, AssistantCapability? definition)
    {
        if (gap.State is "dismissed" or "queued" or "verifying") return false;
        if (gap.State == "engineering" && definition != null && AssistantGapVerification.NeedsFeatureMatch(definition.Key, AssistantCapabilityCatalog.Build())) return true;
        if (gap.State == "failed" && gap.UpdatedAtUtc <= DateTime.UtcNow.AddMinutes(-5)) return true;
        if (gap.State is "pending" or "needs-review" or "needs-manual" or "needs-input" or "needs-engineer") return true;
        var version = AssistantGapVerification.EvidenceVersion(definition, EtheriT.Coker.Web.MVC.Diagnostics.BackofficeWorkflowCatalog.For(gap.Feature));
        return version != gap.EvidenceHash;
    }

    public async Task RecordGap(long site, long person, string feature, CancellationToken token, string? topic = null)
    {
        // Bounded topics may originate in conversation. Keep them private to this site/operator.
        topic = topic?.Trim();
        if (topic?.Length > 100 || topic?.Any(char.IsControl) == true) throw new AssistantHistoryException(400, "需求主題最多100字。");
        if (string.IsNullOrWhiteSpace(topic)) return; // A menu overview alone is not a knowledge gap.
        if (!AssistantCapabilityCatalog.Build().Any(x => x.Key == feature)) feature = "unclassified";
        if (!IsActionableGap(new(feature, AssistantCapabilityCatalog.Version, "pending", 1, DateTime.UtcNow, topic))) return;
        var scope = new AiMemoryScope(2, site, person, "assistant-engine", "knowledge-gap");
        var key = Key("gap:" + feature + ":" + topic?.ToLowerInvariant());
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var row = await memory.ReadAsync(scope, key, token);
            var previous = row == null ? null : JsonSerializer.Deserialize<AssistantKnowledgeGap>(row.Payload);
            if (previous != null)
            {
                var repeated = previous with { Occurrences = Math.Min(1000000, previous.Occurrences + 1) };
                if ((await memory.WriteAsync(scope, key, JsonSerializer.Serialize(repeated), row!.Token, person, token)).Applied) return;
                continue;
            }
            var next = new AssistantKnowledgeGap(previous?.Feature ?? feature, AssistantCapabilityCatalog.Version,
                previous?.State is "queued" or "verifying" ? previous.State : "queued",
                Math.Min(1000000, (previous?.Occurrences ?? 0) + 1), DateTime.UtcNow, previous?.Topic ?? topic, previous?.Note, DateTime.UtcNow, previous?.ConfirmationId ?? Guid.NewGuid());
            if ((await memory.WriteAsync(scope, key, JsonSerializer.Serialize(next), row?.Token, person, token)).Applied) return;
        }
        throw new InvalidOperationException("Knowledge gap update conflicted.");
    }

    internal static bool IsActionableGap(AssistantKnowledgeGap gap) =>
        !string.IsNullOrWhiteSpace(gap.Topic) || !string.IsNullOrWhiteSpace(gap.Note) || (!string.IsNullOrWhiteSpace(gap.Feature) && gap.Feature != "unclassified");

    // Deletes only content-free, unclassified records; valid topics survive missing/retired features.
    public async Task<int> DeleteInvalidGaps(CancellationToken token)
    {
        long cursor = 0;
        var count = 0;
        while (true)
        {
            var rows = await db.AiMemoryEntries.AsNoTracking().Where(x => x.Id > cursor && x.ScopeKind == 2 &&
                x.Feature == "assistant-engine" && x.Category == "knowledge-gap")
                .OrderBy(x => x.Id).Take(500).ToArrayAsync(token);
            if (rows.Length == 0) return count;
            cursor = rows[^1].Id;
            var invalid = rows.Where(x => !IsActionableGap(JsonSerializer.Deserialize<AssistantKnowledgeGap>(x.Payload)!)).ToArray();
            if (invalid.Length == 0) continue;
            var ids = invalid.Select(x => x.Id).ToArray();
            var revisions = await db.AiMemoryRevisions.Where(x => ids.Contains(x.EntryId)).ToArrayAsync(token);
            db.AiMemoryRevisions.RemoveRange(revisions);
            db.AiMemoryEntries.RemoveRange(invalid);
            try { await db.SaveChangesAsync(token); }
            catch (DbUpdateConcurrencyException) { throw new AssistantHistoryException(409, "紀錄已變更，請重新整理後再清除。"); }
            count += invalid.Length;
        }
    }

    public async Task<Guid> UpdateOwnGap(long site, long person, string key, Guid expected, string feature, string topic,
        string status, string note, CancellationToken token)
    {
        if (site <= 0 || person <= 0 || key.Length != 64 || key.Any(c => !((c >= 'a' && c <= 'f') || (c >= '0' && c <= '9'))) || expected == Guid.Empty ||
            topic.Length > 100 || topic.Any(char.IsControl) || note.Length > 500)
            throw new AssistantHistoryException(400, "請檢查分類、需求摘要（100字）與備註（500字）。");
        var scope = new AiMemoryScope(2, site, person, "assistant-engine", "knowledge-gap");
        var row = await memory.ReadAsync(scope, key, token);
        if (row == null || row.Token != expected) throw new AssistantHistoryException(409, "紀錄已變更或不可用，請重新整理。");
        var old = JsonSerializer.Deserialize<AssistantKnowledgeGap>(row.Payload)!;
        if (feature != "unclassified" && feature != old.Feature && !AssistantCapabilityCatalog.Build().Any(x => x.Key == feature))
            throw new AssistantHistoryException(400, "關聯功能不存在。");
        var next = old with { Feature = feature, Topic = topic.Trim(), State = "queued", Note = note.Trim(),
            UpdatedAtUtc = DateTime.UtcNow, ConfirmedAtUtc = DateTime.UtcNow, ConfirmationId = Guid.NewGuid(), Validation = null, EvidenceHash = null };
        if (!IsActionableGap(next)) throw new AssistantHistoryException(400, "未分類需求必須填寫摘要，無內容的紀錄應清除。");
        var saved = await memory.WriteAsync(scope, key, JsonSerializer.Serialize(next), expected, person, token);
        if (!saved.Applied || saved.Token == null)
            throw new AssistantHistoryException(409, "紀錄已由其他操作修改，請重新整理。");
        return saved.Token.Value;
    }

    public async Task<Guid> IgnoreOwnGap(long site, long person, string key, Guid expected, CancellationToken token)
    {
        if (site <= 0 || person <= 0 || key.Length != 64 || key.Any(c => !((c >= 'a' && c <= 'f') || (c >= '0' && c <= '9'))) || expected == Guid.Empty)
            throw new AssistantHistoryException(400, "需求識別資料不完整。");
        var scope = new AiMemoryScope(2, site, person, "assistant-engine", "knowledge-gap");
        var row = await memory.ReadAsync(scope, key, token);
        if (row == null || row.Token != expected) throw new AssistantHistoryException(409, "紀錄已變更，請重新載入。");
        var gap = JsonSerializer.Deserialize<AssistantKnowledgeGap>(row.Payload)!;
        var saved = await memory.WriteAsync(scope, key, JsonSerializer.Serialize(gap with { State = "dismissed", Validation = "已由你排除此缺口，不再列入自動補查；不影響助理既有功能認知。", UpdatedAtUtc = DateTime.UtcNow }), expected, person, token);
        if (!saved.Applied || saved.Token == null) throw new AssistantHistoryException(409, "紀錄已變更，請重新載入。");
        return saved.Token.Value;
    }

    public async Task<IReadOnlyList<AssistantConfirmedNeed>> ConfirmedNeeds(long site, long person, CancellationToken token)
    {
        var rows = await db.AiMemoryEntries.AsNoTracking().Where(x => x.ScopeKind == 2 && x.WebsiteId == site && x.UserId == person &&
            x.Feature == "assistant-engine" && x.Category == "knowledge-gap")
            .OrderByDescending(x => x.UpdatedAtUtc).Select(x => x.Payload).Take(1000).ToArrayAsync(token);
        return rows.Select(x => JsonSerializer.Deserialize<AssistantKnowledgeGap>(x)!).Where(x => x.ConfirmedAtUtc != null && x.State != "dismissed")
            .Take(10).Select(x => new AssistantConfirmedNeed(x.Feature, x.Topic ?? "", GapStatus(x.State))).ToArray();
    }

    internal static string GapStatus(string state) => state switch
    { "queued" => "等待自動比對", "verifying" => "系統比對中", "needs-input" => "等待自動比對", "needs-manual" => "等待自動比對",
      "needs-review" => "等待自動更新", "needs-engineer" => "描述待補", "engineering" => "描述待補",
      "failed" => "補查暫未完成", "verified" => "已驗證", "processing" => "舊紀錄：處理中", "resolved" => "已結案", "human-confirmed" => "已結案（人工確認）", "dismissed" => "已忽略", _ => "待確認" };

    public async Task<IReadOnlyList<AssistantGapDetail>> OwnGaps(long site, long person, CancellationToken token)
    {
        var rows = await db.AiMemoryEntries.AsNoTracking().Where(x => site > 0 && person > 0 && x.ScopeKind == 2 &&
            x.WebsiteId == site && x.UserId == person && x.Feature == "assistant-engine" && x.Category == "knowledge-gap")
            .OrderByDescending(x => x.UpdatedAtUtc).Select(x => new { x.Payload, x.MemoryKey, x.ConcurrencyToken }).Take(1000).ToArrayAsync(token);
        var names = AssistantCapabilityCatalog.Build().ToDictionary(x => x.Key, x => x.Name);
        return rows.Select(row => (Row: row, Gap: JsonSerializer.Deserialize<AssistantKnowledgeGap>(row.Payload)!))
            .Where(x => IsActionableGap(x.Gap)).Take(25).Select(x => new AssistantGapDetail(
                names.GetValueOrDefault(x.Gap.Feature, x.Gap.Feature == "unclassified" ? "尚未分類" : "來源已移除"), x.Gap.Topic ?? "詳細規則待整理", GapStatus(x.Gap.State), x.Gap.UpdatedAtUtc,
                x.Row.MemoryKey, x.Row.ConcurrencyToken, x.Gap.Feature, x.Gap.State, x.Gap.Note ?? "", x.Gap.Validation ?? "", x.Gap.ConfirmationId)).ToArray();
    }

    public async Task<AssistantRegistryPage> Page(CancellationToken token)
    {
        var rows = await db.AiMemoryEntries.AsNoTracking().Where(x => x.ScopeKind == 0 && x.Feature == "assistant-engine" && x.Category == "capability")
            .OrderBy(x => x.MemoryKey).Select(x => new { x.Payload, x.ConcurrencyToken, x.Version }).Take(1000).ToArrayAsync(token);
        var gapRows = await db.AiMemoryEntries.AsNoTracking().Where(x => x.Feature == "assistant-engine" && x.Category == "knowledge-gap")
            .OrderByDescending(x => x.UpdatedAtUtc).Select(x => x.Payload).Take(1000).ToArrayAsync(token);
        var pendingGaps = gapRows.Select(x => JsonSerializer.Deserialize<AssistantKnowledgeGap>(x)!).Where(x => IsActionableGap(x) && (x.State is not ("verified" or "resolved" or "human-confirmed" or "dismissed"))).ToArray();
        var gaps = pendingGaps.Length;
        var names = AssistantCapabilityCatalog.Build().ToDictionary(x => x.Key, x => x.Name);
        var summaries = pendingGaps.GroupBy(x => x.Feature).Select(g => new AssistantGapSummary(
            names.GetValueOrDefault(g.Key, "尚未分類的能力缺口"), g.Sum(x => (long)x.Occurrences) > int.MaxValue ? int.MaxValue : (int)g.Sum(x => (long)x.Occurrences), g.Max(x => x.UpdatedAtUtc))).ToArray();
        var checkpoint = await memory.ReadAsync(Scope with { Category = "synchronization" }, Key("last-sync"), token);
        DateTime? lastChecked = null;
        if (checkpoint != null) { using var json = JsonDocument.Parse(checkpoint.Payload); lastChecked = json.RootElement.GetProperty("CheckedAtUtc").GetDateTime(); }
        var definitions = AssistantCapabilityCatalog.Build().ToDictionary(x => x.Key);
        var items = rows.Select(x => {
            var stored = Parse(new(x.Payload, x.ConcurrencyToken, x.Version));
            return new AssistantRegistryRow(definitions.TryGetValue(stored.Definition.Key, out var definition)
                ? Recognize(definition, stored.CheckedAtUtc) : stored, x.ConcurrencyToken, x.Version);
        }).ToArray();
        return new(AssistantCapabilityCatalog.Version, items, gaps, lastChecked, summaries);
    }
}

public sealed class AssistantKnowledgeWorking(AssistantKnowledgeRegistry registry, IBackgroundJobClient jobs)
{
    [DisableConcurrentExecution(300)]
    public async Task SynchronizeAsync()
    {
        await registry.Synchronize(CancellationToken.None);
        jobs.Enqueue<AssistantGapVerification>(job => job.Scan());
    }
}
