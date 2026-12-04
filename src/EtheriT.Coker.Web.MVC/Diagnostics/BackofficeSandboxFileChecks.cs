using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.FileManagement;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Directory = System.IO.Directory;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task FilePurgeMissingRoot(BackofficeSandbox box)
    {
        const long missingSite = 999000000;
        const long healthySite = 999000001;
        var root = Path.Combine(box.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "purge-fixture");
        Directory.CreateDirectory(Path.Combine(root, "diagnostics"));
        var paths = new UploadPathResolver(Options.Create(new VirtualDirectory
        {
            UploadRoots = new Dictionary<string, string> { ["fixture"] = root }
        }));
        box.Db.Websites.Add(new Website { Id = missingSite, OrgName = "not-installed", Title = "未架設站台", Type = "web", Locale = "zh-tw" });
        var absent = new FileUpload { FK_WebsiteId = missingSite, GuidKey = Guid.NewGuid(), IsDeleted = true,
            OriginalFileName = "absent.txt", DownloadFileName = "/upload/not-installed/absent.txt", ContentType = "text/plain" };
        var available = new FileUpload { FK_WebsiteId = healthySite, GuidKey = Guid.NewGuid(), IsDeleted = true,
            OriginalFileName = "available.txt", DownloadFileName = "/upload/diagnostics/available.txt", ContentType = "text/plain" };
        box.Db.FileUploads.AddRange(absent, available);
        await box.Db.SaveChangesAsync();
        var absentRecycle = new FileRecycleBinItem { FK_WebsiteId = missingSite, FK_FileUploadId = absent.Id,
            RecycledTime = DateTime.Now.AddDays(-90) };
        var availableRecycle = new FileRecycleBinItem { FK_WebsiteId = healthySite, FK_FileUploadId = available.Id,
            RecycledTime = DateTime.Now.AddDays(-90) };
        box.Db.FileRecycleBinItems.AddRange(absentRecycle, availableRecycle);
        await box.Db.SaveChangesAsync();
        var availableOriginal = paths.GetPhysicalPathFromDownloadFileName("diagnostics", available.DownloadFileName!);
        await File.WriteAllTextAsync(availableOriginal, "fixture-only");
        var availablePath = FileRecycleStorage.MoveToRecycleBin(paths, "diagnostics", new[] { available }).Single().RecyclePath;
        var scanner = new PurgeReferenceFixture();
        var worker = new FileCleanupWorking(box.Db, scanner, paths,
            box.Services.GetRequiredService<FileReferenceIndexingService>(),
            box.Services.GetRequiredService<BackgroundTaskService>(), Options.Create(new FileCleanupOptions()),
            NullLogger<FileCleanupWorking>.Instance);
        box.Db.ChangeTracker.Clear();
        await worker.PurgeExpiredRecycleBinAsync();
        box.Db.ChangeTracker.Clear();
        Require(!Directory.Exists(Path.Combine(root, "not-installed"))
            && await box.Db.FileRecycleBinItems.AsNoTracking().AnyAsync(item => item.Id == absentRecycle.Id && !item.IsDeleted)
            && !File.Exists(availablePath)
            && await box.Db.FileRecycleBinItems.IgnoreQueryFilters().AsNoTracking().AnyAsync(item => item.Id == availableRecycle.Id && item.IsDeleted)
            && scanner.Visited.SequenceEqual(new[] { healthySite }),
            "An absent website root must preserve its recycle entries without creating a directory or blocking the next website.");

        Directory.CreateDirectory(Path.Combine(root, "not-installed"));
        var restoredOriginal = paths.GetPhysicalPathFromDownloadFileName("not-installed", absent.DownloadFileName!);
        await File.WriteAllTextAsync(restoredOriginal, "restored-fixture");
        var restoredPath = FileRecycleStorage.MoveToRecycleBin(paths, "not-installed", new[] { absent }).Single().RecyclePath;
        scanner.Visited.Clear();
        await worker.PurgeExpiredRecycleBinAsync();
        box.Db.ChangeTracker.Clear();
        Require(!File.Exists(restoredPath) && scanner.Visited.SequenceEqual(new[] { missingSite })
            && await box.Db.FileRecycleBinItems.IgnoreQueryFilters().AnyAsync(item => item.Id == absentRecycle.Id && item.IsDeleted),
            "Restoring the root must allow the retained recycle entry to be processed on the next run.");

        // Reuse the original entry rather than create a duplicate file/recycle key.
        var retryEntry = await box.Db.FileRecycleBinItems.IgnoreQueryFilters().SingleAsync(item => item.Id == availableRecycle.Id);
        retryEntry.IsDeleted = false;
        await box.Db.SaveChangesAsync();
        scanner.Fail = true;
        var failed = false;
        try { await worker.PurgeExpiredRecycleBinAsync(); }
        catch (IOException) { failed = true; }
        Require(failed, "A non-directory failure must not be silently treated as a skipped website.");
    }

    private sealed class PurgeReferenceFixture : IFileReferenceScanner
    {
        public List<long> Visited { get; } = new();
        public bool Fail { get; set; }
        public Task<HashSet<long>> GetReferencedFileIdsAsync(long websiteId, CancellationToken cancellationToken = default)
        {
            Visited.Add(websiteId);
            if (Fail) throw new IOException("Simulated scan failure.");
            return Task.FromResult(new HashSet<long>());
        }
    }

    private static void FilePathBoundary(BackofficeSandbox box)
    {
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        var root = Path.GetFullPath(paths.GetRootPath("diagnostics"));
        var safe = Path.GetFullPath(paths.GetPhysicalPath("diagnostics", "files/probe.txt"));
        Require(safe.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "A normal file path escaped the upload root.");
        Require(Path.GetFullPath(paths.GetPhysicalPath("diagnostics", ".")) == root, "Upload root itself was rejected.");
        foreach (var input in new[] { "../outside.txt", "..\\outside.txt",
            "../" + Path.GetFileName(root) + "-other/outside.txt", "..\\" + Path.GetFileName(root) + "-other\\outside.txt" })
        {
            var rejected = false;
            try { paths.GetPhysicalPath("diagnostics", input); }
            catch { rejected = true; }
            Require(rejected, "A traversal or sibling-prefix path was accepted.");
        }
    }

    private static async Task FileRecycle(BackofficeSandbox box)
    {
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        var path = paths.GetPhysicalPath("diagnostics", "diagnostics.txt");
        await File.WriteAllTextAsync(path, "diagnostics-file");
        var file = new FileUpload
        {
            FK_WebsiteId = 999000001, GuidKey = Guid.NewGuid(), ContentType = "text/plain",
            OriginalFileName = "diagnostics.txt", DownloadFileName = "/upload/diagnostics/diagnostics.txt", Size = 16
        };
        box.Db.FileUploads.Add(file); await box.Db.SaveChangesAsync();
        var id = file.Id;
        box.Db.FileCleanupCandidates.Add(new FileCleanupCandidate
        {
            FK_WebsiteId = 999000001, FK_FileUploadId = id, Reason = "檢測未引用檔案",
            FirstDetectedTime = DateTime.Now, LastConfirmedTime = DateTime.Now
        });
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();
        var service = box.Services.GetRequiredService<IFileManagementAppService>();
        await service.MoveToRecycleBinAsync(id); box.Db.ChangeTracker.Clear();
        Require(!File.Exists(path) && (await service.GetRecycleBinFilesAsync()).Any(row => row.Id == id), "File was not moved to the recycle bin.");
        await service.RestoreFromRecycleBinAsync(id); box.Db.ChangeTracker.Clear();
        Require(File.Exists(path) && await File.ReadAllTextAsync(path) == "diagnostics-file", "Restored file contents differ.");
        Require(!(await box.Db.FileUploads.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == id)).IsDeleted, "Restored file remains deleted.");
        await service.MoveToRecycleBinAsync(id);
        await service.PermanentlyDeleteAsync(id); box.Db.ChangeTracker.Clear();
        Require(!File.Exists(path) && !(await service.GetRecycleBinFilesAsync()).Any(row => row.Id == id), "File was not permanently deleted.");
    }
}
