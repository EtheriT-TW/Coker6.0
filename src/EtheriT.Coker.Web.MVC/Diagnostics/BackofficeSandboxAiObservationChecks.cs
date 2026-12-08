using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AiObservationContracts(BackofficeSandbox box)
    {
        var store = box.Services.GetRequiredService<IAiMemoryStore>();
        const long site = 999000001, person = 999000001;
        var scope = AssistantConversationStyle.Scope(site);
        var key = AssistantConversationStyle.MemoryKey;
        await store.WriteAsync(scope, key, JsonSerializer.Serialize(new AssistantConversationStyle("direct", "brief", true)), null, person);
        await store.WriteAsync(scope with { WebsiteId = site + 1 }, key, JsonSerializer.Serialize(new AssistantConversationStyle("professional", "detailed", true)), null, person);
        await store.WriteAsync(new(2, site, person, "canvas", "reply-locale"), new string('a', 64), """{"Locale":"zh-TW"}""", null, person);
        await store.WriteAsync(new(2, site, person + 1, "canvas", "reply-locale"), new string('b', 64), """{"Locale":"ja-JP"}""", null, person);
        await store.WriteAsync(new(1, site, null, "canvas", "source"), new string('c', 64),
            """{"Text":"fixture-secret-source","Classes":["one","two"],"Facts":[{}]}""", null, person);
        await store.WriteAsync(new(0, null, null, "canvas", "source"), new string('d', 64),
            """{"Text":"fixture-secret-shared-source","Classes":[],"Facts":[]}""", null, person);
        await AiObservationService.RecordRun(store, site, person, new("self", "fixture-model", 200, 100, 1, "direct", "brief"), default);
        var service = new AiObservationService(box.Db);
        var website = await box.Db.Websites.AsNoTracking().SingleAsync(w => w.Id == site);
        var profile = await service.Profile(site, default);
        Require(profile?.Title == website.Title && profile.Organization == website.OrgName &&
            (await service.Profile(0, default)) == null, "Site facts must come from the exact current website, not inferred memory or another site.");
        var result = await service.Memories(site, person, 1, default);
        Require(result.Total == 4 && result.Items.Count == 4 && result.Items.Any(x => x.Scope == "系統共用（元件知識）") &&
            result.Items.Any(x => x.Summary.Contains("簡潔直接")) && result.Items.Any(x => x.Summary == "zh-TW") &&
            result.Items.Any(x => x.Summary.Contains("2 個樣式名稱、1 項元件設定")),
            "Memory view must include actual site preferences, own language and safe source counts, excluding runs.");
        var serialized = JsonSerializer.Serialize(result);
        Require(!serialized.Contains("fixture-secret-source") && !serialized.Contains("fixture-secret-shared-source") &&
            !serialized.Contains("ja-JP") && !result.Items.Any(x => x.Summary.Contains("專業正式")),
            "Observation projections must not expose source bodies, other users or another site's preferences.");
        var preferences = await service.Memories(site, person, 1, default, "preferences");
        var knowledge = await service.Memories(site, person, 1, default, "knowledge");
        Require(preferences.Total == 2 && preferences.Items.All(x => x.Name != "畫布元件來源分析") &&
            knowledge.Total == 2 && knowledge.Items.All(x => x.Name == "畫布元件來源分析") &&
            knowledge.Items.Any(x => x.Summary.Contains("尚未整理出可引用的元件設定")) &&
            knowledge.Items.Any(x => x.Details.Contains("one、two")),
            "Preference and knowledge categories must be filtered before paging; source details must explain collected names and missing rules.");
        var unsafeNames = AiObservationService.ProjectMemory(new AiMemoryEntry { Category = "source",
            Payload = """{"Classes":["<script>fixture-hidden</script>"],"Facts":[],"Text":"fixture-hidden-source"}""" });
        Require(!unsafeNames.Details.Contains("fixture-hidden"), "Expandable details must not expose raw source text or invalid class values.");
        Require((await service.Memories(site, person + 1, 1, default)).Items.Any(x => x.Summary == "ja-JP") &&
            !(await service.Memories(site, person + 1, 1, default)).Items.Any(x => x.Summary == "zh-TW"),
            "Personal preferences must be scoped before pagination, even for observation managers.");
        for (var i = 0; i < 26; i++)
            await store.WriteAsync(new(1, site, null, "canvas", "source"), i.ToString("x64"), "{}", null, person);
        var first = await service.Memories(site, person, 1, default);
        var second = await service.Memories(site, person, 2, default);
        Require(first.Total == 30 && first.Items.Count == 25 && second.Items.Count == 5 &&
            (await service.Memories(site, person, 0, default)).Page == 1 &&
            (await service.Memories(site, person, int.MaxValue, default)).Page == 10000 &&
            (await service.Memories(0, person, 1, default)).Total == 0,
            "Scoped observations must bound paging and reject an absent site without returning all-site data.");
        var malformed = AiObservationService.ProjectMemory(new AiMemoryEntry { Payload = "broken", Category = "reply-locale" });
        Require(malformed.Status == "待檢查", "Malformed memory must be shown as unverified, without leaking its raw value.");
    }

    private static async Task AiActivityContracts(BackofficeSandbox box)
    {
        var store = box.Services.GetRequiredService<IAiMemoryStore>();
        const long site = 999000001, person = 999000001;
        var first = new AssistantRunMetadata("self", "qwen3.5:4b", 200, 1234, 7, "professional", "brief");
        await AiObservationService.RecordRun(store, site, person, first, default);
        await AiObservationService.RecordRun(store, site, person, first with { Status = 504 }, default);
        await AiObservationService.RecordRun(store, site + 1, person, first, default);
        await AiObservationService.RecordRun(store, site, person + 1, first, default);
        var service = new AiObservationService(box.Db);
        var result = await service.Runs(site, person, 1, default);
        Require(result.Total == 2 && result.Items.All(x => x.StyleVersion == 7 && x.Model == "qwen3.5:4b" &&
            x.Tone == "專業正式" && x.Detail == "精簡") && result.Items.Select(x => x.Status).Order().SequenceEqual(new[] { 200, 504 }),
            "Execution observations must retain actual style version, model, duration and result while excluding other users and sites.");
        await using var inspection = box.Services.CreateAsyncScope();
        var db = inspection.ServiceProvider.GetRequiredService<EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore.CokerDbContext>();
        var entries = await db.AiMemoryEntries.AsNoTracking().Where(e => e.Category == "execution-log").ToListAsync();
        Require(entries.Count == 4 && entries.All(e => e.State == "observation" && e.Version == 1),
            "Execution history must be marked as observations rather than knowledge or preference.");
        using var payload = JsonDocument.Parse(entries[0].Payload);
        Require(payload.RootElement.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(new[] {
            "Provider", "Model", "Status", "DurationMs", "StyleVersion", "Tone", "Detail", "KnowledgeVersion", "CurrentFeature", "EngineVersion", "Tool", "ToolStatus" }.Order()),
            "Only the declared safe execution metadata may be persisted; no prompts, messages, credentials or assets.");
        var draftRun = AiObservationService.ProjectRun(new AiMemoryEntry { Payload = JsonSerializer.Serialize(first with { Tool = "product.draft", ToolStatus = "draft-collecting" }) });
        Require(draftRun.EngineTool == "商品建立協助" && draftRun.EngineResult == "圖片與資料整理中",
            "Image-based draft preparation must be observable as drafting, never recorded as a saved product or an unknown legacy tool.");
        var createdRun = AiObservationService.ProjectRun(new AiMemoryEntry { Payload = JsonSerializer.Serialize(first with { Tool = "product.draft", ToolStatus = "product-completed" }) });
        var partialRun = AiObservationService.ProjectRun(new AiMemoryEntry { Payload = JsonSerializer.Serialize(first with { Tool = "product.draft", ToolStatus = "product-partial" }) });
        Require(createdRun.EngineResult == "商品建立完成" && partialRun.EngineResult == "商品建立部分完成", "Actual workflow completion must be distinguished from a preview or partial failure.");
        var bad = AiObservationService.ProjectRun(new AiMemoryEntry { Payload = """{"Provider":"secret-value"}""" });
        Require(bad.Provider == "無法辨識" && bad.Model == "—", "Invalid observations must not expose arbitrary payload fields.");
    }
}
