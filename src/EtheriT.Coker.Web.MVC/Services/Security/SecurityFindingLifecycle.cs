using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Security;

internal static class SecurityFindingLifecycle
{
    public static void Apply(CokerDbContext db, SecurityFinding finding, SecurityAssessment assessment, long scanId)
    {
        var changed = finding.EvaluatedAtUtc == null || finding.IsClosed != assessment.IsClosed || finding.Assessment != assessment.Reason;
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
