using EtheriT.Coker.Application.Shared.Common;
using Microsoft.AspNetCore.Mvc.Controllers;
using System.Globalization;
using System.Text.Json;

namespace EtheriT.Coker.Web.Public.Middlewares;

// Opt-in for one host and a short diagnostic window, with a hard request limit.
public sealed class PageTimingMiddleware
{
    private readonly RequestDelegate next;
    private readonly ILogger<PageTimingMiddleware> logger;
    private readonly bool enabled;
    private readonly PageTimingCapturePolicy policy;
    private readonly string host;
    private readonly string logRoot;
    private static readonly SemaphoreSlim WriteGate = new(1, 1);

    public PageTimingMiddleware(RequestDelegate next, IConfiguration configuration,
        IWebHostEnvironment environment, ILogger<PageTimingMiddleware> logger)
    {
        this.next = next;
        this.logger = logger;
        enabled = configuration.GetValue<bool>("PageDiagnostics:Enabled");
        host = configuration["PageDiagnostics:Host"] ?? "";
        var validUntil = DateTimeOffset.TryParse(configuration["PageDiagnostics:UntilUtc"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var until);
        // Invalid, missing or excessively long windows fail closed.
        enabled = enabled && host.Length > 0 && validUntil
            && until > DateTimeOffset.UtcNow && until <= DateTimeOffset.UtcNow.AddHours(1);
        if (configuration.GetValue<bool>("PageDiagnostics:Enabled") && !enabled)
            logger.LogWarning("Page timing is disabled because the host or diagnostic window is invalid.");
        policy = new PageTimingCapturePolicy(enabled, host, until,
            configuration.GetValue("PageDiagnostics:MaxRequests", 20), DateTimeOffset.UtcNow);
        logRoot = Path.Combine(environment.ContentRootPath, "App_Data", "Diagnostics", "PageTiming");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // No timers, snapshots, file access or database queries for other sites.
        if (!enabled
            || !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            || context.Request.Path.StartsWithSegments("/api")
            || Path.HasExtension(context.Request.Path.Value)
            || !policy.TryCapture(context.Request.Host.Host, DateTimeOffset.UtcNow))
        {
            await next(context);
            return;
        }

        var timing = PageRequestTiming.Start(context);
        double? pipelineEnd = null;
        context.Response.OnStarting(() =>
        {
            timing.MarkFirstByte();
            context.Response.Headers["X-Page-Trace"] = context.TraceIdentifier;
            var metrics = timing.Snapshot().GroupBy(stage => stage.Name)
                .Select(group => (Name: group.Key, Duration: group.Sum(stage => stage.DurationMs)))
                .OrderByDescending(stage => stage.Duration).Take(16)
                .Select(stage => $"{stage.Name};dur={stage.Duration.ToString("F1", CultureInfo.InvariantCulture)}");
            context.Response.Headers.Append("Server-Timing",
                $"app-first-byte;dur={timing.FirstByteMs.Value.ToString("F1", CultureInfo.InvariantCulture)}," + string.Join(",", metrics));
            return Task.CompletedTask;
        });
        context.Response.OnCompleted(async () =>
        {
            var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
            var record = new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                traceId = context.TraceIdentifier,
                host,
                controller = action?.ControllerName,
                action = action?.ActionName,
                page = context.Request.RouteValues["key"]?.ToString(),
                status = context.Response.StatusCode,
                firstByteMs = timing.FirstByteMs,
                pipelineMs = pipelineEnd,
                responseCompletedMs = timing.ElapsedMs,
                stages = timing.Snapshot(),
                droppedStages = timing.DroppedStages
            };
            // No query string, cookies, account identifiers, HTML or exception messages.
            var json = JsonSerializer.Serialize(record);
            logger.LogWarning("Page timing: {PageTiming}", json);
            try
            {
                await WriteGate.WaitAsync();
                try
                {
                    Directory.CreateDirectory(logRoot);
                    await File.AppendAllTextAsync(Path.Combine(logRoot,
                        $"page-timing-{DateTime.UtcNow:yyyyMMdd}.jsonl"), json + Environment.NewLine);
                }
                finally { WriteGate.Release(); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                logger.LogWarning("Page timing file could not be written ({ErrorType}). Trace={TraceId}",
                    ex.GetType().Name, context.TraceIdentifier);
            }
        });
        try { await next(context); }
        finally { pipelineEnd = timing.ElapsedMs; }
    }
}
