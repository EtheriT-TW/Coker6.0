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
        db.SecurityScans.Add(failed); await db.SaveChangesAsync(); clients.Fail = true;
        await job.RunAsync(failed.Id, default);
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
