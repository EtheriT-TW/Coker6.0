using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void AssistantSystemContextContracts()
    {
        var jobs = new List<JobMenu> {
            new() { PageName="ProductManagement", Title="商品管理", jobItemModels=[
                new() { PageName="ProductList", Title="商品列表", Controller="ProductManagement", Action="ProductList", CanVisble=true, CanCreate=true },
                new() { PageName="SpecSetting", Title="規格設定", Controller="ProductManagement", Action="SpecSetting", CanVisble=true, Enable=false }
            ] },
            new() { PageName="ContentManagement", Title="內容管理", Enable=false, jobItemModels=[
                new() { PageName="Article", Title="文章管理", Controller="ContentManagement", Action="Article", CanVisble=true }
            ] },
            new() { PageName="CustomPage", Title="自訂頁面", Controller="Page", Action="Index", CanVisble=false }
        };
        var context = SystemAiKnowledge.Context(jobs, "ProductManagement", "ProductList", new("店名", "公司", "zh-TW", "<b>店家介紹</b>"));
        Require(context.AvailableFeatures.Count == 1 && context.AvailableFeatures[0].Key == "ProductList" &&
            context.FeatureKnowledge.Count == 1 && context.CurrentFeature == "ProductList" && context.Website!.Description == "店家介紹",
            "System context must filter disabled parents, disabled features and missing view rights before exposing knowledge; site description is plain text.");
        var unknown = SystemAiKnowledge.Context(jobs, "ContentManagement", "Article", null);
        Require(unknown.CurrentFeature == "" && unknown.FeatureKnowledge.All(f => f.Key != "Article"),
            "Browser claims about an unauthorized page must not grant or inject a current entity context.");
        var instructions = SystemAiKnowledge.Instructions(new(), context);
        var serialized = JsonSerializer.Serialize(context);
        using var contextJson = JsonDocument.Parse(serialized);
        Require(instructions.Contains(SystemAiKnowledge.Version) && instructions.EndsWith(serialized, StringComparison.Ordinal) &&
            contextJson.RootElement.GetProperty("Website").GetProperty("Description").GetString() == "店家介紹" && instructions.Contains("導頁僅能透過本次引擎") &&
            instructions.Contains("商品、文章、規格、訂單或圖片") && !instructions.Contains("Controllers/") && !instructions.Contains("fixture-private-source"),
            "Instructions must include business overview and exact site background while explicitly declaring missing tools and unread business records.");
        Require(SystemAiKnowledge.Features.Select(f => f.Key).Distinct().Count() == SystemAiKnowledge.Features.Count &&
            SystemAiKnowledge.Features.All(f => !string.IsNullOrWhiteSpace(f.Purpose) && !string.IsNullOrWhiteSpace(f.Relationship)),
            "Each maintained feature must have a stable unique subject, purpose and data relationship.");
    }

    private static async Task AssistantPreferenceContracts(BackofficeSandbox box)
    {
        var memory = box.Services.GetRequiredService<IAiMemoryStore>();
        var site = 999000001L; var person = 999000001L;
        var global = new AssistantPreference("professional", "detailed");
        var inheritedSite = new AssistantConversationStyle("inherit", "inherit", true);
        Require(AssistantPreference.Resolve(global, inheritedSite, new()) == new AssistantConversationStyle("professional", "detailed", true),
            "Global defaults must apply only when the site and person inherit them.");
        Require(AssistantPreference.Resolve(global, new("direct", "brief", false), new("friendly", "inherit")) == new AssistantConversationStyle("friendly", "brief", false),
            "Personal expression preferences override site defaults without enabling a disabled site assistant.");
        var scope = AssistantPreference.PersonalScope(site, person);
        var first = await memory.WriteAsync(scope, AssistantPreference.Key, JsonSerializer.Serialize(new AssistantPreference("direct", "brief")), null, person);
        Require(first.Applied && AssistantPreference.Read(await memory.ReadAsync(scope, AssistantPreference.Key)).Tone == "direct" &&
            await memory.ReadAsync(scope with { UserId = person + 1 }, AssistantPreference.Key) == null &&
            await memory.ReadAsync(scope with { WebsiteId = site + 1 }, AssistantPreference.Key) == null,
            "Personal preferences must be isolated by both site and operator.");
        Require(!(await memory.WriteAsync(scope, AssistantPreference.Key, "{}", null, person)).Applied,
            "Stale preference forms must not overwrite current settings.");
        await memory.WriteAsync(AssistantPreference.SystemScope, AssistantPreference.Key, JsonSerializer.Serialize(global), null, person);
        Require(AssistantPreference.Read(await memory.ReadAsync(AssistantPreference.SystemScope, AssistantPreference.Key), true) == global,
            "System preferences must have one global scope independent of site or user.");
        await memory.WriteAsync(new(2, site, person, "canvas", "reply-locale"), new string('e',64), """{"Locale":"ja-JP"}""", null, person);
        var observations = new AiObservationService(box.Db);
        var own = await observations.Memories(site, person, 1, default, "person");
        var siteMemory = await observations.Memories(site, person, 1, default, "site");
        Require(own.Total == 1 && own.Items.Single().Summary.Contains("簡潔直接") && siteMemory.Total == 0,
            "New site and personal pages must not mix old canvas language/source caches, global defaults or another scope.");
    }
}
