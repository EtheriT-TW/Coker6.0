using EtheriT.Coker.Application.Shared.Common;
using Microsoft.AspNetCore.Http;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void PageTimingIsolation()
    {
        var now = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
        Require(!new PageTimingCapturePolicy(false, "example.invalid", now.AddMinutes(5), 2, now)
            .TryCapture("example.invalid", now), "Page timing must be opt-in.");
        foreach (var deadline in new[] { default(DateTimeOffset), now.AddSeconds(-1), now.AddHours(2) })
            Require(!new PageTimingCapturePolicy(true, "example.invalid", deadline, 2, now)
                .TryCapture("example.invalid", now), "Missing, expired and excessive windows must fail closed.");
        var policy = new PageTimingCapturePolicy(true, "example.invalid", now.AddMinutes(5), 2, now);
        Require(!policy.TryCapture("other.invalid", now), "Other hosts must not be captured or consume quota.");
        Require(policy.TryCapture("EXAMPLE.INVALID", now) && policy.TryCapture("example.invalid", now)
            && !policy.TryCapture("example.invalid", now), "Capture limits or host matching failed.");
        Require(!new PageTimingCapturePolicy(true, "example.invalid", now.AddMinutes(5), 5, now)
            .TryCapture("example.invalid", now.AddMinutes(5)), "Capture must stop at its deadline.");
        var concurrent = new PageTimingCapturePolicy(true, "example.invalid", now.AddMinutes(5), 3, now);
        var accepted = 0;
        Parallel.For(0, 20, _ => { if (concurrent.TryCapture("example.invalid", now)) Interlocked.Increment(ref accepted); });
        Require(accepted == 3, "Parallel requests exceeded the capture budget.");

        var inactive = new DefaultHttpContext();
        using (PageRequestTiming.Begin(inactive, "unused")) { }
        PageRequestTiming.Record(inactive, "sql-read", 1);
        Require(inactive.Features.Get<PageRequestTiming>() == null, "Inactive timing allocated request state.");
        var active = new DefaultHttpContext();
        var other = new DefaultHttpContext();
        var timing = PageRequestTiming.Start(active);
        var scope = PageRequestTiming.Begin(active, "controller");
        Require(timing.Snapshot().Single().Completed == false, "Active spans must remain distinguishable.");
        scope.Dispose();
        scope.Dispose();
        PageRequestTiming.Record(active, "sql-read", 1);
        using (PageRequestTiming.Begin(other, "other-site")) { }
        timing.MarkFirstByte();
        var firstByte = timing.FirstByteMs;
        timing.MarkFirstByte();
        Require(timing.FirstByteMs == firstByte && timing.Snapshot().Length == 2
            && timing.Snapshot().All(stage => stage.Completed && stage.DurationMs >= 0)
            && other.Features.Get<PageRequestTiming>() == null,
            "Request timing leaked, changed the response-start timestamp or duplicated a disposed span.");
        for (var index = 0; index < 200; index++)
            using (PageRequestTiming.Begin(active, "bounded")) { }
        Require(timing.Snapshot().Length == 128 && timing.DroppedStages == 74,
            "Timing details must have a bounded per-request allocation.");
    }
}
