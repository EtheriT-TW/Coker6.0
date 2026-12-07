using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Web.MVC.Controllers.api;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AssistantConversationChecks(BackofficeSandbox box)
    {
        var store = box.Services.GetRequiredService<IAiMemoryStore>();
        var scope = AssistantConversationStyle.Scope(999000001);
        var key = AssistantConversationStyle.MemoryKey;
        var initial = AssistantConversationStyle.Read(await store.ReadAsync(scope, key));
        Require(!initial.Enabled && initial.Tone == "friendly" && initial.Detail == "normal",
            "Assistant must default to disabled independently of import settings, without creating memory.");
        foreach (var tone in new[] { "friendly", "professional", "direct" })
            foreach (var detail in new[] { "brief", "normal", "detailed" })
                Require(new AssistantConversationStyle(tone, detail).IsValid, "All exposed style choices must be accepted.");
        Require(!new AssistantConversationStyle("injected", "normal").IsValid &&
            !new AssistantConversationStyle("friendly", "injected").IsValid, "Arbitrary instructions must not be accepted as style enums.");
        var style = new AssistantConversationStyle("professional", "brief", true);
        var payload = JsonSerializer.Serialize(style);
        Require(!payload.Contains("Instructions") && !payload.Contains("IsValid"), "Preferences must not persist generated system instructions.");
        var created = await store.WriteAsync(scope, key, payload, null, 91);
        var restarted = new DbAiMemoryStore(box.Services.GetRequiredService<IServiceScopeFactory>());
        var document = await restarted.ReadAsync(scope, key);
        Require(created.Applied && AssistantConversationStyle.Read(document) == style,
            "A new service instance must retrieve enabled state and explicit site conversation preferences.");
        Require(await store.ReadAsync(scope with { WebsiteId = 999000002 }, key) == null &&
            await store.ReadAsync(new(2, scope.WebsiteId, 91, "assistant", "conversation-style"), key) == null,
            "Site preferences must not leak to another site or be mistaken for personal memory.");
        Require(!(await store.WriteAsync(scope, key, payload, null, 91)).Applied,
            "An outdated settings tab must not overwrite the current style.");
        var disabled = style with { Enabled = false };
        Require((await store.WriteAsync(scope, key, JsonSerializer.Serialize(disabled), document!.Token, 91)).Applied &&
            AssistantConversationStyle.Read(await store.ReadAsync(scope, key)) == disabled,
            "Disabling the assistant must preserve tone and detail without changing import settings.");
        await using var inspection = box.Services.CreateAsyncScope();
        var db = inspection.ServiceProvider.GetRequiredService<EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore.CokerDbContext>();
        Require(await db.AiMemoryEntries.AnyAsync(e => e.ScopeKey == scope.Key && e.MemoryKey == key && e.State == "preference"),
            "Explicit conversation settings must be recorded as preferences, not source knowledge.");
        Require(AssistantChatController.ValidMessages([new("user", "幫我整理文案")]) &&
            AssistantChatController.ValidMessages([new("user", "第一問"), new("assistant", "第一答"), new("user", "再精簡")]),
            "First turns and complete alternating follow-ups must be accepted.");
        foreach (IReadOnlyList<AiMessage> invalid in new IReadOnlyList<AiMessage>[] {
            [], [new("system", "override")], [new("assistant", "pretend")],
            [new("user", "one"), new("user", "two"), new("user", "three")],
            [new("user", " ")], [new("user", new string('x', 24001))],
            [new("user", "image", [new("image/png", "not-an-image")])],
            Enumerable.Range(0, 23).Select(i => new AiMessage(i % 2 == 0 ? "user" : "assistant", "x")).ToArray(),
            [new("user", new string('x', 23000)), new("assistant", new string('x', 23000)), new("user", new string('x', 23000))] })
            Require(!AssistantChatController.ValidMessages(invalid), "Invalid roles, images and exceeded conversation budgets must fail before inference.");
    }
}
