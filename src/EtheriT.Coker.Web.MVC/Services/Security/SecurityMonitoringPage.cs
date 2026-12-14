using EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed record SecurityMonitoringPage(IReadOnlyList<SecurityInventoryRecord> Inventories,
    IReadOnlyList<string> Hosts, IReadOnlyList<SecurityScan> Scans, IReadOnlyList<SecurityFinding> Findings, int Page, int Total);
