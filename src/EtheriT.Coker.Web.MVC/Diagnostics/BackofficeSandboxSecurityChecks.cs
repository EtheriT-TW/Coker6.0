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
            [new("Microsoft.NETCore.App", "10.0.1", "Installed"), new("Example.Package", "1.0.0", "NuGet")]);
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
        await job.SaveFindingAsync("AP-A", parsed, 2, false, notices, default);
        await db.SaveChangesAsync();
        Require(await db.SystemAnnouncements.CountAsync() == 1 && await db.SecurityFindings.CountAsync() == 1,
            "Repeated findings must not duplicate announcements.");
        var announcement = await db.SystemAnnouncements.SingleAsync();
        Require(announcement.SystemAdministratorsOnly && !announcement.Content.Contains("<script>"), "Security announcements must be restricted and HTML encoded.");
        await job.SaveFindingAsync("AP-A", parsed with { Severity = "Critical", Revision = "upgraded", UpdatedAtUtc = now.AddSeconds(1) }, 3, false, notices, default);
        await db.SaveChangesAsync();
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
        Require((await service.GetPage(1, 10)).TotalCount == 3, "System maintenance users must see security and ordinary announcements.");
        var role = await db.Roles.SingleAsync(x => x.Id == 999000001);
        role.Type = RoleTypeEnum.後台;
        await db.SaveChangesAsync();
        Require((await service.GetSummaries()).Count == 1 && (await service.GetPage(1, 10)).TotalCount == 1
            && await service.GetDetail(announcement.Id) == null, "Ordinary users must not see security summary counts, pages or direct details.");
        var controller = new SecurityMonitoringController(user, db, job);
        Require(await controller.Index() is ForbidResult && await controller.Check(default) is ForbidResult
            && await controller.InventoryHistory("AP-A", default) is ForbidResult, "All security endpoints must deny non-system users.");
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
