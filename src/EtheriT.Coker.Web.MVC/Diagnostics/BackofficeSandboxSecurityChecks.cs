using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Announcement;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.MVC.Controllers;
using EtheriT.Coker.Web.MVC.Services.Security;
using EtheriT.Coker.Web.MVC.Startup;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task SecurityMonitoringContracts(BackofficeSandbox box)
    {
        SecurityInventoryScopeContracts();
        await SecurityPaginationContracts();
        var db = box.Db;
        var now = DateTime.UtcNow;
        var snapshot = new SecurityInventory(now, "Windows Server 2022 Standard", "20348.1",
            [new("Microsoft.NETCore.App", "10.0.1", "Installed"), new("Example.Package", "1.0.0", "NuGet")],
            OsFamily: "Windows", Architecture: "X64", InstallationType: "Server", RebootPending: false, PackageInventoryComplete: true);
        await SecurityInventoryRecorder.RecordAsync(db, "AP-A", snapshot, default);
        await db.SaveChangesAsync();
        await SecurityInventoryRecorder.RecordAsync(db, "AP-A", snapshot with { CollectedAtUtc = now.AddMinutes(1) }, default);
        await db.SaveChangesAsync();
        Require(await db.SecurityInventories.CountAsync() == 1, "Unchanged inventory must not create duplicate history.");
        Require((await db.SecurityInventories.SingleAsync()).LastReportedAtUtc == now.AddMinutes(1), "Unchanged successful reports must refresh freshness.");
        await SecurityInventoryRecorder.RecordAsync(db, "AP-A", snapshot with { CollectedAtUtc = now.AddMinutes(2), Products = [], Error = "fixture failure" }, default);
        await db.SaveChangesAsync();
        Require(JsonSerializer.Deserialize<SecurityInventory>((await db.SecurityInventories.SingleAsync()).SnapshotJson)!.Products.Count == 2,
            "Probe failure must preserve last good inventory.");
        await SecurityInventoryRecorder.RecordAsync(db, "AP-A", snapshot with { CollectedAtUtc = now.AddMinutes(3), OsBuild = "20348.2" }, default);
        await db.SaveChangesAsync();
        await SecurityInventoryRecorder.RecordAsync(db, "AP-B", snapshot, default);
        await db.SaveChangesAsync();
        Require(await db.SecurityInventories.CountAsync() == 3, "Changed versions and separate servers must preserve separate history.");
        Require(SecurityAdvisories.Matches("Windows Server 2022", snapshot) && !SecurityAdvisories.Matches("Windows Server 2019", snapshot)
            && SecurityAdvisories.Matches(".NET 10.0", snapshot) && !SecurityAdvisories.Matches(".NET 8.0", snapshot), "Product families must not match unrelated releases.");
        const string msrc = """
            {"ProductTree":{"Branch":[{"Items":[{"ProductID":"p1","Value":"Windows Server 2022"}]}]},"Vulnerability":[
            {"CVE":"CVE-2026-999999","Title":{"Value":"<script>fixture</script>"},"ProductStatuses":[{"Type":3,"ProductID":["p1"]}],
            "Threats":[{"Type":3,"Description":{"Value":"Important"},"ProductID":["p1"]}],"Remediations":[]}]}
            """;
        var parsed = SecurityAdvisories.ParseMsrc(msrc, now).Single();
        Require(parsed.Severity == "High" && parsed.Product == "Windows Server 2022", "Nested MSRC product and severity must be parsed.");
        Require(SecurityAdvisories.ParseMsrc(msrc.Replace("\"Type\":3,\"ProductID\"", "\"Type\":2,\"ProductID\""), now).Count == 0,
            "Known-not-affected products must not produce findings.");
        Require(!SecurityAdvisories.Notifiable("Low") && !SecurityAdvisories.Notifiable("Unknown") && SecurityAdvisories.Notifiable("Medium"),
            "Only medium, high and critical advisories may notify.");
        var osv = SecurityAdvisories.ParseOsv("""
            {"vulns":[{"id":"GHSA-fixture","aliases":["CVE-2026-999998"],"modified":"2026-01-01T00:00:00Z","database_specific":{"severity":"MODERATE"},"summary":"fixture"}]}
            """, snapshot.Products[1]).Single();
        Require(osv.Severity == "Medium" && osv.Product == "Example.Package 1.0.0", "OSV exact package versions and severity must survive parsing.");

        var job = new SecurityMonitoringJob(db, null!, null!, null!, NullLogger<SecurityMonitoringJob>.Instance);
        var notices = new List<SecurityFinding>();
        await job.SaveFindingAsync("AP-A", parsed, 1, false, notices, default);
        await db.SaveChangesAsync();
        await job.PublishNotificationsAsync(default);
        await job.SaveFindingAsync("AP-A", parsed, 2, false, notices, default);
        await db.SaveChangesAsync();
        await job.PublishNotificationsAsync(default);
        Require(await db.SystemAnnouncements.CountAsync() == 1 && await db.SecurityFindings.CountAsync() == 1,
            "Repeated findings must not duplicate announcements.");
        var announcement = await db.SystemAnnouncements.SingleAsync();
        Require(announcement.SystemAdministratorsOnly && !announcement.Content.Contains("<script>"), "Security announcements must be restricted and HTML encoded.");
        await job.SaveFindingAsync("AP-A", parsed with { Severity = "Critical", Revision = "upgraded", UpdatedAtUtc = now.AddSeconds(1) }, 3, false, notices, default);
        await db.SaveChangesAsync();
        await job.PublishNotificationsAsync(default);
        Require(await db.SystemAnnouncements.CountAsync() == 2, "An advisory upgrade must notify again.");
        await job.SaveFindingAsync("AP-A", parsed, 4, false, notices, default);
        await db.SaveChangesAsync();
        Require(await db.SystemAnnouncements.CountAsync() == 2 && (await db.SecurityFindings.SingleAsync()).Severity == "Critical",
            "Older source documents must not downgrade findings or duplicate notifications.");
        await job.SaveFindingAsync("AP-B", osv with { Severity = "Low" }, 4, true, notices, default);
        await db.SaveChangesAsync();
        Require(await db.SecurityFindings.CountAsync() == 2 && await db.SystemAnnouncements.CountAsync() == 2,
            "Low risk remains recorded without notifications.");
        db.SystemAnnouncements.Add(new SystemAnnouncement { Title = "一般公告", Content = "fixture", Status = SystemAnnouncementStatusEnum.發佈, PublishDate = now });
        await db.SaveChangesAsync();
        var user = box.Services.GetRequiredService<LoginUserData>();
        var service = new SystemAnnouncementAppService(db, user);
        Require((await service.GetPage(1, 10)).TotalCount == 2, "Only the current security reminder and ordinary announcement must be visible.");
        var currentNotice = await db.SystemAnnouncements.SingleAsync(x => x.SystemAdministratorsOnly && x.Status == SystemAnnouncementStatusEnum.發佈);
        Require(await service.GetDetail(currentNotice.Id) != null, "System maintainers must read the current security reminder.");
        Require(await db.SystemAnnouncements.Where(SystemAnnouncementVisibility.Platform).CountAsync() == 1,
            "Platform general announcement queries must exclude all security notices, even for system users.");
        var role = await db.Roles.SingleAsync(x => x.Id == 999000001);
        role.Type = RoleTypeEnum.後台;
        await db.SaveChangesAsync();
        Require((await service.GetSummaries()).Count == 1 && (await service.GetPage(1, 10)).TotalCount == 1
            && await service.GetDetail(currentNotice.Id) == null, "Ordinary users must not see security summary counts, pages or direct details.");
        var controller = new SecurityMonitoringController(user, db, job);
        Require(await controller.Index() is ForbidResult && await controller.Check(default) is ForbidResult
            && await controller.InventoryHistory("AP-A", default) is ForbidResult
            && await controller.FindingHistory(1, default) is ForbidResult, "All security endpoints must deny non-system users.");
        var navigation = box.Services.GetRequiredService<NavigationProvider>();
        var menu = await navigation.getMenus(true);
        Require(navigation.FindJob(menu.Jobs, "SecurityMonitoring", "Index") == null, "Site administrators must not receive the security menu.");
        Require(EtheriT.Coker.Web.MVC.Middleware.AuthenticationMiddleware.ResolvePermissionAction("SecurityMonitoring", "Check") == "Index",
            "The manual command must resolve the security page permission.");
        Require(db.Model.FindEntityType(typeof(SecurityScan))!.GetIndexes().Any(x => x.IsUnique && x.Properties.Single().Name == "ActiveKey"),
            "The shared scan slot must have a unique database constraint.");
        Require(db.Model.FindEntityType(typeof(SecurityFinding))!.FindProperty("Revision")!.IsConcurrencyToken,
            "Concurrent notification updates must use an optimistic concurrency token.");

        db.ProvisioningAgentStatuses.AddRange(new ProvisioningAgentStatus { ServerId = "AP-A", LastSeenAtUtc = now },
            new ProvisioningAgentStatus { ServerId = "AP-B", LastSeenAtUtc = now });
        var scan = new SecurityScan { RequestedAtUtc = now, ActiveKey = "security-monitoring" };
        db.SecurityScans.Add(scan);
        await db.SaveChangesAsync();
        var clients = new SecurityFixtureClients(msrc, now);
        var runner = new SecurityMonitoringJob(db, clients, null!, null!, NullLogger<SecurityMonitoringJob>.Instance);
        await runner.RunAsync(scan.Id, default);
        Require((await db.SecurityScans.AsNoTracking().SingleAsync(x => x.Id == scan.Id)).Status == "Completed"
            && clients.Calls > 0, "The actual scan pipeline must process fixture MSRC and NuGet responses without sockets.");
        clients.Fail = true;
        var failedSource = new SecurityScan { RequestedAtUtc = now, ActiveKey = "security-monitoring" };
        db.SecurityScans.Add(failedSource); await db.SaveChangesAsync();
        await runner.RunAsync(failedSource.Id, default);
        var failedResult = await db.SecurityScans.AsNoTracking().SingleAsync(x => x.Id == failedSource.Id);
        Require(failedResult.Status == "Partial" && failedResult.ActiveKey == null && failedResult.CompletedAtUtc != null,
            "HTTP source failures must remain partial, release the scan slot, and never report no risk.");
        await SecurityFalsePositiveContracts(box, runner, clients, snapshot, now);
    }

    private static async Task SecurityFalsePositiveContracts(BackofficeSandbox box, SecurityMonitoringJob job,
        SecurityFixtureClients clients, SecurityInventory snapshot, DateTime now)
    {
        var db = box.Db;
        const string document = """
            {"ProductTree":{"FullProductName":[{"ProductID":"p1","Value":"Windows Server 2022"}]},"Vulnerability":[
            {"CVE":"CVE-2026-85880","Title":{"Value":"ALPC fixture"},"ProductStatuses":[{"Type":3,"ProductID":["p1"]}],
            "Threats":[{"Type":3,"Description":{"Value":"Important"},"ProductID":["p1"]}],
            "Remediations":[{"Type":2,"ProductID":["p1"],"FixedBuild":"10.0.20348.5622","Description":{"Value":"5122882"}}]}]}
            """;
        var advisory = SecurityAdvisories.ParseMsrc(document, now.AddSeconds(10)).Single();
        Require(advisory.Fixes!.Single() == new SecurityFix("10.0.20348.5622", "KB5122882"), "Official per-product FixedBuild and KB must survive parsing.");
        var patched = snapshot with { OsBuild = "20348.6019" };
        Require(SecurityAdvisories.Assess(advisory, patched).Kind == "Fixed", "Server 2022 build 20348.6019 must satisfy the 20348.5622 baseline without the old KB ID.");
        Require(SecurityAdvisories.Assess(advisory with { Product = "Windows Server 2022 (Server Core installation)" }, patched).Kind == "NotApplicable",
            "Desktop Experience must not match Server Core.");
        Require(SecurityAdvisories.Assess(advisory with { Product = "Windows Server 2022 (Server Core installation)" }, patched with { InstallationType = "Server Core" }).Kind == "Fixed",
            "Server Core must still compare its own build.");
        Require(SecurityAdvisories.Assess(advisory, patched with { RebootPending = true }).Kind == "PendingRestart"
            && !SecurityAdvisories.Assess(advisory, patched with { RebootPending = null }).IsClosed,
            "Pending or unknown restart status must not be declared repaired.");
        Require(!SecurityAdvisories.Assess(advisory, patched with { InstallationType = null }).IsClosed
            && !SecurityAdvisories.Assess(advisory with { Fixes = [] }, patched).IsClosed,
            "Old agents and missing official repair baselines must remain unknown.");
        var net = advisory with { Product = ".NET 10.0 runtime installed on Windows", Title = ".NET fixture", Fixes = [new("10.0.12", null)] };
        var updatedRuntime = patched with { Products = [new("Microsoft.NETCore.App", "10.0.16", "Installed")] };
        Require(SecurityAdvisories.Assess(net, updatedRuntime).Kind == "Fixed"
            && SecurityAdvisories.Assess(net with { Product = ".NET 10.0 runtime installed on Linux" }, updatedRuntime).Kind == "NotApplicable"
            && SecurityAdvisories.Assess(net with { Product = ".NET 10.0 runtime installed on Mac OS" }, updatedRuntime).Kind == "NotApplicable",
            "Runtime patch versions and target OS must both be respected.");
        Require(!SecurityAdvisories.Assess(net, updatedRuntime with { Products = [new("Microsoft.NETCore.App", "10.0.16", "ApplicationManifest")] }).IsClosed,
            "Requested framework declarations cannot prove the actual runtime was updated.");
        var framework = advisory with { Product = "Microsoft .NET Framework 4.8 on Windows Server 2022", Title = "Framework fixture", Fixes = [] };
        var framework48 = patched with { Products = [new(".NET Framework", "4.8.04161", "Installed")] };
        Require(SecurityAdvisories.Applicable(framework.Product, framework48) == true
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 3.5 AND 4.8 on Windows Server 2022", framework48) == true
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.6 on Windows Vista Service Pack 2", framework48) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.5.2 on Windows 7 for x64-based Systems Service Pack 1", framework48) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.8 on Windows 8.1 for x64-based systems", framework48) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.8 on Windows Server 2022, 23H2 Edition (Server Core installation)", framework48 with { InstallationType = "Server Core" }) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.6/4.6.1/4.6.2/4.7/4.7.1/4.7.2 on Windows Server 2022", framework48) == false
            && SecurityAdvisories.Assess(framework with { Product = "Microsoft .NET Framework 4.6 on Windows Vista x64 Edition Service Pack 2" }, framework48).Kind == "NotApplicable",
            "Framework rows must match the host Windows release and the single in-place 4.x line, not just the product name.");
        var win11 = snapshot with { OsName = "Windows 10 Pro", OsBuild = "26300.10251", InstallationType = "Client" };
        var bitlocker = advisory with { Product = "Windows 10 Version 22H2 for x64-based Systems", Fixes = [new("10.0.19045.7807", "KB5126657")] };
        Require(SecurityAdvisories.Assess(bitlocker, win11).Kind == "NotApplicable"
            && SecurityAdvisories.Assess(bitlocker with { Product = "Windows 11 Version 26H1 for x64-based Systems", Fixes = [new("10.0.19045.7807", null)] }, win11).Kind == "NotApplicable"
            && SecurityAdvisories.Assess(bitlocker with { Product = "Windows 11 Version 26H1 for x64-based Systems", Fixes = [new("10.0.26300.10300", null)] }, win11).Kind == "Affected"
            && SecurityAdvisories.Assess(bitlocker, win11 with { OsBuild = "19045.7000" }).Kind == "Affected",
            "Windows 11 hosts report ProductName Windows 10; build 22000+ and the official fix branch decide which feature release applies.");
        var win11Updated = win11 with { DisplayVersion = "25H2", PendingUpdateCount = 0, UpdateSearchAtUtc = DateTime.UtcNow.AddHours(-3),
            Products = [new(".NET Framework", "4.8.10008", "Installed"), new(".NET Framework", "4.8.10011.0", "Loaded")] };
        var inbox = advisory with { Product = "Microsoft .NET Framework 3.5 AND 4.8.1 on Windows 11 version 25H2", Fixes = [] };
        Require(SecurityAdvisories.Applicable("Microsoft .NET Framework 3.5 AND 4.8.1 on Windows 11 version 24H2", win11Updated) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 3.5 AND 4.8 on Windows 11 version 21H2 for x64-based Systems", win11Updated) == false
            && SecurityAdvisories.Assess(inbox, win11Updated).Kind == "LatestInstalled"
            && !SecurityAdvisories.Assess(inbox, win11Updated with { PendingUpdateCount = 2 }).IsClosed
            && !SecurityAdvisories.Assess(inbox, win11Updated with { UpdateSearchAtUtc = DateTime.UtcNow.AddDays(-30) }).IsClosed
            && !SecurityAdvisories.Assess(inbox, win11Updated with { RebootPending = true }).IsClosed
            && SecurityAdvisories.Assess(inbox with { Fixes = [new("4.8.09186.0", "KB5031217")] }, win11Updated).Kind == "Fixed",
            "Other feature releases are not applicable; in-box Framework rows without a baseline close only on a fresh, empty Windows Update scan.");
        var line5 = new Dictionary<string, DotnetLine> { ["5.0"] = new("5.0.17", "5.0.17", "eol", [
            new("5.0.17", "5.0.17", new HashSet<string>()), new("5.0.6", "5.0.6", new HashSet<string> { "CVE-2021-31204" })]) };
        var net5 = advisory with { Cve = "CVE-2021-31204", Product = ".NET 5.0", Title = ".NET fixture", Fixes = [] };
        var net5Host = patched with { Products = [new("Microsoft.NETCore.App", "5.0.17", "Installed")] };
        Require(SecurityAdvisories.Assess(net5, net5Host, line5).Kind == "Fixed"
            && SecurityAdvisories.Assess(net5, net5Host with { Products = [new("Microsoft.NETCore.App", "5.0.5", "Installed")] }, line5).Kind == "Affected"
            && SecurityAdvisories.Assess(net5 with { Cve = "CVE-2020-1108" }, net5Host, line5).Kind == "LatestInstalled"
            && SecurityAdvisories.Assess(net5 with { Cve = "CVE-2020-1108" }, net5Host with { Products = [new("Microsoft.NETCore.App", "5.0.14", "Installed")] }, line5).Kind == "UpdateAvailable"
            && !SecurityAdvisories.Assess(net5 with { Cve = "CVE-2020-1108" }, net5Host).IsClosed
            && SecurityAdvisories.ParseDotnetReleases("""{"latest-runtime":"5.0.17","support-phase":"eol","releases":[{"runtime":{"version":"5.0.17"},"aspnetcore-runtime":{"version":"5.0.17"},"cve-list":[{"cve-id":"CVE-2022-29145"}]}]}""")
                .Releases.Single().Cves.Contains("CVE-2022-29145"),
            ".NET rows without an MSRC fix use official release metadata; the newest installed release closes as LatestInstalled and reopens when a newer release exists.");
        var server2019 = patched with { OsName = "Windows Server 2019 Datacenter", OsBuild = "17763.8000",
            Products = [new(".NET Framework", "4.8.03761", "Installed"), new(".NET Framework", "4.8.4515.0", "Loaded")] };
        var dos = advisory with { Product = "Microsoft .NET Framework 3.5 AND 4.8 on Windows Server 2019", Fixes = [new("4.8.4494.03", "KB5012328")] };
        Require(SecurityAdvisories.Assess(dos, server2019).Kind == "Fixed"
            && SecurityAdvisories.Assess(dos, server2019 with { Products = [new(".NET Framework", "4.8.03761", "Installed"), new(".NET Framework", "4.8.4400.0", "Loaded")] }).Kind == "Affected"
            && SecurityAdvisories.Assess(dos, server2019 with { Products = [new(".NET Framework", "4.8.03761", "Installed"), new(".NET Framework", "4.8.4400.0", "Loaded")],
                PendingUpdateCount = 0, UpdateSearchAtUtc = DateTime.UtcNow.AddHours(-1) }).Kind == "LatestInstalled"
            && !SecurityAdvisories.Assess(dos, server2019 with { Products = [new(".NET Framework", "4.8.03761", "Installed")] }).IsClosed
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.8.1 on Windows Server 2022", framework48) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 3.5 AND 4.7.2 on Windows Server 2019", server2019) == false
            && SecurityAdvisories.Applicable("Microsoft Dynamics 365 (on-premises) version 9.1 on Microsoft .NET Framework 3.5 AND 4.8.1", server2019) == false
            && SecurityAdvisories.Applicable("Microsoft .NET Framework 4.8 on Windows 11 version 25H2", win11Updated) == false,
            "Framework patch level comes from the loaded clr.dll, not the registry release; 4.8 and 4.8.1 hosts only match their own product.");
        var line10 = new Dictionary<string, DotnetLine> { ["10.0"] = new("10.0.17", "10.0.17", "active", [
            new("10.0.17", "10.0.17", new HashSet<string>(), new HashSet<string> { "10.0.117", "10.0.403" }),
            new("10.0.16", "10.0.16", new HashSet<string>(), new HashSet<string> { "10.0.116", "10.0.402" })]) };
        var net10 = advisory with { Cve = "CVE-2026-136567", Product = ".NET 10.0 installed on Windows", Title = ".NET fixture",
            Fixes = [new("10.0.116", null), new("10.0.405", null)] };
        var net10Host = patched with { Products = [new("Microsoft.NETCore.App", "10.0.16", "Installed")] };
        Require(SecurityAdvisories.Assess(net10, net10Host, line10).Kind == "Fixed"
            && SecurityAdvisories.Assess(net10 with { Fixes = [new("10.0.403", null)] }, net10Host, line10).Kind == "Affected"
            && !SecurityAdvisories.Assess(net10, net10Host).IsClosed
            && SecurityAdvisories.Assess(net10, net10Host).Kind != "Affected",
            "MSRC .NET FixedBuild values with patch 100+ are SDK versions and must be mapped to the shipped runtime, never compared with 10.0.16 directly.");

        var notifications = new List<SecurityFinding>();
        await job.SaveFindingAsync("AP-Fix", advisory, 10, false, notifications, default, SecurityAdvisories.Assess(advisory, snapshot));
        await db.SaveChangesAsync();
        await job.SaveFindingAsync("AP-Other", advisory, 10, false, notifications, default, SecurityAdvisories.Assess(advisory, snapshot));
        await db.SaveChangesAsync(); await job.PublishNotificationsAsync(default);
        Require(await db.SystemAnnouncements.CountAsync(x => x.SecurityCve == advisory.Cve && x.Status == SystemAnnouncementStatusEnum.發佈) == 1,
            "Two hosts with one CVE must share one current security reminder.");
        await job.SaveFindingAsync("AP-Fix", advisory, 11, false, notifications, default, SecurityAdvisories.Assess(advisory, patched));
        await job.SaveFindingAsync("AP-Other", advisory, 11, false, notifications, default, SecurityAdvisories.Assess(advisory, patched));
        await db.SaveChangesAsync(); await job.PublishNotificationsAsync(default);
        Require(await db.SecurityFindings.Where(x => x.Cve == advisory.Cve).AllAsync(x => x.IsClosed && x.ClosedAtUtc != null)
            && !await db.SystemAnnouncements.AnyAsync(x => x.SecurityCve == advisory.Cve && x.Status == SystemAnnouncementStatusEnum.發佈),
            "Proven repair must close findings and retire the reminder, retaining history.");
        await job.SaveFindingAsync("AP-Fix", advisory, 12, false, notifications, default, SecurityAdvisories.Assess(advisory, snapshot));
        await db.SaveChangesAsync(); await job.PublishNotificationsAsync(default);
        var reopened = await db.SecurityFindings.SingleAsync(x => x.ServerId == "AP-Fix" && x.Cve == advisory.Cve);
        var events = await db.SecurityFindingEvents.Where(x => x.FindingId == reopened.Id).OrderBy(x => x.Id).ToListAsync();
        Require(!reopened.IsClosed && events.Select(x => x.IsClosed).SequenceEqual(new[] { false, true, false }),
            "Reappearance must reopen the same finding and retain open/close/reopen events.");
        var failed = new SecurityScan { RequestedAtUtc = now, ActiveKey = "security-monitoring" };
        var legacy = advisory with { Cve = "CVE-fixture-platform", Product = ".NET 10.0 runtime installed on Linux" };
        await job.SaveFindingAsync("AP-B", legacy, 12, false, notifications, default);
        db.SecurityScans.Add(failed); await db.SaveChangesAsync(); clients.Fail = true;
        await job.RunAsync(failed.Id, default);
        Require(await db.SecurityFindings.Where(x => x.ServerId == "AP-B" && x.Cve == legacy.Cve).AllAsync(x => x.IsClosed),
            "Fresh Windows inventory must close a legacy Linux mismatch even when Microsoft sources fail.");
        Require(!await db.SecurityFindings.Where(x => x.Id == reopened.Id).Select(x => x.IsClosed).SingleAsync(),
            "Source failure or an unreported host must not close a prior finding.");
        var packageAdvisory = new SecurityAdvisory("GHSA-regression", "package fixture", "Example.Package 1.0.0", "High",
            "https://osv.dev/vulnerability/GHSA-regression", now, "package-revision");
        await job.SaveFindingAsync("AP-B", packageAdvisory, 13, true, notifications, default);
        await db.SaveChangesAsync();
        Require(!await db.SecurityFindings.Where(x => x.Cve == packageAdvisory.Cve).Select(x => x.IsClosed).SingleAsync(), "The fixture package finding must start open.");
        await job.ReconcilePackageAsync("AP-B", snapshot.Products[1], [], 14, default);
        await db.SaveChangesAsync();
        Require(await db.SecurityFindings.Where(x => x.ServerId == "AP-B" && x.SourceUrl.StartsWith("https://osv.dev/")).AllAsync(x => x.IsClosed),
            "Successful complete package queries may close advisories that no longer affect that exact version.");
        var full = snapshot with { OsInventoryComplete = true, RuntimeInventoryComplete = true };
        await SecurityInventoryRecorder.RecordAsync(db, "AP-Partial", full, default);
        await db.SaveChangesAsync();
        await job.SaveFindingAsync("AP-Partial", packageAdvisory, 15, true, notifications, default);
        await db.SaveChangesAsync();
        var partial = patched with { CollectedAtUtc = now.AddSeconds(1), Products = [], Error = "fixture active application unavailable",
            OsInventoryComplete = true, RuntimeInventoryComplete = false, PackageInventoryComplete = false };
        await SecurityInventoryRecorder.RecordAsync(db, "AP-Partial", partial, default);
        await db.SaveChangesAsync();
        var current = await db.SecurityInventories.Where(x => x.ServerId == "AP-Partial").OrderByDescending(x => x.Id).FirstAsync();
        Require(current.LastError == null && JsonSerializer.Deserialize<SecurityInventory>(current.SnapshotJson)!.OsBuild == "20348.6019",
            "Partial application failure must persist the fresh OS inventory, not leave old metadata displayed.");
        Require(SecurityAdvisories.Assess(advisory, partial).Kind == "Fixed" && !SecurityAdvisories.Assess(net, partial).IsClosed,
            "Valid OS proof may repair Windows findings while incomplete Runtime inventory remains unknown.");
        db.ProvisioningAgentStatuses.Add(new ProvisioningAgentStatus { ServerId = "AP-Partial", LastSeenAtUtc = now });
        var partialScan = new SecurityScan { RequestedAtUtc = now, ActiveKey = "security-monitoring" };
        db.SecurityScans.Add(partialScan); await db.SaveChangesAsync(); clients.Fail = false;
        await job.RunAsync(partialScan.Id, default);
        Require((await db.SecurityScans.AsNoTracking().SingleAsync(x => x.Id == partialScan.Id)).Status == "Partial"
            && !await db.SecurityFindings.Where(x => x.ServerId == "AP-Partial" && x.Cve == packageAdvisory.Cve).Select(x => x.IsClosed).SingleAsync(),
            "Incomplete application manifests must not close prior package findings through absence or another host's successful query.");
        await SecurityInventoryRecorder.RecordAsync(db, "AP-Partial", partial with { CollectedAtUtc = now.AddSeconds(2),
            OsInventoryComplete = false, OsBuild = "20348.0", Error = "fixture OS failure" }, default);
        await db.SaveChangesAsync();
        var preserved = await db.SecurityInventories.OrderByDescending(x => x.Id).FirstAsync(x => x.ServerId == "AP-Partial");
        Require(preserved.LastError == "fixture OS failure" && JsonSerializer.Deserialize<SecurityInventory>(preserved.SnapshotJson)!.OsBuild == "20348.6019",
            "An actual OS collection failure must preserve the last usable host inventory.");
    }

    private static async Task SecurityPaginationContracts()
    {
        await using var db = new CokerDbContext(new DbContextOptionsBuilder<CokerDbContext>()
            .UseInMemoryDatabase("security-pagination-" + Guid.NewGuid()).Options);
        var empty = await SecurityFindingQuery.LoadAsync(db, 99, false, default);
        Require(empty.Page == 1 && empty.TotalPages == 1 && empty.FirstItem == 0 && empty.LastItem == 0,
            "Empty results must have a valid page and zero range.");
        for (var index = 0; index < 52; index++)
            db.SecurityFindings.Add(new SecurityFinding { FindingKey = "paging-" + index, ServerId = "fixture",
                Cve = "CVE-paging", Product = "product-" + index, IsClosed = index == 51 });
        await db.SaveChangesAsync();
        var first = await SecurityFindingQuery.LoadAsync(db, 1, false, default);
        var second = await SecurityFindingQuery.LoadAsync(db, 2, false, default);
        Require(first.Items.Count == 50 && first.FirstItem == 1 && first.LastItem == 50 && first.Total == 51
            && first.DistinctCves == 1 && first.ClosedCount == 1 && first.TotalPages == 2
            && second.Items.Count == 1 && second.FirstItem == 51 && second.LastItem == 51
            && !first.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)).Any(),
            "Pagination must count host/product details separately from CVEs and exclude closed rows by default.");
        var changed = await db.SecurityFindings.SingleAsync(x => x.Id == second.Items[0].Id);
        changed.EvaluatedAtUtc = DateTime.UtcNow.AddDays(1); await db.SaveChangesAsync();
        var stable = await SecurityFindingQuery.LoadAsync(db, 1, false, default);
        var all = await SecurityFindingQuery.LoadAsync(db, 99, true, default);
        Require(stable.Items.Select(x => x.Id).SequenceEqual(first.Items.Select(x => x.Id))
            && all.Page == 2 && all.Total == 52 && all.Items.Count == 2,
            "Reassessment timestamps must not reorder pages; out-of-range pages must clamp within the selected filter.");
        var job = new SecurityMonitoringJob(db, null!, null!, null!, NullLogger<SecurityMonitoringJob>.Instance);
        var advisory = new SecurityAdvisory("CVE-excluded-fixture", "fixture", ".NET 10.0 runtime installed on Linux", "High",
            "https://msrc.microsoft.com/update-guide/vulnerability/CVE-excluded-fixture", DateTime.UtcNow, "fixture-v1");
        var notices = new List<SecurityFinding>();
        await job.SaveFindingAsync("fixture", advisory, 1, false, notices, default, new("Affected", "legacy mismatch", true));
        await db.SaveChangesAsync();
        await job.SaveFindingAsync("fixture", advisory, 2, false, notices, default, new("NotApplicable", "Windows host excludes Linux"));
        await db.SaveChangesAsync();
        var excluded = await db.SecurityFindings.SingleAsync(x => x.Cve == advisory.Cve);
        var identity = excluded.Id;
        var eventCount = await db.SecurityFindingEvents.CountAsync(x => x.FindingId == identity);
        await job.SaveFindingAsync("fixture", advisory, 3, false, notices, default, new("NotApplicable", "Windows host excludes Linux"));
        await job.SaveFindingAsync("fixture", advisory, 4, false, notices, default, new("Unknown", "incomplete inventory", true));
        await db.SaveChangesAsync();
        var filtered = await SecurityFindingQuery.LoadAsync(db, 1, true, default);
        Require(filtered.Total == 52 && filtered.ExcludedCount == 1 && filtered.ClosedCount == 1
            && !filtered.Items.Any(x => x.Cve == advisory.Cve)
            && await db.SecurityFindings.CountAsync(x => x.Cve == advisory.Cve) == 1
            && excluded.IsClosed && excluded.AssessmentKind == "NotApplicable" && !excluded.NotificationEligible
            && await db.SecurityFindingEvents.CountAsync(x => x.FindingId == identity) == eventCount,
            "Excluded false positives must leave all risk lists, retain one identity, and not revive or append duplicate events on repeated or unknown assessments.");
        await job.SaveFindingAsync("fixture", advisory, 5, false, notices, default, new("Affected", "host now actually affected", true));
        await db.SaveChangesAsync();
        Require(excluded.Id == identity && !excluded.IsClosed && excluded.NotificationEligible
            && await db.SecurityFindings.CountAsync(x => x.Cve == advisory.Cve) == 1,
            "Positive evidence may reopen the same identity after the environment changes, without inserting another finding.");
        await job.SaveFindingAsync("fixture", advisory, 6, false, notices, default, new("Fixed", "official fix installed"));
        await db.SaveChangesAsync();
        var repairedEvents = await db.SecurityFindingEvents.CountAsync(x => x.FindingId == identity);
        await job.SaveFindingAsync("fixture", advisory, 7, false, notices, default, new("Unknown", "source lacks evidence", true));
        await db.SaveChangesAsync();
        Require(excluded.IsClosed && excluded.AssessmentKind == "Fixed"
            && await db.SecurityFindingEvents.CountAsync(x => x.FindingId == identity) == repairedEvents,
            "Missing evidence must not revive repaired findings or duplicate their history.");
    }

    private static void SecurityInventoryScopeContracts()
    {
        var xml = System.Xml.Linq.XDocument.Parse("""
            <configuration><system.applicationHost><sites>
            <site name="ksp" serverAutoStart="true"><application path="/"><virtualDirectory path="/" physicalPath="stopped-root"/><virtualDirectory path="/.well-known" physicalPath="missing-cert"/></application></site>
            <site name="epluse"><application path="/"><virtualDirectory path="/" physicalPath="stopped-root-2"/></application></site>
            <site name="ar-game"><application path="/"><virtualDirectory path="/" physicalPath="stopped-root-3"/></application></site>
            <site name="live" serverAutoStart="false"><application path="/"><virtualDirectory path="/" physicalPath="live-root"/><virtualDirectory path="/.well-known" physicalPath="missing-cert"/><virtualDirectory path="/upload" physicalPath="missing-upload"/></application><application path="/child"><virtualDirectory path="/" physicalPath="child-root"/></application></site>
            </sites></system.applicationHost></configuration>
            """);
        var states = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        { ["ksp"] = "Stopped", ["epluse"] = "Stopped", ["ar-game"] = "Stopped", ["live"] = "Started" };
        var scope = SecurityInventoryScope.Select(xml, states);
        Require(scope.Complete && scope.Roots.OrderBy(x => x).SequenceEqual(new[] { "child-root", "live-root" }),
            "Stopped sites and auxiliary vdirs must not enter the security manifest scope; real child applications must remain included.");
        states.Remove("live");
        Require(!SecurityInventoryScope.Select(xml, states).Complete,
            "Missing live IIS state must remain incomplete instead of guessing from serverAutoStart.");
        Require(!SecurityInventoryScope.Select(System.Xml.Linq.XDocument.Parse("<configuration/>"), states).Complete,
            "An unreadable IIS scope must never be accepted as an empty complete inventory.");
    }

    private sealed class SecurityFixtureClients(string msrc, DateTime date) : IHttpClientFactory
    {
        private string Document => msrc;
        private DateTime Date => date;
        public bool Fail { get; set; }
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(new Handler(this));
        private sealed class Handler(SecurityFixtureClients fixture) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                fixture.Calls++;
                var body = request.RequestUri!.AbsolutePath.EndsWith("/updates", StringComparison.Ordinal)
                    ? JsonSerializer.Serialize(new { value = new[] { new { ID = "2026-Dec", CurrentReleaseDate = fixture.Date } } })
                    : request.RequestUri.AbsolutePath.EndsWith("/2026-Dec", StringComparison.Ordinal) ? fixture.Document : "{}";
                return Task.FromResult(new HttpResponseMessage(fixture.Fail ? System.Net.HttpStatusCode.ServiceUnavailable : System.Net.HttpStatusCode.OK)
                { Content = new StringContent(body) });
            }
        }
    }
}
