using System.Net;
using System.Security.Claims;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Playwright;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

// No listening HTTP endpoint, live login cookies or customer database are used.
// Browser requests are fulfilled through the real MVC invoker in an isolated DI container.
public sealed class BackofficeBrowserHost(BackofficeSandbox sandbox, BackofficeTestPage selected,
    string webRoot, ILogger logger, CancellationToken token) : IDisposable
{
    public const string Origin = "https://backoffice-diagnostics.invalid";
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<string> errors = new();
    public IReadOnlyList<string> Errors { get { lock (errors) return errors.ToArray(); } }

    public static void Configure(IServiceCollection services)
    {
        services.RemoveAll<IAuthenticationService>();
        services.AddScoped<IAuthenticationService, FixtureAuthentication>();
    }

    public async Task RouteAsync(IRoute route)
    {
        var request = route.Request;
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.GetLeftPart(UriPartial.Authority) != Origin)
        {
            if (uri != null && uri.Host is "fonts.googleapis.com" or "fonts.gstatic.com")
            {
                await route.FulfillAsync(new() { Status = 200, ContentType = "text/css", Body = "/* Optional fonts omitted in the offline fixture. */" });
                return;
            }
            if (request.ResourceType == "image")
            {
                await route.FulfillAsync(new() { Status = 200, ContentType = "image/svg+xml", Body = "<svg xmlns='http://www.w3.org/2000/svg' width='1' height='1'/>" });
                return;
            }
            // Fonts/images are optional. Executable external dependencies cannot be silently omitted.
            if (request.ResourceType is "script" or "stylesheet") Record("頁面依賴尚未納入隔離檢測的外部資源。");
            await route.AbortAsync();
            return;
        }
        try
        {
            token.ThrowIfCancellationRequested();
            if (request.Method != "GET")
            {
                Record("頁面初始化或唯讀操作嘗試送出未允許的寫入請求。");
                await route.FulfillAsync(new() { Status = 405, Body = "Read-only browser check" });
                return;
            }
            var path = Uri.UnescapeDataString(uri.AbsolutePath);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is ".js" or ".mjs" or ".css" or ".json" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".svg" or ".webp" or ".avif" or ".ico" or ".woff" or ".woff2" or ".ttf" or ".otf" or ".eot")
            {
                var asset = ResolveAsset(webRoot, path);
                if (asset == null || !File.Exists(asset))
                {
                    if (request.ResourceType is "script" or "stylesheet") Record("必要的 JavaScript 或樣式檔不存在。");
                    await route.FulfillAsync(new() { Status = 404, Body = "Missing fixture asset" });
                    return;
                }
                new FileExtensionContentTypeProvider().TryGetContentType(asset, out var contentType);
                await route.FulfillAsync(new() { Status = 200, ContentType = contentType ?? "application/octet-stream",
                    BodyBytes = await File.ReadAllBytesAsync(asset, token) });
                return;
            }
            await gate.WaitAsync(token);
            try { await InvokeAsync(route, uri, path); }
            finally { gate.Release(); }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Isolated backoffice browser request failed for {PageId}", selected.Id);
            Record("頁面或資料請求執行失敗。");
            await route.FulfillAsync(new() { Status = 500, Body = "Isolated browser request failed" });
        }
        catch (OperationCanceledException)
        { try { await route.AbortAsync(); } catch (PlaywrightException) { } }
    }

    private async Task InvokeAsync(IRoute route, Uri uri, string path)
    {
        await using var scope = sandbox.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<BackgroundOperationContext>().Set(999000001, 999000001);
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var previous = accessor.HttpContext;
        var http = new DefaultHttpContext { RequestServices = services };
        http.RequestAborted = token;
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        { new Claim(ClaimTypes.Name, "diagnostics"), new Claim(ClaimTypes.NameIdentifier, "999000001") }, "Diagnostics"));
        http.Request.Scheme = "https";
        http.Request.Host = new HostString(uri.Host);
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(uri.Query);
        http.Request.Method = "GET";
        http.Connection.RemoteIpAddress = IPAddress.Loopback;
        foreach (var header in route.Request.Headers)
            if (!header.Key.Equals("host", StringComparison.OrdinalIgnoreCase)) http.Request.Headers[header.Key] = header.Value;
        await using var body = new MemoryStream();
        http.Response.Body = body;
        accessor.HttpContext = http;
        try
        {
            var descriptors = services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>();
            var matches = new List<(ControllerActionDescriptor Action, RouteData Route)>();
            foreach (var action in descriptors)
            {
                if (action.ActionConstraints?.OfType<HttpMethodActionConstraint>().Any(c => !c.HttpMethods.Contains("GET")) == true) continue;
                var values = new RouteValueDictionary();
                if (action.AttributeRouteInfo?.Template is { } template)
                {
                    if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) || !IsReadAction(action.ActionName)
                        || !ReadControllers.Contains(action.ControllerName)) continue;
                    if (!new TemplateMatcher(TemplateParser.Parse(template), new()).TryMatch(path, values)) continue;
                }
                else if (action.ControllerName == selected.Controller && action.ActionName == selected.Action
                    && path.Equals($"/{selected.Controller}/{selected.Action}", StringComparison.OrdinalIgnoreCase)) { }
                else continue;
                values["controller"] = action.ControllerName;
                values["action"] = action.ActionName;
                var routeData = new RouteData();
                foreach (var value in values) routeData.Values[value.Key] = value.Value;
                matches.Add((action, routeData));
            }
            if (matches.Count != 1)
            {
                Record("頁面請求尚未有明確的唯讀檢測入口。");
                await route.FulfillAsync(new() { Status = 404, Body = "Unreviewed fixture route" });
                return;
            }
            var match = matches[0];
            var actionContext = new ActionContext(http, match.Route, match.Action);
            var invoker = services.GetRequiredService<IActionInvokerFactory>().CreateInvoker(actionContext)
                ?? throw new InvalidOperationException("MVC action invoker unavailable.");
            using var effects = new DiagnosticsSandboxScope();
            await invoker.InvokeAsync();
            if (http.Response.StatusCode >= 400 || http.Response.StatusCode is >= 300 and < 400)
                Record("頁面或資料請求未成功完成。");
            var headers = http.Response.Headers.Where(header =>
                    !header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                    && !header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(header => header.Key, header => header.Value.ToString());
            await route.FulfillAsync(new() { Status = http.Response.StatusCode,
                Headers = headers, BodyBytes = body.ToArray() });
        }
        finally { accessor.HttpContext = previous; }
    }

    internal static bool IsReadAction(string action) =>
        action.StartsWith("Get", StringComparison.Ordinal) &&
        !new[] { "Create", "Delete", "Send", "Export", "Download", "Execute", "Update" }
            .Any(word => action.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static readonly HashSet<string> ReadControllers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Product", "Search", "Article", "Directory", "Tag", "Specification", "TechnicalCertificate",
        "FileUpload", "FileManagement", "StoreSet", "Role", "WebMenu", "Website", "WebSite",
        "Template", "TemplateSections", "Header", "Notification", "Currency", "Language", "SiteCrawl"
    };

    internal static string? ResolveAsset(string root, string path)
    {
        if (string.IsNullOrWhiteSpace(root)) return null;
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var resolved = Path.GetFullPath(Path.Combine(prefix, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        return resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? resolved : null;
    }

    private void Record(string message) { lock (errors) if (errors.Count < 20) errors.Add(message); }
    public void Dispose() => gate.Dispose();

    private sealed class FixtureAuthentication : IAuthenticationService
    {
        public FixtureAuthentication() { }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(context.User, scheme ?? "Diagnostics")));
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        { context.Response.StatusCode = 401; return Task.CompletedTask; }
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        { context.Response.StatusCode = 403; return Task.CompletedTask; }
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) =>
            throw new InvalidOperationException("Fixture sign-in is not supported.");
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            throw new InvalidOperationException("Fixture sign-out is not supported.");
    }
}
