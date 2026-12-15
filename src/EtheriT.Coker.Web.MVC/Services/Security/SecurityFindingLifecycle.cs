using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Security;

internal static class SecurityFindingLifecycle
{
    public static void Apply(CokerDbContext db, SecurityFinding finding, SecurityAssessment assessment, long scanId)
    {
        // Missing evidence must not revive a finding that was positively ruled out or repaired.
        if (finding.IsClosed && assessment.Kind == "Unknown") return;
        var changed = finding.EvaluatedAtUtc == null || finding.IsClosed != assessment.IsClosed
            || finding.AssessmentKind != assessment.Kind || finding.Assessment != assessment.Reason;
        finding.AssessmentKind = assessment.Kind;
        finding.IsClosed = assessment.IsClosed;
        finding.CloseReason = assessment.IsClosed ? assessment.Reason : null;
        finding.ClosedAtUtc = assessment.IsClosed ? finding.ClosedAtUtc ?? DateTime.UtcNow : null;
        finding.EvaluatedAtUtc = DateTime.UtcNow;
        finding.Assessment = assessment.Reason;
        finding.NotificationEligible = !assessment.IsClosed && assessment.CanNotify && SecurityAdvisories.Notifiable(finding.Severity);
        finding.ScanId = scanId;
        if (changed) db.SecurityFindingEvents.Add(new SecurityFindingEvent { Finding = finding,
            ScanId = scanId, AtUtc = DateTime.UtcNow, IsClosed = assessment.IsClosed, Reason = assessment.Reason });
    }
}
