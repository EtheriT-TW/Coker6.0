using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Web.MVC.Services.Ai;
using EtheriT.Coker.Web.MVC.Startup;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AssistantEngineContracts(BackofficeSandbox box)
    {
        AssistantProductContracts(box);
        Require(Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "RefreshKnowledge") == "Knowledge" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "ReviewKnowledge") == "Knowledge" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "Knowledge") == "Knowledge" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "UnknownCommand") == "UnknownCommand" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("OrderManagement", "RefreshKnowledge") == "RefreshKnowledge",
            "Only the registered knowledge commands inherit Knowledge page authorization; unrelated routes remain unchanged.");
        var antiResult = KnowledgeAntiforgeryResultFilter.Normalize(new Microsoft.AspNetCore.Mvc.AntiforgeryValidationFailedResult());
        Require(antiResult is Microsoft.AspNetCore.Mvc.JsonResult { StatusCode: 400 } antiJson &&
            JsonSerializer.Serialize(antiJson.Value).Contains("antiforgery_failed"),
            "Actual antiforgery failures must retain HTTP 400 while returning an identifiable safe AJAX response.");
        var ordinaryBadRequest = new Microsoft.AspNetCore.Mvc.BadRequestResult();
        Require(ReferenceEquals(ordinaryBadRequest, KnowledgeAntiforgeryResultFilter.Normalize(ordinaryBadRequest)),
            "Other HTTP 400 results must not be misclassified as antiforgery failures.");
        var memory = box.Services.GetRequiredService<IAiMemoryStore>();
        var registry = new AssistantKnowledgeRegistry(memory, box.Db);
        var definitions = AssistantCapabilityCatalog.Build();
        Require(definitions.Count > 8 && definitions.Select(x => x.Key).Distinct().Count() == definitions.Count &&
            definitions.All(x => x.Fingerprint.Length == 64) && AssistantCapabilityCatalog.Version == AssistantCapabilityCatalog.Version,
            "Capability inventory must have stable unique identities, source fingerprints and shared navigation definitions.");
        using (var suggestionInput = JsonDocument.Parse(AssistantGapSuggestions.Input("新增商品需要哪些資料", "舊草稿：所有欄位未知", definitions, "ProductList", "overview", null)))
        {
            var evidence = suggestionInput.RootElement.GetProperty("sourceWorkflow");
            var workflow = BackofficeWorkflowCatalog.For("ProductList")!;
            Require(evidence.GetProperty("Fingerprint").GetString() == workflow.Fingerprint &&
                evidence.GetProperty("Steps").GetArrayLength() > 0 && evidence.GetProperty("Fields").GetArrayLength() > 0 &&
                evidence.GetProperty("ServerRules").GetArrayLength() > 0 && !evidence.GetProperty("hasRuntimeProof").GetBoolean() &&
                suggestionInput.RootElement.GetProperty("sourceFeature").GetString() == "ProductList" &&
                suggestionInput.RootElement.GetProperty("knowledgeState").GetString() == "overview",
                "Gap suggestions must receive current deployed product steps, field declarations and service rules, not only menu names or stale operator drafts; static evidence is not runtime proof.");
        }
        foreach (var feature in new[] { "unclassified", "invented" })
        {
            using var missingEvidence = JsonDocument.Parse(AssistantGapSuggestions.Input("未知需求", "", definitions, feature, null, "source-missing"));
            Require(missingEvidence.RootElement.GetProperty("sourceWorkflow").ValueKind == JsonValueKind.Null &&
                missingEvidence.RootElement.GetProperty("sourceFeature").ValueKind == JsonValueKind.Null &&
                missingEvidence.RootElement.GetProperty("blocked").GetString() == "source-missing",
                "Unknown classifications cannot borrow another feature's source evidence or lose the knowledge blocker.");
        }
        var proposal = AssistantGapSuggestions.Parse("{\"feature\":\"ProductList\",\"topic\":\"新增商品需要什麼資料\",\"note\":\"建議檢查商品表單與必填驗證，規則待確認\"}", definitions);
        Require(proposal.Feature == "ProductList" && proposal.Topic.Contains("商品") && proposal.Note.StartsWith("AI建議（待人工確認）"),
            "AI triage must produce an explicitly unconfirmed draft from known feature identities.");
        foreach (var invalidProposal in new[] {
            "{\"feature\":\"invented\",\"topic\":\"需求\",\"note\":\"備註\"}",
            "{\"feature\":\"ProductList\",\"feature\":\"Article\",\"topic\":\"需求\",\"note\":\"備註\"}",
            "{\"feature\":\"ProductList\",\"topic\":\"需求\",\"note\":\"備註\",\"status\":\"resolved\"}",
            "{\"feature\":\"ProductList\",\"topic\":\"\",\"note\":\"備註\"}",
            JsonSerializer.Serialize(new { feature = "ProductList", topic = new string('需', 101), note = "備註" }),
            "<script>alert(1)</script>" })
        {
            var invalidDraft = false;
            try { AssistantGapSuggestions.Parse(invalidProposal, definitions); }
            catch (AssistantHistoryException ex) when (ex.Status == 422) { invalidDraft = true; }
            Require(invalidDraft, "Malformed, duplicate, unknown, oversized or status-writing model proposals must be rejected.");
        }
        Require(AssistantGapSuggestions.Parse("{\"feature\":\"unclassified\",\"topic\":\"未知需求\",\"note\":\"建議再確認需求\"}", definitions).Feature == "unclassified" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "SuggestKnowledgeGap") == "Knowledge" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "KnowledgeFormToken") == "Knowledge",
            "Uncertain suggestions stay unclassified and the command must inherit Knowledge authorization.");
        var fresh = NavigationProvider.CreateFeatureDefinitions(); fresh[0].Enable = false;
        Require(NavigationProvider.CreateFeatureDefinitions()[0].Enable, "Inventory must not share mutable website/user grants.");
        await registry.Synchronize(default);
        var page = await registry.Page(default);
        Require(page.Items.Count == definitions.Count && page.LastCheckedAtUtc != null &&
            (await registry.Current("ProductList", default))?.KnowledgeState == "overview" &&
            (await registry.Current("cart.visibility", default))?.KnowledgeState == "verified",
            "Initial sync must distinguish entry overviews from explicit diagnostic rules and record its successful checkpoint.");
        var revisionCount = await box.Db.AiMemoryRevisions.AsNoTracking().CountAsync(x => x.Entry.Category == "capability");
        await registry.Synchronize(default);
        Require(await box.Db.AiMemoryRevisions.AsNoTracking().CountAsync(x => x.Entry.Category == "capability") == revisionCount,
            "Unchanged synchronization must not add duplicate capability revisions.");
        var productRow = await memory.ReadAsync(AssistantKnowledgeRegistry.Scope, AssistantKnowledgeRegistry.Key("ProductList"));
        var legacyReview = AssistantKnowledgeRegistry.Parse(productRow!) with { SourceHash = new string('0', 64), KnowledgeState = "review", Lifecycle = "suspended", Replacement = "Article" };
        await memory.WriteAsync(AssistantKnowledgeRegistry.Scope, AssistantKnowledgeRegistry.Key("ProductList"), JsonSerializer.Serialize(legacyReview), productRow!.Token, null);
        Require((await registry.Current("ProductList", default))?.SourceHash == definitions.Single(x => x.Key == "ProductList").Fingerprint &&
            await registry.Blocker("ProductList", default) == null,
            "Live deployment knowledge must remain available without stored approval, legacy review flags or replacement settings; authorization is enforced separately.");
        await registry.Synchronize(default);
        var refreshed = await registry.Describe("ProductList", default);
        Require(refreshed is { Lifecycle: "active", KnowledgeState: "overview", Replacement: null } && refreshed.Note == "",
            "Synchronization must migrate obsolete review flags automatically without asking an operator to approve versions.");
        var missingDefinition = definitions.First() with { Key = "fixture-removed", Name = "已移除的測試功能" };
        await memory.WriteAsync(AssistantKnowledgeRegistry.Scope, AssistantKnowledgeRegistry.Key(missingDefinition.Key),
            JsonSerializer.Serialize(new AssistantCapabilityState(missingDefinition, missingDefinition.Fingerprint, "active", "overview", "", null, DateTime.UtcNow)), null, null);
        await registry.Synchronize(default);
        Require((await registry.Describe(missingDefinition.Key, default))?.KnowledgeState == "source-missing" &&
            await registry.Current(missingDefinition.Key, default) == null,
            "Deleted deployment sources must stop old knowledge immediately, without manual retirement.");
        var cycleDefinitions = definitions.ToDictionary(x => x.Key);
        cycleDefinitions["fixture-cycle"] = definitions.First() with { Key = "fixture-cycle", Dependencies = ["fixture-cycle"] };
        Require(AssistantKnowledgeRegistry.FindBlocker("fixture-cycle", cycleDefinitions, new Dictionary<string, AssistantCapabilityState>(), [])?.Code == "invalid-dependency",
            "Removing approval gates must not bypass dependency-cycle checks.");
        const long site = 999000001, person = 999000001;
        await registry.RecordGap(site, person, "ProductList", default, "待補商品描述");
        await registry.RecordGap(site, person, "ProductList", default, "待補商品描述");
        await registry.RecordGap(site + 1, person, "ProductList", default, "待補商品描述");
        await registry.RecordGap(site, person + 1, "ProductList", default, "待補商品描述");
        var gaps = await box.Db.AiMemoryEntries.AsNoTracking().Where(x => x.Feature == "assistant-engine" && x.Category == "knowledge-gap").ToArrayAsync();
        Require(gaps.Length == 3 && JsonSerializer.Deserialize<AssistantKnowledgeGap>(gaps.Single(x => x.WebsiteId == site && x.UserId == person).Payload)!.Occurrences == 2,
            "Repeated gaps must deduplicate by feature and topic while remaining site/person scoped.");
        await registry.RecordGap(site, person, "cart.visibility", default); await registry.Synchronize(default);
        Require((await registry.Page(default)).Gaps.All(x => x.Feature != "購物車顯示診斷") &&
            (await registry.Page(default)).Gaps.Any(x => x.Feature == "商品列表"),
            "Menu overviews alone must not create gaps; concrete conversation topics remain queued for source-based analysis.");

        await registry.RecordGap(site, person, "ProductList", default, "批次改價");
        await registry.RecordGap(site, person, "ProductList", default, "新增規格");
        await registry.RecordGap(site, person + 1, "ProductList", default, "fixture-other-private-topic");
        var ownGaps = await registry.OwnGaps(site, person, default);
        Require(ownGaps.Any(x => x.Topic == "批次改價") && ownGaps.Any(x => x.Topic == "新增規格") &&
            ownGaps.All(x => x.Topic != "fixture-other-private-topic") &&
            !JsonSerializer.Serialize(await registry.Page(default)).Contains("fixture-other-private-topic"),
            "Distinct bounded topics must remain identifiable to their owner without leaking into global summaries or other operators.");
        var beforeEmpty = await box.Db.AiMemoryEntries.CountAsync(x => x.Category == "knowledge-gap");
        await registry.RecordGap(site, person, "unclassified", default);
        Require(await box.Db.AiMemoryEntries.CountAsync(x => x.Category == "knowledge-gap") == beforeEmpty,
            "Empty unclassified reports must not create unusable records.");
        var legacyScope = new AiMemoryScope(2, site, person, "assistant-engine", "knowledge-gap");
        var legacyKey = AssistantKnowledgeRegistry.Key("fixture-empty-legacy");
        await memory.WriteAsync(legacyScope, legacyKey, JsonSerializer.Serialize(new AssistantKnowledgeGap(
            "unclassified", "legacy", "pending", 2, DateTime.UtcNow)), null, person);
        Require(!(await registry.Page(default)).Gaps.Any(x => x.Feature == "尚未分類的能力缺口"),
            "Unusable legacy reports must not appear as actionable global work.");
        Require(await registry.DeleteInvalidGaps(default) == 1 && await memory.ReadAsync(legacyScope, legacyKey) == null &&
            !await box.Db.AiMemoryRevisions.AnyAsync(x => x.Entry.ScopeKey == legacyScope.Key && x.Entry.MemoryKey == legacyKey),
            "Cleanup must delete only content-free unclassified records and their revisions.");
        var task = (await registry.OwnGaps(site, person, default)).Single(x => x.Topic == "批次改價");
        var savedGapToken = await registry.UpdateOwnGap(site, person, task.Key, task.Token, "ProductList", "批次改價需求", "processing", "等待工具補充", default);
        var edited = (await registry.OwnGaps(site, person, default)).Single(x => x.Key == task.Key);
        Require(savedGapToken == edited.Token && savedGapToken != task.Token &&
            edited.Status == "queued" && edited.Topic == "批次改價需求" && edited.Note == "等待工具補充",
            "Own work items must retain classification, summary, state and notes.");
        var staleGap = false;
        try { await registry.UpdateOwnGap(site, person, task.Key, task.Token, "ProductList", "覆蓋", "resolved", "", default); }
        catch (AssistantHistoryException ex) when (ex.Status == 409) { staleGap = true; }
        Require(staleGap, "Stale gap edits must not overwrite newer work.");
        var foreignGap = false;
        try { await registry.UpdateOwnGap(site + 9, person, task.Key, edited.Token, "ProductList", "偽造", "resolved", "", default); }
        catch (AssistantHistoryException ex) when (ex.Status == 409) { foreignGap = true; }
        Require(foreignGap, "Other sites must not edit a private work item by guessing its key.");
        await registry.RecordGap(site, person, "ProductList", default, "批次改價");
        var repeated = (await registry.OwnGaps(site, person, default)).Single(x => x.Key == task.Key);
        Require(repeated.Topic == "批次改價需求" && repeated.Status == "queued" && repeated.Note == "等待工具補充",
            "A repeat report must not erase manual triage.");
        Require(AssistantKnowledgeRegistry.IsActionableGap(new("unclassified", "v", "pending", 1, DateTime.UtcNow, "有效未知需求")) &&
            AssistantKnowledgeRegistry.IsActionableGap(new("removed-feature", "v", "pending", 1, DateTime.UtcNow)),
            "Unknown topics and removed-feature evidence must not be deleted as empty noise.");
        Require(Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "UpdateKnowledgeGap") == "Knowledge" &&
            Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "ClearInvalidKnowledgeGaps") == "Knowledge",
            "Gap commands inherit Knowledge authorization without becoming separate menus.");
        var confirmed = await registry.ConfirmedNeeds(site, person, default);
        Require(confirmed.Any(x => x.Request == "批次改價需求") && confirmed.All(x => x.Request != "fixture-other-private-topic"),
            "Only manually confirmed own-site requests may enter private assistant context.");
        var otherContext = await registry.ConfirmedNeeds(site + 9, person, default);
        Require(otherContext.Count == 0, "Confirmed requests must not cross website boundaries.");
        var beforeIgnore = (await registry.OwnGaps(site, person, default)).Single(x => x.Key == task.Key);
        await registry.IgnoreOwnGap(site, person, task.Key, beforeIgnore.Token, default);
        Require(!(await registry.ConfirmedNeeds(site, person, default)).Any(x => x.Request == "批次改價需求"),
            "Ignoring work must remove it from assistant request context.");
        await registry.Synchronize(default);
        var ignoredGap = (await registry.OwnGaps(site, person, default)).Single(x => x.Key == task.Key);
        Require(ignoredGap.Status == "dismissed" && ignoredGap.Validation.Contains("不影響助理既有功能認知"),
            "Explicit exclusion must remain excluded after background synchronization and preserve a visible history reason without changing capability knowledge.");
        var foreignIgnore = false;
        try { await registry.IgnoreOwnGap(site, person + 1, task.Key, ignoredGap.Token, default); }
        catch (AssistantHistoryException ex) when (ex.Status == 409) { foreignIgnore = true; }
        Require(foreignIgnore, "Another operator cannot exclude a private gap by guessing its key and revision.");
        var oldCompletion = await memory.WriteAsync(legacyScope, task.Key, JsonSerializer.Serialize(new AssistantKnowledgeGap(
            "ProductList", "v", "verified", 1, DateTime.UtcNow)), beforeIgnore.Token, null);
        Require(!oldCompletion.Applied, "A worker holding an old token must not overwrite ignored or newly confirmed work.");
        Require(AssistantGapVerification.Parse("{\"summary\":\"需要補充商品規則，再核對表單與測試。\"}").Contains("規則") &&
            AssistantGapVerification.AssessmentState("covered", true, false, false) == "engineering" &&
            AssistantGapVerification.AssessmentState("covered", true, true, false) == "resolved" &&
            AssistantGapVerification.AssessmentState("covered", true, true, true) == "engineering",
            "AI prose and entry metadata alone must not count as executed requirement-specific verification.");
        Require(AssistantGapVerification.Parse(JsonSerializer.Serialize(new { summary = "需要補充商品規則。\n下一步核對表單。" })).Contains('\n'),
            "Valid JSON summaries may contain normal line breaks rather than failing validation.");
        Require(AssistantGapVerification.FailureMessage("summary-format") != AssistantGapVerification.FailureMessage("connection") &&
            AssistantGapVerification.FailureMessage("settings").Contains("設定") &&
            AssistantGapVerification.FailureMessage("json-contract").Contains("Parallel") &&
            AssistantGapVerification.FailureMessage("service-401").Contains("授權") &&
            AssistantGapVerification.FailureMessage("timeout").Contains("時限"),
            "Failures must expose safe distinct remediation instead of collapsing every error into the same generic reason.");
        var forgedPass = false;
        try { AssistantGapVerification.Parse("{\"summary\":\"完成\",\"status\":\"verified\"}"); }
        catch (JsonException) { forgedPass = true; }
        Require(forgedPass, "The model cannot promote itself to verified via its output.");
        Require(AssistantGapVerification.Assessment("{\"outcome\":\"covered\",\"summary\":\"既有商品新增流程已涵蓋此需求。\"}").Outcome == "covered" &&
            AssistantGapVerification.AssessmentState("engineering", true, true, false) == "engineering",
            "Covered source descriptions resolve automatically; incomplete descriptions remain concrete engineering gaps, without approving capabilities.");
        foreach (var malformed in new[] {
            "{\"outcome\":\"verified\",\"summary\":\"完成\"}",
            "{\"outcome\":\"covered\",\"summary\":\"sourceWorkflow下一步\"}",
            "{\"outcome\":\"covered\",\"summary\":\"完成\",\"status\":\"verified\"}",
            "{\"outcome\":\"covered\",\"outcome\":\"engineering\",\"summary\":\"說明\"}" })
        {
            var denied = false;
            try { AssistantGapVerification.Assessment(malformed); } catch (JsonException) { denied = true; }
            Require(denied, "Invalid decisions, technical UI wording and model-written completion states must be rejected.");
        }
        Require(AssistantGapVerification.OperatorContext(" AI建議（待人工確認）：請確認所有規格及行銷設定") == null &&
            AssistantGapVerification.OperatorContext("請確認商品名稱如何填寫") == "請確認商品名稱如何填寫" &&
            AssistantGapVerification.OperatorContext(" ") == null,
            "Legacy AI-generated drafts must not be promoted into confirmed human requirements; genuine operator context remains available.");
        Require(AssistantGapVerification.MatchFeature("{\"feature\":\"ProductList\"}", definitions) == "ProductList",
            "Unclassified historical gaps can be matched to an existing feature without asking the operator to classify them.");
        Require(AssistantGapVerification.NeedsFeatureMatch("unclassified", definitions) &&
            AssistantGapVerification.NeedsFeatureMatch("ProductManagement", definitions) &&
            !AssistantGapVerification.NeedsFeatureMatch("ProductList", definitions) &&
            !AssistantGapVerification.NeedsFeatureMatch("cart.visibility", definitions) &&
            !AssistantGapVerification.NeedsFeatureMatch("fixture-removed", definitions),
            "Parent menu classifications must be rematched to actionable pages, while valid leaves and deleted source identities are not arbitrarily reassigned.");
        var parentMatchDenied = false;
        try { AssistantGapVerification.MatchFeature("{\"feature\":\"ProductManagement\"}", definitions.Where(x => !string.IsNullOrWhiteSpace(x.Action)).ToArray()); }
        catch (JsonException) { parentMatchDenied = true; }
        Require(parentMatchDenied, "An automatic rematch cannot select the same non-actionable parent as evidence for an operation.");
        var invalidClassification = false;
        try { AssistantGapVerification.MatchFeature("{\"feature\":\"invented\"}", definitions); } catch (JsonException) { invalidClassification = true; }
        Require(invalidClassification, "Automatic matching cannot invent system features or grant new capabilities.");
        var deployedProduct = definitions.Single(x => x.Key == "ProductList");
        Require(AssistantKnowledgeRegistry.ShouldRecheck(new("ProductManagement", "v", "engineering", 1, DateTime.UtcNow, "新增商品"), definitions.Single(x => x.Key == "ProductManagement")),
            "Existing parent-classified engineering gaps must be automatically reconsidered after the rematching fix.");
        var evidenceVersion = AssistantGapVerification.EvidenceVersion(deployedProduct, BackofficeWorkflowCatalog.For("ProductList"));
        var legacyGap = new AssistantKnowledgeGap("ProductList", "v", "needs-review", 1, DateTime.UtcNow, "既有新增流程", EvidenceHash: evidenceVersion);
        Require(AssistantKnowledgeRegistry.ShouldRecheck(legacyGap, deployedProduct) &&
            !AssistantKnowledgeRegistry.ShouldRecheck(legacyGap with { State = "dismissed" }, deployedProduct) &&
            !AssistantKnowledgeRegistry.ShouldRecheck(legacyGap with { State = "verifying" }, deployedProduct) &&
            !AssistantKnowledgeRegistry.ShouldRecheck(legacyGap with { State = "engineering" }, deployedProduct) &&
            AssistantKnowledgeRegistry.ShouldRecheck(legacyGap with { State = "engineering", EvidenceHash = "old" }, deployedProduct),
            "Old approval queues and source changes must trigger automatic reanalysis, while current results, running work and explicit dismissals remain stable.");
        var autoKey = AssistantKnowledgeRegistry.Key("fixture-auto-recheck");
        var autoRow = await memory.WriteAsync(legacyScope, autoKey, JsonSerializer.Serialize(legacyGap), null, person);
        await registry.Synchronize(default);
        var queuedDocument = await memory.ReadAsync(legacyScope, autoKey);
        var queuedGap = JsonSerializer.Deserialize<AssistantKnowledgeGap>(queuedDocument!.Payload)!;
        Require(queuedGap.State == "queued" && queuedGap.ConfirmationId != null && queuedGap.ConfirmedAtUtc != null,
            "A stored legacy review task must automatically enter the durable analysis queue, not wait for a user click.");
        await memory.WriteAsync(legacyScope, autoKey, JsonSerializer.Serialize(queuedGap with { State = "resolved", EvidenceHash = evidenceVersion }), queuedDocument.Token, null);
        await registry.Synchronize(default);
        Require(JsonSerializer.Deserialize<AssistantKnowledgeGap>((await memory.ReadAsync(legacyScope, autoKey))!.Payload)!.State == "resolved",
            "Repeated sync must not reopen a covered gap when its source evidence is unchanged.");

        Require(Middleware.AuthenticationMiddleware.ResolvePermissionAction("AiManagement", "KnowledgeGapStatus") == "Knowledge",
            "Polling must retain Knowledge page authorization.");
        var assistant = new[] { new JobMenu { PageName = "AiManagement", Enable = true, jobItemModels = [
            new() { PageName = "AiAssistant", Enable = true, IsView = false, CanExecute = true }] } };
        Require(AssistantEngine.HasAssistantUse(assistant), "Hidden assistant execution rights must be recognized independently of settings view rights.");
        assistant[0].Enable = false;
        Require(!AssistantEngine.HasAssistantUse(assistant), "Disabling the parent must revoke assistant execution immediately.");
        assistant[0].Enable = true;
        var assistantUse = assistant[0].jobItemModels.Single();
        assistantUse.Enable = false;
        Require(!AssistantEngine.HasAssistantUse(assistant), "A disabled assistant must be denied even when its execute grant remains true.");
        assistantUse.Enable = true;
        assistantUse.CanExecute = false;
        assistantUse.CanVisble = true;
        Require(!AssistantEngine.HasAssistantUse(assistant), "Settings or view access must not substitute for assistant execute permission.");
        var authorized = new[] { new JobMenu { PageName = "parent", Enable = true, jobItemModels = [
            new() { PageName = "ProductList", Controller = "ProductManagement", Action = "ProductList", CanVisble = true, CanUpdate = false },
            new() { PageName = "Article", Controller = "ContentManagement", Action = "Article", CanVisble = false }] } };
        var ceiling = new[] { new JobMenu { PageName = "parent", Enable = false, jobItemModels = authorized[0].jobItemModels } };
        Require(AssistantEngine.Filter(authorized, ceiling, new HashSet<string> { "ProductList" }).Count == 0,
            "Edition/parent limits must defeat operator or platform view grants.");
        ceiling[0].Enable = true;
        var allowed = AssistantEngine.Filter(authorized, ceiling, new HashSet<string> { "ProductList", "Article" });
        Require(allowed.Count == 1 && !allowed[0].CanUpdate &&
            AssistantEngine.Filter(authorized, ceiling, new HashSet<string>()).Count == 0,
            "View-only stays view-only; missing view rights and inactive lifecycle are excluded.");
        Require(AssistantEngine.ParsePlan("""{"Tool":"diagnose.cart","Feature":null,"Query":null}""").Tool == "diagnose.cart",
            "Tool routing must accept only the declared provider-independent contract.");
        Require(AssistantEngine.TargetFeature(new("query.products", null, "x")) == "ProductList" &&
            AssistantEngine.TargetFeature(new("query.articles", "ProductList", "x")) == "Article",
            "Fixed query tools must resolve their actual target even when model Feature is missing or wrong.");
        Require(AssistantEngine.ParsePlan("""{"Tool":"url.resolve","Feature":null,"Query":"https://www.example.com/C8SHOP/search/product/35769"}""").Tool == "url.resolve" &&
            AssistantEngine.TargetFeature(new("url.resolve", "Article", "x")) == null &&
            AssistantEngine.UrlFeature(PublicUrlKind.Product) == "ProductList" && AssistantEngine.UrlFeature(PublicUrlKind.Article) == "Article" &&
            AssistantEngine.UrlFeature(PublicUrlKind.Menu) == "CustomPage" && AssistantEngine.UrlFeature(PublicUrlKind.Home) == "CustomPage",
            "URL resolution takes the user's URL as Query; the server, not the model, decides the target feature.");
        Require(PublicUrlRules.TryParse("https://www.example.com/C8SHOP/search/product/35769?psid=1", out var productUrl) &&
            productUrl is { Kind: PublicUrlKind.Product, Id: 35769, OrgName: "C8SHOP", RouterName: "search" } &&
            PublicUrlRules.TryParse("/C8SHOP/HONDA_Products_1/product/2", out var nestedUrl) && nestedUrl is { Kind: PublicUrlKind.Product, Id: 2, RouterName: "HONDA_Products_1" } &&
            PublicUrlRules.TryParse("/C8SHOP/search/article/7", out var articleUrl) && articleUrl.Kind == PublicUrlKind.Article &&
            PublicUrlRules.TryParse("/C8SHOP/search/techcert/3", out var certUrl) && certUrl.Kind == PublicUrlKind.TechnicalCertificate &&
            PublicUrlRules.TryParse("/C8SHOP/Brandstory", out var menuUrl) && menuUrl is { Kind: PublicUrlKind.Menu, RouterName: "Brandstory" } &&
            PublicUrlRules.TryParse("https://www.example.com/", out var homeUrl) && homeUrl.Kind == PublicUrlKind.Home &&
            PublicUrlRules.TryParse("/C8SHOP", out var siteHomeUrl) && siteHomeUrl is { Kind: PublicUrlKind.Home, OrgName: "C8SHOP" } &&
            !PublicUrlRules.TryParse("/upload/a.jpg", out _) && !PublicUrlRules.TryParse("/api/Product/GetMainDisplayOne", out _) &&
            !PublicUrlRules.TryParse("javascript:alert(1)", out _) && !PublicUrlRules.TryParse("C8SHOP/Brandstory", out _) &&
            PublicUrlRules.ProductPath("C8SHOP", 35769) == "C8SHOP/search/product/35769" &&
            PublicUrlRules.DetailPrefix("C8SHOP", PublicUrlKind.Article) == "C8SHOP/search/article/" &&
            PublicUrlRules.MenuPath("C8SHOP", "/Brandstory") == "C8SHOP/Brandstory" && PublicUrlRules.MenuPath("", "Brandstory") == "Brandstory",
            "Front URL generation and parsing share one rule set: canonical detail, nested detail, menu, home, and reserved paths.");
        foreach (var reason in new[] { "edition-unavailable", "feature-disabled", "view-denied", "not-indexed", "definition-changed", "needs-review", "retired", "suspended", "experimental", "source-missing" })
        {
            var blocked = AssistantEngine.BlockedResult("prepare.create", "商品列表", reason, []);
            Require(blocked.Blocked && blocked.Status == reason && !blocked.Summary.Contains("可能受"),
                "Known blockers must be definitive tool results and must not be rewritten by another model.");
        }
        Require(definitions.Where(x => x.Key is "ProductList" or "Article" or "cart.visibility")
            .All(x => !x.Revision.Contains(typeof(AssistantEngine).Assembly.ManifestModule.ModuleVersionId.ToString("N"))),
            "Unrelated compilation identifiers must not invalidate stable business tool contracts.");
        var creator = new JobMenu { PageName = "ProductList", Title = "商品列表", Enable = true, IsView = true, CanVisble = true, CanCreate = true };
        var create = AssistantEngine.CreateHandoff(creator);
        Require(create.Status == "form-ready" && create.Actions.Single().Operation == "create" &&
            create.Actions.Single().FeatureKey == "ProductList" && create.Summary.Contains("還沒有建立商品"),
            "A recognized create request must offer the existing form without claiming a saved product.");
        var photoMessage = new AiMessage("user", "根據照片新增商品", [new("image/png", "fixture-image-payload")]);
        var routedMessages = AssistantEngine.RoutingMessages([new("assistant", "先前只提供表單"), photoMessage]);
        Require(routedMessages.Last().Images?.Single().Base64Data == "fixture-image-payload" &&
            AssistantEngine.PreferImageDraft(new("prepare.create", "ProductList", null), routedMessages).Tool == "product.draft" &&
            AssistantEngine.PreferImageDraft(new("prepare.create", "ProductList", null), [new("user", "開啟空白表單")]).Tool == "prepare.create" &&
            AssistantEngine.PreferImageDraft(new("prepare.create", "ProductList", null), [photoMessage, new("user", "開啟空白表單")]).Tool == "prepare.create" &&
            AssistantEngine.PreferImageDraft(new("prepare.create", "Article", null), routedMessages).Feature == "Article",
            "Actual routing inputs must retain images; a legacy image-create route must collect a product draft without rewriting unrelated targets or text-only form navigation.");
        var draft = AssistantEngine.ProductDraft(creator);
        Require(draft.Tool == "product.draft" && draft.Status == "draft-collecting" && draft.Actions.Length == 0 &&
            AssistantEngine.NeedsModelAnswer(draft) && !AssistantEngine.NeedsModelAnswer(create) &&
            JsonSerializer.Serialize(draft.Evidence).Contains("sourceWorkflow"),
            "Authorized image drafts must reach the final model with source workflow evidence, not short-circuit to a form button or claim a saved product.");
        Require(AssistantEngine.ParsePlan("{\"Tool\":\"product.draft\",\"Feature\":\"ProductList\",\"Query\":null}").Tool == "product.draft",
            "Draft preparation is a declared provider-independent non-writing tool.");
        var invalidDraftTarget = false;
        try { AssistantEngine.ParsePlan("{\"Tool\":\"product.draft\",\"Feature\":\"Article\",\"Query\":null}"); }
        catch (AiInputException) { invalidDraftTarget = true; }
        Require(invalidDraftTarget, "Product drafting must reject a forged different feature target.");
        creator.CanCreate = false;
        Require(!AssistantEngine.CanOpenCreate(creator) && AssistantEngine.CreateHandoff(creator).Actions.All(x => x.Operation != "create"),
            "View permission must not grant create handoff, including revocation before navigation.");
        Require(AssistantEngine.ProductDraft(creator).Blocked && !AssistantEngine.NeedsModelAnswer(AssistantEngine.ProductDraft(creator)),
            "A revoked product-create grant must stop draft collection before the image answer branch.");
        creator.CanCreate = true; creator.CanVisble = false;
        Require(!AssistantEngine.CanOpenCreate(creator) && AssistantEngine.CreateHandoff(creator).Actions.Length == 0,
            "Hidden or inaccessible targets must not expose create links.");
        creator.CanVisble = true; creator.Enable = false;
        Require(!AssistantEngine.CanOpenCreate(creator), "Disabled features must not open create forms.");
        creator.Enable = true; creator.PageName = "Article";
        Require(!AssistantEngine.CanOpenCreate(creator), "Unsupported features must not inherit the product hash route.");
        Require(AssistantEngine.ParsePlan("""{"Tool":"prepare.create","Feature":"ProductList","Query":null}""").Tool == "prepare.create",
            "Provider-independent routing must accept the dedicated non-writing create handoff.");
        Require(AssistantEngine.ParsePlan("""{"Tool":"prepare.create","Feature":null,"Query":null}""").Feature == "ProductList" &&
            AssistantEngine.ParsePlan("""{"Tool":"prepare.create","Feature":"Article","Query":null}""").Feature == "Article",
            "The product-only handoff may default a missing target, but must not overwrite an explicit different target.");
        var routing = AssistantEngine.RoutingInstructions([new JobMenu { PageName = "ProductList", Title = "商品列表", CanVisble = true, CanCreate = true }], []);
        Require(routing.Contains("prepare.create") && routing.Contains("CanCreate") && routing.Contains("Feature必填ProductList"),
            "Routing must distinguish missing write automation from an unknown product capability.");
        foreach (var input in new[] { """{"Tool":"execute.sql","Query":"DELETE"}""", """{"Tool":"none","WebsiteId":49}""",
            """{"Tool":"navigate.feature","Url":"https://invalid.example"}""", """{"Tool":"none","Tool":"query.products"}""", "not json" })
        {
            var refused = false; try { AssistantEngine.ParsePlan(input); } catch (AiInputException) { refused = true; }
            Require(refused, "Unknown tools, forged scope/URLs, duplicate properties and malformed JSON must not execute.");
        }
        foreach (var level in Enum.GetValues<WebsiteLevelEnum>().Where(x => x != WebsiteLevelEnum.購物))
            Require(AssistantEngine.CartConclusion(level, false, null, null).Status == "not-applicable", "Nonshopping editions are normal, not configuration failures.");
        Require(AssistantEngine.CartConclusion(WebsiteLevelEnum.購物, false, true, "noPay").Evidence == null &&
            AssistantEngine.CartConclusion(WebsiteLevelEnum.購物, true, false, "pay").Actions.Single().FeatureKey == "HeaderSettings" &&
            AssistantEngine.CartConclusion(WebsiteLevelEnum.購物, true, true, "noPayNoShow").Actions.Single().FeatureKey == "StoreSet" &&
            AssistantEngine.CartConclusion(WebsiteLevelEnum.購物, true, true, "pay").Status == "needs-front-check",
            "Cart diagnosis must stop at permission boundaries and unmet prerequisites, never claim browser verification from settings alone.");
    }
}
