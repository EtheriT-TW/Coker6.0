using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.Templates;
using EtheriT.Coker.Application.Shared.Templates;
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

    private static async Task FileSharedUsage(BackofficeSandbox box)
    {
        const long site = 999000001;
        const int componentImage = (int)FileBindTypeEnum.元件圖片;
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        var files = box.Services.GetRequiredService<IFileUploadAppService>();
        async Task<(FileUpload File, string Path)> NewFile(string name)
        {
            var path = paths.GetPhysicalPath("diagnostics", name);
            await File.WriteAllTextAsync(path, name);
            var file = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/png",
                OriginalFileName = name, DownloadFileName = "/upload/" + name, Size = name.Length };
            box.Db.FileUploads.Add(file); await box.Db.SaveChangesAsync();
            return (file, path);
        }

        // One upload used by two records.
        var shared = await NewFile("shared.png");
        box.Db.FileBinds.AddRange(new[] { 101L, 102L }.Select(sid => new FileBind
        {
            Guid = Guid.NewGuid(), Name = "shared-" + sid, Sid = sid, type = componentImage, num = 1, SerNo = 500,
            MediaLink = "", FK_FileUploadId = shared.File.Id
        }));
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();
        var images = await files.getImgsFiles(new() { Sid = [101, 102], Type = componentImage, Size = 1 });
        Require(images.Select(row => row.Sid).SequenceEqual([101L, 102L]) && images.All(row => row.Id == shared.File.Id)
            && images.Select(row => row.Name).SequenceEqual(["shared-101", "shared-102"]),
            "Every record sharing an upload must receive its own image.");
        Require(!(await files.deleteFile(shared.File.GuidKey)).Success && File.Exists(shared.Path)
            && await box.Db.FileBinds.AsNoTracking().CountAsync(row => row.FK_FileUploadId == shared.File.Id && !row.IsDeleted) == 2,
            "Deleting by file must not remove a file or usage that is still active.");
        Success(await files.deleteFileById(new() { Sid = 101, Type = componentImage, Fid = [shared.File.Id] }));
        box.Db.ChangeTracker.Clear();
        Require(File.Exists(shared.Path) && await box.Db.FileBinds.AsNoTracking()
            .AnyAsync(row => row.FK_FileUploadId == shared.File.Id && row.Sid == 102 && !row.IsDeleted),
            "Removing one usage must keep the other usage and the file.");
        Success(await files.deleteFileById(new() { Sid = 102, Type = componentImage, Fid = [shared.File.Id] }));
        box.Db.ChangeTracker.Clear();
        Require(!File.Exists(shared.Path) && await box.Db.FileRecycleBinItems.AnyAsync(row => row.FK_FileUploadId == shared.File.Id),
            "Removing the last usage must recycle the file.");

        // Page content refers to files by path and has no FileBind.
        var content = await NewFile("content.png");
        var article = new Article { FK_WebsiteId = site, Title = "內容圖片", SaveHtml = "<img src='/upload/diagnostics/content.png'>" };
        box.Db.Article.Add(article); await box.Db.SaveChangesAsync();
        Require(!(await files.deleteFile(content.File.GuidKey)).Success && File.Exists(content.Path),
            "A file used only by page content must not be recycled.");
        article.SaveHtml = ""; await box.Db.SaveChangesAsync();
        Success(await files.deleteFile(content.File.GuidKey));
        Require(!File.Exists(content.Path), "An unreferenced file must be recycled.");

        // Versions left by the image editor: asking changes nothing, and a version still in use is kept.
        var oldVersion = await NewFile("edited-old.png");
        var newVersion = await NewFile("edited-new.png");
        article.SaveHtml = "<img src='/upload/diagnostics/edited-new.png'>"; await box.Db.SaveChangesAsync();
        List<Guid> versions = [oldVersion.File.GuidKey, newVersion.File.GuidKey, Guid.NewGuid()];
        var unused = await files.UnusedImagesAsync(new() { Keys = versions });
        Success(unused);
        Require(unused.Object is Guid[] unusedKeys && unusedKeys.SequenceEqual([oldVersion.File.GuidKey]) && File.Exists(oldVersion.Path),
            "Only the unused version must be offered, without touching the file.");
        var unusedByPath = await files.UnusedImagesAsync(new() { Paths =
            ["https://example.test/upload/diagnostics/edited-old.png?v=1", "/upload/diagnostics/edited-new.png", "/upload/diagnostics/missing.png"] });
        Success(unusedByPath);
        Require(unusedByPath.Object is Guid[] unusedPathKeys && unusedPathKeys.SequenceEqual([oldVersion.File.GuidKey]),
            "Looking up by address must find the same unused version only.");
        var recycled = await files.UnusedImagesAsync(new() { Keys = versions, Recycle = true });
        Success(recycled);
        Require(recycled.Object is 1 && !File.Exists(oldVersion.Path) && File.Exists(newVersion.Path),
            "Only the unused version must be recycled.");

        // Header sliders: only images that nothing else uses are recycled after the header is saved.
        var kept = await NewFile("header-kept.png");
        var dropped = await NewFile("header-dropped.png");
        article.SaveHtml = "<img src='/upload/diagnostics/header-kept.png'>"; await box.Db.SaveChangesAsync();
        var templates = box.Services.GetRequiredService<ITemplatesApplicationService>();
        Success(await templates.saveDefaultHeader(new HeaderTemplateDto { ContentConfig = new() { Sliders = [
            new() { DesktopImage = kept.File.DownloadFileName, MobileImage = dropped.File.DownloadFileName }] } }));
        Success(await templates.saveDefaultHeader(new HeaderTemplateDto { ContentConfig = new() }));
        Require(File.Exists(kept.Path) && !File.Exists(dropped.Path),
            "Removing header images must keep the one still used elsewhere and recycle the unused one.");
    }

    private static async Task FilePathChangeCheck(BackofficeSandbox box)
    {
        const long site = 999000001;
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        var service = box.Services.GetRequiredService<IFileManagementAppService>();
        string Physical(string path) => paths.GetPhysicalPath("diagnostics", path);
        FileUpload Upload(string path, long website = site) => new() { FK_WebsiteId = website, GuidKey = Guid.NewGuid(), ContentType = "image/png",
            OriginalFileName = Path.GetFileName(path), DownloadFileName = "/upload/" + path, Size = 1 };

        Directory.CreateDirectory(Physical("path-old"));
        await File.WriteAllTextAsync(Physical("path-old/舊圖 (1).png"), "picture");
        var picture = Upload("path-old/舊圖 (1).png");
        var foreign = Upload("path-old/舊圖 (1).png", site + 1);
        var fixedFile = Upload("banner/banner1.jpg");
        box.Db.FileUploads.AddRange(picture, foreign, fixedFile); await box.Db.SaveChangesAsync();
        var usage = new FileBind { Guid = Guid.NewGuid(), Name = "舊圖", Sid = 601, type = (int)FileBindTypeEnum.產品, num = 1, SerNo = 500,
            MediaLink = "/upload/path-old/舊圖 (1).png", FK_FileUploadId = picture.Id };
        var otherUsage = new FileBind { Guid = Guid.NewGuid(), Name = "舊圖", Sid = 602, type = (int)FileBindTypeEnum.產品, num = 1, SerNo = 500,
            MediaLink = "/upload/path-old/舊圖 (1).png", FK_FileUploadId = foreign.Id };
        var content = new JsonObject { CacheKey = "diagnostics-path", FK_WebsiteId = site, Json =
            "<img src=\"/upload/path-old/%E8%88%8A%E5%9C%96%20(1).png\"><img src=\"https://other.invalid/upload/path-old/舊圖 (1).png\">"
            + "{\"src\":\"\\/upload\\/diagnostics\\/path-old\\/\\u820a\\u5716 (1).png\"} /upload/path-older/a.png" };
        box.Db.FileBinds.AddRange(usage, otherUsage); box.Db.JsonObjects.Add(content);
        box.Db.FileReferences.Add(new FileReference { FK_WebsiteId = site, FK_FileUploadId = fixedFile.Id, SourceType = "Header", SourceId = site,
            SourceState = "LegacyFileConvention", SourceField = "LegacyHeaderFiles", NormalizedPath = "/upload/banner/banner1.jpg", OccurrenceCount = 1 });
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();

        FilePathUsageRequestDto Move(string path) => new() { Items = [new() { Path = path, IsDirectory = true }], Destination = "path-new" };
        Require((await service.GetPathUsageAsync(Move("path-old"))).PlaceCount == 2, "The usages must be reported before the folder is moved.");
        Require((await service.GetPathUsageAsync(Move("banner"))).BlockedReason != null, "Files read from a fixed location must not be moved.");
        Require(await service.GetPathUsageAsync(Move("path-unused")) is { PlaceCount: 0, BlockedReason: null }, "An unused folder must not ask anything.");

        // A failed physical move must not change any stored path.
        var change = new FilePathChange(box.Db, site, "diagnostics", [new FilePathRule("path-old", "path-new/path-old", true)]);
        var failed = false;
        try { await change.ApplyAsync(1, () => throw new IOException("diagnostics"), () => { }); }
        catch (IOException) { failed = true; }
        Require(failed && (await box.Db.FileUploads.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).DownloadFileName == "/upload/path-old/舊圖 (1).png",
            "A failed move must leave the stored paths unchanged.");

        Directory.CreateDirectory(Physical("path-new"));
        await change.ApplyAsync(1, () => Directory.Move(Physical("path-old"), Physical("path-new/path-old")),
            () => Directory.Move(Physical("path-new/path-old"), Physical("path-old")));
        box.Db.ChangeTracker.Clear();
        var uploads = await box.Db.FileUploads.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.DownloadFileName);
        var links = await box.Db.FileBinds.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.MediaLink);
        var json = (await box.Db.JsonObjects.AsNoTracking().SingleAsync(item => item.Id == content.Id)).Json;
        Require(File.Exists(Physical("path-new/path-old/舊圖 (1).png")) && uploads[picture.Id] == "/upload/path-new/path-old/舊圖 (1).png"
            && links[usage.Id] == "/upload/path-new/path-old/舊圖 (1).png", "The file, its record and its usage must all have the new path.");
        Require(uploads[foreign.Id] == "/upload/path-old/舊圖 (1).png" && links[otherUsage.Id] == "/upload/path-old/舊圖 (1).png",
            "Another website with the same path must not change.");
        Require(json == "<img src=\"/upload/path-new/path-old/%E8%88%8A%E5%9C%96%20(1).png\"><img src=\"https://other.invalid/upload/path-old/舊圖 (1).png\">"
            + "{\"src\":\"\\/upload\\/diagnostics\\/path-new/path-old\\/\\u820a\\u5716 (1).png\"} /upload/path-older/a.png",
            "Only this website's own paths must change, whichever way they are written.");
    }

    private static async Task FileMediaLibrary(BackofficeSandbox box)
    {
        const long site = 999000001;
        const int component = (int)FileBindTypeEnum.元件圖片;
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        var files = box.Services.GetRequiredService<IFileUploadAppService>();
        async Task<FileUpload> NewFile(string name, string contentType = "image/png", long website = site, bool encrypted = false)
        {
            if (website == site) await File.WriteAllTextAsync(paths.GetPhysicalPath("diagnostics", name), name);
            var file = new FileUpload { FK_WebsiteId = website, GuidKey = Guid.NewGuid(), ContentType = contentType,
                OriginalFileName = name, DownloadFileName = "/upload/" + name, Size = name.Length, IsEncryption = encrypted };
            box.Db.FileUploads.Add(file); await box.Db.SaveChangesAsync();
            return file;
        }
        FileBind Usage(FileUpload file, long sid, int type) => new()
        {
            Guid = Guid.NewGuid(), Name = file.OriginalFileName, Sid = sid, type = type, num = 1, SerNo = 500,
            MediaLink = "", FK_FileUploadId = file.Id
        };

        var logo = await NewFile("library-logo.png");
        var small = await NewFile("library-logo-small.png");
        var avatar = await NewFile("library-avatar.png");
        var secret = await NewFile("library-secret.png", encrypted: true);
        var foreign = await NewFile("library-foreign.png", website: site + 1);
        var frame = await NewFile("library-frame.png");
        var frameChild = await NewFile("library-frame-2.png");
        var document = await NewFile("library-manual.pdf", "application/pdf");
        var avif = await NewFile("library-share.avif", "image/avif");
        box.Db.FileBindMores.AddRange(
            new FileBindMore { type = (int)FileBindMoreEnum.壓縮圖片, FK_FileBindGuid = logo.GuidKey, FK_FileUploadId = small.Id },
            new FileBindMore { type = (int)FileBindMoreEnum.立體圖片, FK_FileBindGuid = frame.GuidKey, FK_FileUploadId = frameChild.Id });
        box.Db.FileBinds.AddRange(Usage(logo, 201, component), Usage(avatar, 1, (int)FileBindTypeEnum.大頭貼));
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();

        var images = await files.getMediaLibrary(new() { Kind = "image", Keyword = "library-" });
        Require(images.Items.Select(item => item.Id).SequenceEqual([avif.Id, logo.Id]) && images.Total == 2 && images.PageCount == 1,
            "The library must hide derived sizes, 360 frames, avatars, encrypted files, documents and other websites.");
        var row = images.Items.Single(item => item.Id == logo.Id);
        Require(row.UsageCount == 1 && row.UsageNames.SequenceEqual(["元件"]) && row.Path == "/upload/diagnostics/library-logo.png" && row.RelativePath == "library-logo.png"
            && row.StoredName == "library-logo.png",
            "The library must report the usage count and a readable path.");
        Require((await files.getMediaLibrary(new() { Kind = "file", Keyword = "library-" })).Items.Single().Id == document.Id
            && (await files.getMediaLibrary(new() { Kind = "image", Keyword = "library-", Formats = "image/png" })).Items.Single().Id == logo.Id,
            "File kind and format filters must be applied.");
        var first = await files.getMediaLibrary(new() { Kind = "image", Keyword = "library-", PageSize = 1 });
        var second = await files.getMediaLibrary(new() { Kind = "image", Keyword = "library-", PageSize = 1, Page = 2 });
        Require(first.PageCount == 2 && first.Items.Single().Id == avif.Id && second.Page == 2 && second.Items.Single().Id == logo.Id,
            "Paging must return every file once.");

        // Folders, stored names and pasted paths. The files are only listed here, so no physical file is needed.
        var product = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/avif", OriginalFileName = "機油.jpg",
            DownloadFileName = "/upload/Product/3f2a9c10-aaaa.avif", Size = 1 };
        var productSmall = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/avif", OriginalFileName = "機油.jpg",
            DownloadFileName = "/upload/Product/7b41d2e8-bbbb.avif", Size = 1 };
        var custom = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/png", OriginalFileName = "活動.png",
            DownloadFileName = "/upload/diagnostics/活動/2026/banner.png", Size = 1 };
        box.Db.FileUploads.AddRange(product, productSmall, custom); await box.Db.SaveChangesAsync();
        box.Db.FileBindMores.Add(new FileBindMore { type = (int)FileBindMoreEnum.壓縮圖片, FK_FileBindGuid = product.GuidKey, FK_FileUploadId = productSmall.Id });
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();
        // The page refers to the small image only, which still counts as using the original.
        box.Db.FileReferences.Add(new FileReference { FK_WebsiteId = site, FK_FileUploadId = productSmall.Id, SourceType = "WebMenu", SourceId = 501,
            SourceState = "Published", SourceField = "Html", NormalizedPath = productSmall.DownloadFileName!, OccurrenceCount = 1 });
        box.Db.FileBinds.Add(Usage(product, 502, (int)FileBindTypeEnum.產品));
        // A video cover has no binding of its own; its path is stored on the video.
        var cover = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/avif", OriginalFileName = "cover.avif",
            DownloadFileName = "/upload/ExternalVideoThumbnail/cover.avif", Size = 1 };
        var video = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "youtube", OriginalFileName = "video",
            DownloadFileName = "https://www.youtube.com/watch?v=diagnostics", Size = 0 };
        box.Db.FileUploads.AddRange(cover, video); await box.Db.SaveChangesAsync();
        var videoUsage = Usage(video, 502, (int)FileBindTypeEnum.產品);
        videoUsage.AreaKey = "external-video-meta:v1:auto|/upload/diagnostics/ExternalVideoThumbnail/cover.avif";
        box.Db.FileBinds.Add(videoUsage);
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();
        var scanner = box.Services.GetRequiredService<IFileReferenceScanner>();
        var references = await box.Services.GetRequiredService<IFileManagementAppService>().GetFileReferencesAsync(cover.Id);
        Require((await scanner.GetReferencedFileIdsAsync(site)).Contains(cover.Id) && references.References.Single().SourceId == 502,
            "A cover used by an external video must not be treated as an unused file.");
        // Names with spaces or brackets, escaped JSON and doubly encoded attributes must all protect the file.
        var named = new[] { "舊圖 (1).jpg", "舊圖 (2).jpg", "跳脫.jpg", "兩次編碼.jpg" }.Select(name => new FileUpload
        {
            FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/jpeg", OriginalFileName = name,
            DownloadFileName = "/upload/ordImage/" + name, Size = 1
        }).ToList();
        box.Db.FileUploads.AddRange(named);
        box.Db.JsonObjects.AddRange(
            new JsonObject { CacheKey = "diagnostics-image-1", FK_WebsiteId = site, Json = "<img src=\"/upload/diagnostics/ordImage/舊圖 (1).jpg\">" },
            new JsonObject { CacheKey = "diagnostics-image-2", FK_WebsiteId = site, Json = "{\"src\":\"\\/upload\\/ordImage\\/\\u8df3\\u812b.jpg\"}" },
            new JsonObject { CacheKey = "diagnostics-image-3", FK_WebsiteId = site, Json = "<div data-html=\"&lt;img src=&amp;quot;/upload/ordImage/兩次編碼.jpg&amp;quot;&gt;\">" });
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();
        var protectedIds = await scanner.GetReferencedFileIdsAsync(site);
        Require(named.Select(item => protectedIds.Contains(item.Id)).SequenceEqual([true, false, true, true]),
            "Every referenced name must be protected, and a similar unused name must not.");
        box.Db.FileUploads.RemoveRange(await box.Db.FileUploads.Where(item => item.DownloadFileName!.StartsWith("/upload/ordImage/")).ToListAsync());
        await box.Db.SaveChangesAsync(); box.Db.ChangeTracker.Clear();
        var overview = await files.getMediaLibrary(new() { Kind = "image", IncludeFolders = true });
        foreach (var (usage, expected) in new[] { ("product", product), ("page", product), ("video-cover", cover), ("component", logo) })
            Require((await files.getMediaLibrary(new() { Kind = "image", Usage = usage })).Items.Single().Id == expected.Id
                && overview.Usages!.Single(item => item.Key == usage).Count == 1, $"Files used by {usage} must be listed there.");
        var unused = await files.getMediaLibrary(new() { Kind = "image", Usage = "unused" });
        Require(unused.Items.Any(item => item.Id == custom.Id) && unused.Items.All(item => item.UsageCount == 0)
            && overview.Usages!.Single(item => item.Key == "unused").Count == unused.Total, "Unused files must be listed separately.");
        var folders = overview.Folders!;
        Require(!folders.Any(item => item.Path is "Product" or "ExternalVideoThumbnail")
            && folders.Any(item => item.Path == "活動" && item.Name == "活動" && item.Count == 1) && folders.Any(item => item.Path == "活動/2026" && item.Name == "2026"),
            "Only folders that are not created by the system must be listed, with their original names.");
        Require((await files.getMediaLibrary(new() { Kind = "image", Folder = "活動" })).Items.Single().Id == custom.Id,
            "A folder must include its subfolders and nothing else.");
        foreach (var keyword in new[] { "3f2a9c10", "7b41d2e8-bbbb.avif", "機油", "/upload/Product/3f2a9c10-aaaa.avif",
            "https://example.invalid/upload/diagnostics/Product/7b41d2e8-bbbb.avif?v=1", @"D:\upload\diagnostics\Product\3f2a9c10-aaaa.avif" })
            Require((await files.getMediaLibrary(new() { Kind = "image", Keyword = keyword })).Items.Single().Id == product.Id,
                $"Searching {keyword} must find the original image.");
        var jumped = await files.getMediaLibrary(new() { Kind = "image", Folder = "Product", Keyword = "/upload/diagnostics/%E6%B4%BB%E5%8B%95/" });
        Require(jumped.IsFolderPath && jumped.Folder == "活動" && jumped.Items.Single().Id == custom.Id, "A pasted folder path must switch to that folder.");

        // Binding reuses the upload, and repeating it does not create another usage.
        var uploads = await box.Db.FileUploads.CountAsync();
        for (var i = 0; i < 2; i++)
        {
            var bound = await files.bindMediaLibraryFile(new() { FileUploadId = logo.Id, Type = component, Sid = 202, SerNo = 500 });
            Success(bound);
            Require(bound.Files!.Single().Id == logo.Id, "Binding must return the existing file.");
        }
        Require(await box.Db.FileUploads.CountAsync() == uploads
            && await box.Db.FileBinds.CountAsync(bind => bind.FK_FileUploadId == logo.Id && bind.Sid == 202 && !bind.IsDeleted) == 1,
            "Binding must not copy the file or duplicate the usage.");
        Success(await files.bindMediaLibraryFile(new() { FileUploadId = logo.Id, Type = (int)FileBindTypeEnum.網站Logo, Sid = site, SerNo = 500 }));
        Require((await box.Db.Websites.AsNoTracking().SingleAsync(website => website.Id == site)).Logo == logo.DownloadFileName,
            "Choosing a library image as the logo must update the website.");

        // Products need a display size and a thumbnail; missing ones are created once and shared by later usages.
        using (var picture = new ImageMagick.MagickImage(ImageMagick.MagickColors.White, 1200, 800))
        {
            picture.Format = ImageMagick.MagickFormat.Png;
            await File.WriteAllBytesAsync(paths.GetPhysicalPath("diagnostics", "library-photo.png.tmp"), picture.ToByteArray());
        }
        var photo = await NewFile("library-photo.png");
        File.Move(paths.GetPhysicalPath("diagnostics", "library-photo.png.tmp"), paths.GetPhysicalPath("diagnostics", "library-photo.png"), true);
        async Task<List<FileUpload>> PhotoSizes()
        {
            box.Db.ChangeTracker.Clear();
            return await (from more in box.Db.FileBindMores.AsNoTracking()
                          join child in box.Db.FileUploads.AsNoTracking() on more.FK_FileUploadId equals (long?)child.Id
                          where !more.IsDeleted && more.type == (int)FileBindMoreEnum.壓縮圖片 && more.FK_FileBindGuid == photo.GuidKey
                          orderby child.Id select child).ToListAsync();
        }
        async Task UsePhoto(long productId) => Success(await files.bindMediaLibraryFile(new()
            { FileUploadId = photo.Id, Type = (int)FileBindTypeEnum.產品, Sid = productId, SerNo = 500 }));
        uint WidthOf(FileUpload upload)
        {
            using var saved = new ImageMagick.MagickImage(paths.GetPhysicalPathFromDownloadFileName("diagnostics", upload.DownloadFileName!));
            return saved.Width;
        }
        await UsePhoto(601);
        var created = await PhotoSizes();
        Require(created.Count == 2 && created.Select(WidthOf).SequenceEqual([1000u, 300u]), "A product image must get its missing display size and thumbnail.");
        await UsePhoto(602);
        Require((await PhotoSizes()).Select(item => item.Id).SequenceEqual(created.Select(item => item.Id)), "Existing sizes must be reused.");
        File.Delete(paths.GetPhysicalPathFromDownloadFileName("diagnostics", created[1].DownloadFileName!));
        await UsePhoto(603);
        var repaired = await PhotoSizes();
        Require(repaired.Count == 2 && repaired[0].Id == created[0].Id && WidthOf(repaired[1]) == 300, "Only the missing size must be created again.");

        // Replacing a custom ad removes only that ad's old usage.
        const int customAd = (int)FileBindTypeEnum.自訂廣告;
        Success(await files.bindMediaLibraryFile(new() { FileUploadId = logo.Id, Type = customAd, Sid = 301, SerNo = 500 }));
        Success(await files.bindMediaLibraryFile(new() { FileUploadId = avif.Id, Type = customAd, Sid = 301, SerNo = 500 }));
        box.Db.ChangeTracker.Clear();
        Require((await box.Db.FileBinds.AsNoTracking().Where(bind => bind.Sid == 301 && bind.type == customAd && !bind.IsDeleted).ToListAsync())
                .Single().FK_FileUploadId == avif.Id && File.Exists(paths.GetPhysicalPath("diagnostics", "library-logo.png")),
            "Replacing a custom ad must keep the old file for its other usages.");

        foreach (var (file, type, sid) in new[]
        {
            (secret, component, 401L), (foreign, component, 401L), (avatar, component, 401L), (small, component, 401L),
            (frame, component, 401L), (document, component, 401L), (avif, (int)FileBindTypeEnum.分享圖示, 401L),
            (logo, (int)FileBindTypeEnum.大頭貼, 401L), (logo, (int)FileBindTypeEnum.網站圖示, site), (logo, (int)FileBindTypeEnum.網站Logo, site + 1)
        })
            Require(!(await files.bindMediaLibraryFile(new() { FileUploadId = file.Id, Type = type, Sid = sid })).Success,
                $"Binding {file.OriginalFileName} to type {type} must be rejected.");
        File.Delete(paths.GetPhysicalPath("diagnostics", "library-manual.pdf"));
        Require(!(await files.bindMediaLibraryFile(new() { FileUploadId = document.Id, Type = (int)FileBindTypeEnum.文章檔案, Sid = 401 })).Success
            && !await box.Db.FileBinds.AnyAsync(bind => bind.Sid == 401), "Rejected files must not leave a usage behind.");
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

    private static async Task ProductImageNames(BackofficeSandbox box)
    {
        const long site = 999000001;
        var service = box.Services.GetRequiredService<IFileUploadAppService>();
        var product = new Prod { FK_WebsiteId = site, Title = "保溫瓶", Introduction = "", Description = "" };
        var foreign = new Prod { FK_WebsiteId = site + 1, Title = "其他網站", Introduction = "", Description = "" };
        box.Db.Prods.AddRange(product, foreign);
        await box.Db.SaveChangesAsync();
        var stock = new Prod_Stock { FK_Pid = product.Id };
        box.Db.Prod_Stocks.Add(stock);
        await box.Db.SaveChangesAsync();

        async Task<long> AddImage(long sid, FileBindTypeEnum type, string original, string mediaLink = "", int num = 1)
        {
            var file = new FileUpload { FK_WebsiteId = site, GuidKey = Guid.NewGuid(), ContentType = "image/jpeg",
                OriginalFileName = original, DownloadFileName = $"/upload/Product/{Guid.NewGuid()}.jpg" };
            box.Db.FileUploads.Add(file);
            await box.Db.SaveChangesAsync();
            box.Db.FileBinds.Add(new FileBind { Guid = Guid.NewGuid(), Name = mediaLink == "" ? original : mediaLink,
                Sid = sid, type = (int)type, num = num, MediaLink = mediaLink, FK_FileUploadId = file.Id });
            await box.Db.SaveChangesAsync();
            return file.Id;
        }
        async Task<bool> Rename(long id, long sid, FileBindTypeEnum type, string name)
        {
            box.Db.ChangeTracker.Clear();
            var result = await service.fileDataChange(new() { Id = id, SId = sid, Type = (int)type, FileName = name });
            box.Db.ChangeTracker.Clear();
            return result.Success;
        }
        async Task RequireImage(long id, string name, string? alt)
        {
            var image = (await service.getProdMultimedia(product.Id, 1)).Single(item => item.Id == id);
            Require(image.Name == name && image.Alt == alt, $"圖片名稱或 alt 不符：{image.Name}／{image.Alt}");
        }

        var photo = await AddImage(product.Id, FileBindTypeEnum.產品, "IMG_1234.jpg");
        await RequireImage(photo, "IMG_1234.jpg", null);
        Require(await Rename(photo, product.Id, FileBindTypeEnum.產品, "紅色保溫瓶.jpg"), "商品圖改名失敗。");
        await RequireImage(photo, "紅色保溫瓶.jpg", "紅色保溫瓶");
        Require(await Rename(photo, product.Id, FileBindTypeEnum.產品, "保溫瓶.png"), "鎖定副檔名的改名失敗。");
        await RequireImage(photo, "保溫瓶.png.jpg", "保溫瓶.png");
        Require(!await Rename(photo, product.Id, FileBindTypeEnum.產品, "a/b")
            && !await Rename(photo, product.Id, FileBindTypeEnum.產品, new string('長', 197)), "不合法的圖片名稱未被拒絕。");
        Require(await Rename(photo, product.Id, FileBindTypeEnum.產品, " "), "清空名稱失敗。");
        await RequireImage(photo, "IMG_1234.jpg", null);

        // Excel 匯入：沿用既有檔案時名稱與連結都是路徑；重新匯入會把名稱蓋回路徑
        const string link = "/upload/Product/import.jpg";
        var imported = await AddImage(product.Id, FileBindTypeEnum.產品, "原圖.jpg", link);
        await RequireImage(imported, "原圖.jpg", null);
        Require(await Rename(imported, product.Id, FileBindTypeEnum.產品, "匯入圖"), "匯入圖改名失敗。");
        await RequireImage(imported, "匯入圖.jpg", "匯入圖");
        (await box.Db.FileBinds.SingleAsync(bind => bind.FK_FileUploadId == imported)).Name = link;
        await box.Db.SaveChangesAsync();
        await RequireImage(imported, "原圖.jpg", null);
        var linked = await AddImage(product.Id, FileBindTypeEnum.產品, "https://example.invalid/a/cup.jpg?v=1", "https://example.invalid/a/cup.jpg?v=1");
        await RequireImage(linked, "cup.jpg", null);

        var spec = await AddImage(stock.Id, FileBindTypeEnum.產品規格圖, "spec.jpg");
        Require(await service.GetProductImageAltAsync(product.Id, spec) == null
            && await Rename(spec, stock.Id, FileBindTypeEnum.產品規格圖, "藍色款")
            && await service.GetProductImageAltAsync(product.Id, spec) == "藍色款"
            && await service.GetProductImageAltAsync(foreign.Id, spec) == null, "規格圖 alt 不符。");

        var frames = await AddImage(product.Id, FileBindTypeEnum.產品, "360.jpg", num: 12);
        Require(!await Rename(frames, product.Id, FileBindTypeEnum.產品, "旋轉圖"), "360 不應該可以改名。");
        var other = await AddImage(foreign.Id, FileBindTypeEnum.產品, "other.jpg");
        Require(!await Rename(other, foreign.Id, FileBindTypeEnum.產品, "跨站"), "其他網站的圖片未被拒絕。");
    }
}
