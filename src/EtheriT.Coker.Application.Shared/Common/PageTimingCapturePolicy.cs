namespace EtheriT.Coker.Application.Shared.Common;

public sealed class PageTimingCapturePolicy
{
    private readonly bool enabled;
    private readonly string host;
    private readonly DateTimeOffset until;
    private int remaining;

    public PageTimingCapturePolicy(bool enabled, string host, DateTimeOffset until, int maxRequests, DateTimeOffset now)
    {
        this.enabled = enabled && !string.IsNullOrWhiteSpace(host) && until > now && until <= now.AddHours(1);
        this.host = host;
        this.until = until;
        remaining = Math.Clamp(maxRequests, 1, 100);
    }

    public bool TryCapture(string requestHost, DateTimeOffset now)
    {
        if (!enabled || !string.Equals(requestHost, host, StringComparison.OrdinalIgnoreCase)
            || now >= until || Volatile.Read(ref remaining) <= 0) return false;
        return Interlocked.Decrement(ref remaining) >= 0;
    }
}
