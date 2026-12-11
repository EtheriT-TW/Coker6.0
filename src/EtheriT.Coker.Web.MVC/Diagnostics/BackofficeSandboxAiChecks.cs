using System.Net;
using EtheriT.Coker.Application.Shared.Ai;
using System.Text;
using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AiSettingsIsolation(BackofficeSandbox box)
    {
        const long site = 999000001;
        const string fakeKey = "diagnostics-fake-not-a-real-key";
        var service = box.Services.GetRequiredService<WebsiteAiSettingsService>();
        var empty = await service.GetAsync(default);
        Require(!empty.Enabled && empty.EffectiveProvider == "self" && empty.ApiKey == "", "AI must default to disabled without writes.");
        Require(!await box.Db.StoreSetDetail.AnyAsync(d => AiStoreSettingNames.All.Contains(d.StoreSet.key)), "Reading AI defaults must not save settings.");
        var definitions = await box.Db.StoreSet.AsNoTracking().Include(s => s.storeSetItems).Where(s => AiStoreSettingNames.All.Contains(s.key)).ToListAsync();
        Require(definitions.Count == 5 && definitions.Select(s => s.FK_StoreSetGroupId).Distinct().Count() == 1,
            "AI must use five seeded parameters under one StoreSetGroup.");
        Require(empty.Providers.Select(o => o.Key).SequenceEqual(new[] { "self", "openai", "gemini", "claude" }), "Provider choices must come from seeded StoreSetItems.");
        Require(empty.Providers.Single(o => o.Key == "self").Name == "系統預設 AI", "The default provider label must not expose hosting details.");
        var enabledDefinition = definitions.Single(s => s.key == AiStoreSettingNames.Enabled);
        Require(enabledDefinition.type == SeoSetDataTypeEnum.checkBox && enabledDefinition.DefaultValue == "false" &&
            enabledDefinition.storeSetItems.Count == 0, "AI enabled must be one boolean checkbox with no option rows and default false.");
        await AiMenuPermissions(box);
        await AssistantConversationChecks(box);
        var groupCount = await box.Db.StoreSetGroup.CountAsync();
        var definitionCount = await box.Db.StoreSet.CountAsync();
        var first = await service.SaveAsync(new() { WebsiteId = site, Enabled = true, Provider = "openai", Model = "fixture-model", KeyAction = "replace", ApiKey = fakeKey }, default);
        box.Db.ChangeTracker.Clear();
        var loaded = await service.GetAsync(default);
        Require(loaded.Enabled && loaded.ApiKey == fakeKey && loaded.Provider == "openai" && first.HasApiKey, "Encrypted AI settings must reload.");
        var rows = await box.Db.StoreSetDetail.AsNoTracking().Where(d => d.FK_WebsiteId == site && AiStoreSettingNames.All.Contains(d.StoreSet.key))
            .Select(d => new { d.StoreSet.key, d.value }).ToListAsync();
        Require(rows.Count == 5 && rows.Single(r => r.key == AiStoreSettingNames.Enabled).value == "true" &&
            rows.Single(r => r.key == AiStoreSettingNames.Provider).value == "openai" && rows.Single(r => r.key == AiStoreSettingNames.Model).value == "fixture-model",
            "Each AI parameter must have its own StoreSetDetail value, not a JSON blob.");
        Require(await box.Db.StoreSetGroup.CountAsync() == groupCount && await box.Db.StoreSet.CountAsync() == definitionCount,
            "Saving website values must never create groups or parameter definitions.");
        var stored = await box.Db.StoreSetDetail.AsNoTracking().SingleAsync(d => d.FK_WebsiteId == site && d.StoreSet.key == AiStoreSettingNames.ApiKey);
        Require(stored.value != null && !stored.value.Contains(fakeKey), "StoreSet must not store plaintext credentials.");
        var visible = JsonSerializer.Serialize(first);
        Require(!visible.Contains(fakeKey) && !visible.Contains(stored.value!), "Public AI settings must exclude plaintext and ciphertext.");
        var generic = box.Services.GetRequiredService<IStoreSetAppService>();
        var genericRead = await generic.getValues(new StoreSetGetValueInput { StoreSetGroupId = definitions[0].FK_StoreSetGroupId });
        var genericJson = JsonSerializer.Serialize(genericRead);
        Require(!genericJson.Contains(fakeKey) && !genericJson.Contains(stored.value!), "Generic settings reads must not expose AI secrets.");
        foreach (var key in AiStoreSettingNames.All)
        {
            var bypass = await generic.CreateOrUpdate(new() { new() { key = key.ToLowerInvariant() + " ", value = new() { "tamper" } } });
            Require(!bypass.Success, "Generic settings writes must reject AI parameters, including case and trailing spaces.");
        }

        var kept = await service.SaveAsync(new() { WebsiteId = site, Provider = "openai", Model = "fixture-model", Revision = first.Revision }, default);
        Require((await service.GetAsync(default)).ApiKey == fakeKey && !kept.Enabled, "Disabling AI must preserve its credential.");
        Require((await box.Db.StoreSetDetail.AsNoTracking().SingleAsync(d => d.FK_WebsiteId == site && d.FK_StoreSetId == enabledDefinition.Id)).value == "false",
            "Unchecking AI enabled must persist false, not fall back to a checked default.");
        Require(!(await box.Services.GetRequiredService<WebsiteAiAvailability>().CheckAsync(default)).Available, "Disabled website readiness must be false.");
        Require((await box.Services.GetRequiredService<WebsiteAiAvailability>().CheckAsync(new WebsiteAiSettings
            { WebsiteId = site, Enabled = true, Provider = "openai", Model = "fixture-model", ApiKey = fakeKey }, default)).Available,
            "External configuration must not depend on the disabled self-hosted gateway.");
        var rejected = false;
        try { await service.SaveAsync(new() { WebsiteId = site, Provider = "claude", Model = "fixture-model", Revision = kept.Revision }, default); }
        catch (AiSettingsException) { rejected = true; }
        Require(rejected, "A provider change must not reuse the previous provider key.");
        rejected = false;
        try { await service.SaveAsync(new() { WebsiteId = site, Provider = "openai", Model = "fixture-model", Revision = first.Revision }, default); }
        catch (AiSettingsException) { rejected = true; }
        Require(rejected, "A stale revision must not overwrite newer settings.");
        rejected = false;
        try { await service.SaveAsync(new() { WebsiteId = site + 1, Revision = kept.Revision }, default); }
        catch (AiSettingsException) { rejected = true; }
        Require(rejected, "A cross-site save must be rejected.");

        // Copying ciphertext across sites must fail authentication, not silently enable AI.
        box.Db.Websites.Add(new Website { Id = site + 1, Title = "AI隔離", OrgName = "diagnostics-ai", Locale = "zh-tw", Type = "web", DefaultUrl = "https://ai.invalid" });
        foreach (var row in await box.Db.StoreSetDetail.AsNoTracking().Where(d => d.FK_WebsiteId == site && AiStoreSettingNames.All.Contains(d.StoreSet.key)).ToListAsync())
            box.Db.StoreSetDetail.Add(new StoreSetDetail { FK_WebsiteId = site + 1, FK_StoreSetId = row.FK_StoreSetId, value = row.value });
        await box.Db.SaveChangesAsync();
        var context = box.Services.GetRequiredService<BackgroundOperationContext>();
        context.Set(site + 1, site);
        rejected = false;
        try { await service.GetAsync(default); } catch (AiSettingsException) { rejected = true; }
        finally { context.Set(site, site); }
        Require(rejected, "Copied site ciphertext must not decrypt in a different website.");
        var cleared = await service.SaveAsync(new() { WebsiteId = site, Provider = "self", KeyAction = "clear", Revision = kept.Revision }, default);
        var final = await service.GetAsync(default);
        Require(!cleared.HasApiKey && final.ApiKey == "" && final.EffectiveProvider == "self", "Explicit clear must remove the key and select self-hosting.");
        var workspaceSaved = await service.SaveAsync(new() { WebsiteId = site, Provider = "claude", Model = "fixture-model",
            KeyAction = "replace", ApiKey = fakeKey, ClaudeWorkspaceId = "wrkspc_fixture123", Revision = cleared.Revision }, default);
        Require(workspaceSaved.ClaudeWorkspaceId == "wrkspc_fixture123" &&
            (await service.GetAsync(default)).ClaudeWorkspaceId == "wrkspc_fixture123", "Workspace ID must persist and reload for this site.");
        var workspaceChanged = await service.SaveAsync(new() { WebsiteId = site, Provider = "claude", Model = "fixture-model",
            ClaudeWorkspaceId = "wrkspc_fixture456", Revision = workspaceSaved.Revision }, default);
        Require(workspaceChanged.Revision != workspaceSaved.Revision && (await service.GetAsync(default)).ApiKey == fakeKey,
            "Changing only the workspace must update the revision and retain the encrypted key.");
        var workspaceCleared = await service.SaveAsync(new() { WebsiteId = site, Provider = "self", KeyAction = "clear",
            ClaudeWorkspaceId = "wrkspc_fixture456", Revision = workspaceChanged.Revision }, default);
        Require(workspaceCleared.ClaudeWorkspaceId == "", "Switching providers must clear Claude workspace selection.");
        var missing = await box.Db.StoreSet.SingleAsync(s => s.key == AiStoreSettingNames.Model);
        missing.IsDeleted = true;
        await box.Db.SaveChangesAsync();
        rejected = false;
        try { await service.GetAsync(default); } catch (AiSettingsException) { rejected = true; }
        Require(rejected, "Missing seeded parameters must block AI rather than create definitions at runtime.");
    }

    private static async Task AiProviderContracts(BackofficeSandbox box)
    {
        var clients = new AiFixtureClients();
        var client = new AiClient(clients,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AiClient>.Instance, box.Services.GetRequiredService<AiUsageRecorder>());
        var input = new AiChatInput("Return JSON", [new("user", "fixture input")]) { ResponseFormat = AiResponseFormat.JsonObject };
        foreach (var provider in new[] { "claude", "openai", "gemini" })
        {
            using var request = client.CreateRequest(new() { Enabled = true, Provider = provider,
                Model = "fixture-model", ApiKey = "fixture-key", ClaudeWorkspaceId = "wrkspc_fixture123" }, input);
            Require(request.Headers.Contains("anthropic-workspace-id") == (provider == "claude"),
                "Workspace header must only be sent to Claude.");
            if (provider == "claude") Require(request.Headers.GetValues("anthropic-workspace-id").Single() == "wrkspc_fixture123",
                "Claude workspace header must match the saved ID.");
        }
        using (var request = client.CreateRequest(new() { Provider = "claude", Model = "fixture-model", ApiKey = "fixture-key" }, input))
            Require(!request.Headers.Contains("anthropic-workspace-id"), "A workspace-scoped key may omit the workspace ID.");
        foreach (var badWorkspace in new[] { "中文", "wrkspc_a\r\nx-test: value", "wrkspc_", new string('a', 101) })
        {
            var rejected = false;
            try { WebsiteAiSettingsService.Prepare(new(), new() { Provider = "claude", ClaudeWorkspaceId = badWorkspace }); }
            catch (AiSettingsException) { rejected = true; }
            Require(rejected, "Invalid workspace IDs must be rejected before saving or creating headers.");
        }
        foreach (var badKey in new[] { "fixture-中文", "fixture-Ａ", "fixture-•••", "fixture-\u200bkey" })
        {
            var rejected = false;
            try { WebsiteAiSettingsService.Prepare(new(), new() { Provider = "claude", Model = "fixture-model", KeyAction = "replace", ApiKey = badKey }); }
            catch (AiSettingsException) { rejected = true; }
            Require(rejected, "Non-ASCII API keys must be rejected before saving.");
            rejected = false;
            try { await client.ChatAsync(new() { Enabled = true, Provider = "claude", Model = "fixture-model", ApiKey = badKey }, input, default); }
            catch (AiSettingsException ex) { rejected = ex.Message.Contains("API Key") && !ex.Message.Contains(badKey); }
            Require(rejected && clients.Calls == 0, "Existing invalid API keys must fail with a safe settings error before any HTTP call.");
        }
        var disabled = await client.ChatAsync(new(), input, default);
        Require(disabled.Status == 403 && clients.Calls == 0, "Disabled AI must never call HTTP.");
        foreach (var provider in new[] { "openai", "gemini", "claude" })
        {
            var settings = new WebsiteAiSettings { WebsiteId = 999000001, Enabled = true, Provider = provider, Model = "fixture-model", ApiKey = "fixture-key" };
            using (var request = client.CreateRequest(settings, input))
            {
                var expectedHost = provider switch { "openai" => "api.openai.com", "gemini" => "generativelanguage.googleapis.com", _ => "api.anthropic.com" };
                Require(request.RequestUri!.Host == expectedHost && request.RequestUri.Scheme == "https", "Provider destinations must be fixed HTTPS URLs.");
                Require(!request.RequestUri.Query.Contains("fixture-key"), "Credentials must never appear in a URL.");
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                if (provider == "openai") Require(request.Headers.Authorization?.Parameter == "fixture-key" && !body.RootElement.GetProperty("store").GetBoolean(), "OpenAI authentication/storage mapping incorrect.");
                if (provider == "gemini") Require(request.Headers.Contains("x-goog-api-key") && body.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString() == "application/json", "Gemini request mapping incorrect.");
                if (provider == "claude") Require(request.Headers.Contains("x-api-key") && request.Headers.Contains("anthropic-version"), "Claude authentication/version mapping incorrect.");
            }
            clients.Body = provider switch
            {
                "openai" => "{\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{\\\"ok\\\":true}\"}]}]}",
                "gemini" => "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"thought\":true,\"text\":\"hidden\"},{\"text\":\"{\\\"ok\\\":true}\"}]}}]}",
                _ => "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"{\\\"ok\\\":true}\"}]}"
            };
            var result = await client.ChatAsync(settings, input, default);
            Require(result.Status == 200 && result.Content == "{\"ok\":true}" && result.ModelCalls == 1, "Provider response normalization failed.");
            clients.Body = provider switch
            {
                "openai" => "{\"status\":\"incomplete\"}",
                "gemini" => "{\"candidates\":[{\"finishReason\":\"MAX_TOKENS\"}]}",
                _ => "{\"stop_reason\":\"max_tokens\"}"
            };
            Require((await client.ChatAsync(settings, input, default)).Status == 422, "Truncated generations must not be applied.");
            clients.Status = HttpStatusCode.Unauthorized;
            clients.Body = "fixture-key must not be returned";
            var before = clients.Calls;
            result = await client.ChatAsync(settings, input, default);
            Require(result.Status == 502 && !result.Message.Contains("fixture-key") && clients.Calls == before + 1, "Authentication failure must not leak secrets, retry or fall back.");
            clients.Status = HttpStatusCode.OK;
            clients.Body = "not JSON";
            Require((await client.ChatAsync(settings, input, default)).Status == 502, "Malformed provider responses must be rejected.");
            clients.Body = new string('x', 262145);
            Require((await client.ChatAsync(settings, input, default)).Status == 502, "Oversized responses must be rejected.");
        }
        foreach (var (error, hint) in new[]
        {
            (HttpRequestError.NameResolutionError, "DNS"),
            (HttpRequestError.SecureConnectionError, "憑證"),
            (HttpRequestError.ConnectionError, "防火牆"),
            (HttpRequestError.ProxyTunnelError, "Proxy"),
            (HttpRequestError.ResponseEnded, "HTTP"),
            (HttpRequestError.Unknown, "錯誤分類")
        })
        {
            clients.Error = error;
            var before = clients.Calls;
            var result = await client.ChatAsync(new WebsiteAiSettings
                { WebsiteId = 999000001, Enabled = true, Provider = "claude", Model = "fixture-model", ApiKey = "fixture-key" }, input, default);
            Require(result.Status == 502 && result.Message.Contains(hint) && !result.Message.Contains("fixture-key")
                && clients.Calls == before + 1, "Connection errors must be classified without leaking exception text, retrying or falling back.");
        }
        clients.Error = null;
        await AiModelCatalogContracts();
        await AiGenericContracts(box);
        await AiCanvasEdits(box);
        Require(WebsiteAiSettingsService.Prepare(new(), new() { Provider = "gemini" }).EffectiveProvider == "self", "Missing external keys must select self-hosting.");
    }

    private static async Task AiMenuPermissions(BackofficeSandbox box)
    {
        var navigation = box.Services.GetRequiredService<EtheriT.Coker.Web.MVC.Startup.NavigationProvider>();
        var definitions = await navigation.getMenus();
        var aiGroup = definitions.Jobs.Single(j => j.PageName == "AiManagement");
        Require(aiGroup.Enable && aiGroup.jobItemModels!.Where(j => j.PageName != "AiSystemKnowledge").Select(j => j.PageName).SequenceEqual(new[] {
            "AiSettings", "AiMemory", "AiPersonal", "AiActivity", "AiUsage", "AiImportLog", "AiAssistant" }) &&
            aiGroup.jobItemModels.Single(j => j.PageName == "AiAssistant") is { IsView: false, PermissionMode: EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar.PermissionMode.Execute } &&
            !definitions.Jobs.Single(j => j.PageName == "SystemManagement").jobItemModels!.Any(j => j.PageName == "AiSettings"),
            "AI features must share an independent parent; assistant remains an execute-only permission without a business page.");
        var executeOnly = aiGroup.jobItemModels!.Single(j => j.PageName == "AiAssistant");
        foreach (var child in aiGroup.jobItemModels) child.CanVisble = false;
        executeOnly.Enable = executeOnly.CanExecute = true;
        EtheriT.Coker.Web.MVC.Startup.NavigationProvider.ApplyAiManagementBoundaries(definitions.Jobs);
        Require(!aiGroup.CanVisble && executeOnly.CanExecute, "Assistant-only grants must not expose an empty management menu.");
        aiGroup.Enable = false;
        foreach (var child in aiGroup.jobItemModels) child.CanVisble = child.CanUpdate = child.CanExecute = true;
        EtheriT.Coker.Web.MVC.Startup.NavigationProvider.ApplyAiManagementBoundaries(definitions.Jobs);
        Require(aiGroup.jobItemModels.All(j => !j.CanVisble && !j.CanUpdate && !j.CanExecute),
            "Disabling the parent must clear existing child grants before either action or execute permission checks.");
        async Task<EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar.JobMenu> CurrentMenu(
            string controller = "SystemManagement", string action = "AiSettings")
        {
            var site = await navigation.BuildAuthorizedSiteAsync(writeHttpContextItems: false, controllerName: controller, actionName: action);
            return navigation.FindJob(site.Jobs, controller, action)!;
        }

        foreach (var action in new[] { "Usage", "ImportLogs" })
            Require(await CurrentMenu("AiManagement", action) is { Enable: true, CanVisble: true },
                "AI usage and import logs must be available by default when AI management is enabled.");
        var menu = await CurrentMenu();
        Require(!menu.Enable && !menu.CanVisble && !menu.CanUpdate,
            "AI settings must default to unavailable even for a system-maintenance power user.");
        box.Db.Permissions.Add(new Permissions { FK_WebsiteId = 999000001, FK_UserId = 999000001, Name = "AiSettings.View", IsGranted = true });
        await box.Db.SaveChangesAsync();
        Require(!(await CurrentMenu()).Enable, "A user-level View grant must not enable a disabled website feature.");
        var feature = new Permissions { FK_WebsiteId = 999000001, Name = "AiSettings", IsGranted = true };
        box.Db.Permissions.Add(feature);
        await box.Db.SaveChangesAsync();
        menu = await CurrentMenu();
        Require(menu.Enable && menu.CanVisble && menu.CanUpdate,
            "An explicit website feature grant must make AI settings available through the existing power-user permissions.");
        var parent = new Permissions { FK_WebsiteId = 999000001, Name = "AiManagement", IsGranted = false };
        box.Db.Permissions.Add(parent);
        await box.Db.SaveChangesAsync();
        menu = await CurrentMenu();
        Require(!menu.CanVisble && !menu.CanUpdate, "A disabled AI parent must override a granted child even for platform managers.");
        foreach (var action in new[] { "Usage", "ImportLogs" })
            Require(!(await CurrentMenu("AiManagement", action)).CanVisble,
                "A disabled AI parent must block access to both default-enabled pages.");
        box.Db.Permissions.Remove(parent);
        await box.Db.SaveChangesAsync();
        Require((await CurrentMenu()).CanVisble, "Removing the parent restriction must preserve existing child grants.");
        box.Db.Permissions.Add(new Permissions { FK_WebsiteId = 999000001, Name = "AiUsage", IsGranted = false });
        await box.Db.SaveChangesAsync();
        Require(await CurrentMenu("AiManagement", "Usage") is { Enable: false, CanVisble: false } &&
            (await CurrentMenu("AiManagement", "ImportLogs")).CanVisble,
            "An explicit child disable must override its default without disabling its sibling.");
        feature.IsGranted = false;
        await box.Db.SaveChangesAsync();
        menu = await CurrentMenu();
        Require(!menu.Enable && !menu.CanVisble && !menu.CanUpdate, "Revoking the website feature must remove menu and action access.");

        var usage = await box.Db.Permissions.SingleAsync(x => x.FK_WebsiteId == 999000001 && x.Name == "AiUsage");
        usage.IsGranted = true;
        box.Db.Permissions.Add(new Permissions
        {
            FK_WebsiteId = 999000001, FK_UserId = 999000001, Name = "AiUsage.View", IsGranted = true
        });
        var role = await box.Db.Roles.SingleAsync(x => x.Id == 999000001);
        role.Type = RoleTypeEnum.後台;
        await box.Db.SaveChangesAsync();
        var ordinary = await navigation.BuildAuthorizedSiteAsync(writeHttpContextItems: false, controllerName: "AiManagement", actionName: "Usage");
        Require(navigation.FindJob(ordinary.Jobs, "AiManagement", "Usage") == null,
            "An ordinary site administrator must not get AI Usage even with a website and user grant.");
        var diagnosticScope = await navigation.BuildDiagnosticsScopeAsync();
        Require(navigation.FindJob(diagnosticScope.Jobs, "AiManagement", "Usage") == null,
            "AI Usage checks must also be excluded from the ordinary administrator's diagnostic scope.");
    }

    // No sockets: every HTTP response is constructed inside this isolated diagnostic.
    private sealed class AiFixtureClients : IHttpClientFactory
    {
        public string Body { get; set; } = "{}";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public HttpRequestError? Error { get; set; }
        public bool CancelOnSend { get; set; }
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(new AiFixtureHandler(this));
        private sealed class AiFixtureHandler(AiFixtureClients owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                owner.Calls++;
                if (owner.CancelOnSend) throw new OperationCanceledException(cancellationToken);
                if (owner.Error is { } error) throw new HttpRequestException(error, "fixture-key must not be returned");
                return Task.FromResult(new HttpResponseMessage(owner.Status) { Content = new StringContent(owner.Body, Encoding.UTF8, "application/json") });
            }
        }
    }
}
