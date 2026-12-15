using EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed record SecurityMonitoringPage(IReadOnlyList<SecurityInventoryRecord> Inventories,
    IReadOnlyList<string> Hosts, IReadOnlyList<SecurityScan> Scans, IReadOnlyList<SecurityFinding> Findings, int Page, int Total,
    bool ShowClosed = false);
public sealed record SecurityFindingHistory(SecurityFinding Finding, IReadOnlyList<SecurityFindingEvent> Events);
