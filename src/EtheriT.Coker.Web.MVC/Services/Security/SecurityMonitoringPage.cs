using EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed record SecurityMonitoringPage(IReadOnlyList<SecurityInventoryRecord> Inventories,
    IReadOnlyList<string> Hosts, IReadOnlyList<SecurityScan> Scans, SecurityFindingList Listing,
    bool ShowClosed = false);
public sealed record SecurityFindingHistory(SecurityFinding Finding, IReadOnlyList<SecurityFindingEvent> Events);
