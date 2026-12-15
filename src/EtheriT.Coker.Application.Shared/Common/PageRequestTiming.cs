using Microsoft.AspNetCore.Http;
using System.Diagnostics;

namespace EtheriT.Coker.Application.Shared.Common;

// Request-local and opt-in. Inactive calls return one shared no-op object.
public sealed class PageRequestTiming
{
    private static readonly IDisposable Noop = new NoopScope();
    private readonly long started = Stopwatch.GetTimestamp();
    private readonly List<Scope> scopes = [];
    private readonly object gate = new();
    public double? FirstByteMs { get; private set; }
    public int DroppedStages { get; private set; }
    public double ElapsedMs => Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    public sealed record Stage(string Name, double StartMs, double DurationMs, bool Completed);

    public static PageRequestTiming Start(HttpContext context)
    {
        var timing = new PageRequestTiming();
        context.Features.Set(timing);
        return timing;
    }

    public static IDisposable Begin(HttpContext? context, string name)
    {
        var timing = context?.Features.Get<PageRequestTiming>();
        if (timing == null) return Noop;
        lock (timing.gate)
        {
            if (timing.scopes.Count >= 128)
            {
                timing.DroppedStages++;
                return Noop;
            }
            var scope = new Scope(timing, name);
            timing.scopes.Add(scope);
            return scope;
        }
    }

    public void MarkFirstByte() => FirstByteMs ??= ElapsedMs;
    public static void Record(HttpContext? context, string name, double durationMs)
    {
        var timing = context?.Features.Get<PageRequestTiming>();
        if (timing == null) return;
        lock (timing.gate)
        {
            if (timing.scopes.Count >= 128) { timing.DroppedStages++; return; }
            timing.scopes.Add(new Scope(timing, name, durationMs));
        }
    }
    public Stage[] Snapshot()
    {
        lock (gate)
        {
            var now = ElapsedMs;
            return scopes.Select(scope => new Stage(scope.Name, scope.StartMs,
                (scope.EndMs ?? now) - scope.StartMs, scope.EndMs.HasValue)).ToArray();
        }
    }

    private sealed class Scope(PageRequestTiming owner, string name) : IDisposable
    {
        public string Name { get; } = name;
        public double StartMs { get; } = owner.ElapsedMs;
        public double? EndMs { get; private set; }
        public Scope(PageRequestTiming owner, string name, double durationMs) : this(owner, name)
        {
            EndMs = StartMs;
            StartMs = Math.Max(0, StartMs - Math.Max(0, durationMs));
        }
        public void Dispose() { lock (owner.gate) EndMs ??= owner.ElapsedMs; }
    }
    private sealed class NoopScope : IDisposable { public void Dispose() { } }
}
