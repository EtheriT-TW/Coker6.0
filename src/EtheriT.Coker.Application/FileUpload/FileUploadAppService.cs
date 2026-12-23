using DevExpress.CodeParser;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.Tag;
using EtheriT.Coker.Application.Shared.Dto.Templates;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Application.Shared.Templates;
using EtheriT.Coker.Application.Token;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Core.Models;
using ImageMagick;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application
{
    public partial class FileUploadAppService : IFileUploadAppService
    {
        private const long CanvasImageImportMaxBytes = 25L * 1024 * 1024;
        private const int CanvasImageImportMaxCount = 50;
        private const int CanvasImageRedirectLimit = 3;
        private static readonly HttpClient CanvasImageHttpClient = new(
            new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> AtomicFileLocks =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly CokerDbContext db;
        public readonly FileAllow fileAllow;
        private readonly LoginUserData loginUserData;
        private readonly IConfiguration configuration;
        private readonly ITokenAppService tokenAppService;
        private readonly IUploadPathResolver uploadPathResolver;
        private readonly IWebsiteCacheStateAppService websiteCacheStateAppService;
        private readonly IFileReferenceScanner? fileReferenceScanner;
        public FileUploadAppService(
            IOptions<VirtualDirectory> fileAllow,
            LoginUserData loginUserData,
            CokerDbContext db,
            IConfiguration configuration,
            ITokenAppService tokenAppService,
            IUploadPathResolver uploadPathResolver,
            IWebsiteCacheStateAppService websiteCacheStateAppService,
            IFileReferenceScanner? fileReferenceScanner = null
        )
        {
            this.fileAllow = fileAllow.Value.FileAllow;
            this.db = db;
            this.loginUserData = loginUserData;
            this.configuration = configuration;
            this.tokenAppService = tokenAppService;
            this.uploadPathResolver = uploadPathResolver;
            this.websiteCacheStateAppService = websiteCacheStateAppService;
            this.fileReferenceScanner = fileReferenceScanner;
        }
        public async Task<UploadFileOutputDto> uploadTempFiles(IList<IFormFile> files)
        {
            UploadFileOutputDto response = await uploadFiles(files, "temp", isTemp: true);
            return response;
        }
        public async Task<UploadFileOutputDto> uploadHtmlContentFiles(IList<IFormFile> files)
        {
            UploadFileOutputDto response = await uploadFiles(files, "htmlConten");
            await loginUserData.SetLogs("FileBinary...", JsonConvert.SerializeObject(response));
            return response;
        }
        // Every supported raster upload is constrained before it is stored. A 4096px
        // maximum edge also caps the resulting image below 16.8 megapixels.
        private const int UploadedRasterImageMaxEdge = 4096;
        private const int GalleryLargeMaxEdge = 2048;
        private const int GalleryMediumMaxEdge = 1600;
        private const int GalleryThumbnailMaxEdge = 640;

        public async Task<UploadFileOutputDto> uploadGalleryFiles(IList<IFormFile> files)
        {
            var response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };

            for (var fileIndex = 0; fileIndex < files.Count; fileIndex++)
            {
                var file = files[fileIndex];
                UploadProcessingProgress.Current?.BeginFile(fileIndex, files.Count, file.FileName);
                try
                {
                    if (!IsAllowedFileType(file.ContentType))
                        throw new InvalidOperationException("不支援的圖片格式");

                    await using var stream = file.OpenReadStream();
                    response.Files.Add(await SaveGalleryImageAsync(stream, file.FileName, null));
                }
                catch (Exception ex)
                {
                    response.ErrorFiles.Add($"{file.FileName}: {ex.Message}");
                }
            }

            response.Success = response.Files.Count > 0;
            return response;
        }

        public async Task<UploadFileOutputDto> ensureGalleryImages(IReadOnlyCollection<string> paths)
        {
            var response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();

            foreach (var sourcePath in paths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct())
            {
                try
                {
                    var storedPath = NormalizeGalleryStoredPath(sourcePath, orgName);
                    var source = await db.FileUploads
                        .Where(file => file.FK_WebsiteId == websiteId && !file.IsDeleted)
                        .Where(file => file.DownloadFileName == storedPath)
                        .FirstOrDefaultAsync()
                        ?? throw new InvalidOperationException("找不到可處理的圖片檔案");
                    var physicalPath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                        orgName,
                        NormalizeStoredUploadPath(source.DownloadFileName)
                    );
                    if (!File.Exists(physicalPath))
                        throw new FileNotFoundException("圖片實體檔不存在");

                    var relations = await db.FileBindMores
                        .Where(item => !item.IsDeleted
                            && (item.type == (int)FileBindMoreEnum.相簿縮圖
                                || item.type == (int)FileBindMoreEnum.相簿中圖)
                            && item.FK_FileBindGuid == source.GuidKey
                            && item.FK_FileUploadId.HasValue)
                        .ToListAsync();
                    var thumbnailRelation = relations
                        .FirstOrDefault(item => item.type == (int)FileBindMoreEnum.相簿縮圖);
                    var mediumRelation = relations
                        .FirstOrDefault(item => item.type == (int)FileBindMoreEnum.相簿中圖);
                    var thumbnail = thumbnailRelation == null
                        ? null
                        : await db.FileUploads
                            .Where(file => file.Id == thumbnailRelation.FK_FileUploadId
                                && file.FK_WebsiteId == websiteId
                                && !file.IsDeleted)
                            .FirstOrDefaultAsync();
                    var medium = mediumRelation == null
                        ? null
                        : await db.FileUploads
                            .Where(file => file.Id == mediumRelation.FK_FileUploadId
                                && file.FK_WebsiteId == websiteId
                                && !file.IsDeleted)
                            .FirstOrDefaultAsync();

                    using var inspection = new MagickImage(physicalPath);
                    var sourceIsAnimated = AnimatedRasterImage.IsAnimated(physicalPath);
                    var mediumRequired = inspection.Width > GalleryMediumMaxEdge
                        || inspection.Height > GalleryMediumMaxEdge;
                    var thumbnailPhysicalPath = thumbnail == null
                        ? null
                        : uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                            orgName,
                            NormalizeStoredUploadPath(thumbnail.DownloadFileName)
                        );
                    var thumbnailIsCompliant = false;
                    if (thumbnailPhysicalPath != null && File.Exists(thumbnailPhysicalPath))
                    {
                        using var thumbnailInspection = new MagickImage(thumbnailPhysicalPath);
                        thumbnailIsCompliant = thumbnailInspection.Width <= GalleryThumbnailMaxEdge
                            && thumbnailInspection.Height <= GalleryThumbnailMaxEdge
                            && (!sourceIsAnimated || AnimatedRasterImage.HasMatchingAnimation(physicalPath, thumbnailPhysicalPath));
                    }
                    var mediumPhysicalPath = medium == null
                        ? null
                        : uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                            orgName,
                            NormalizeStoredUploadPath(medium.DownloadFileName)
                        );
                    var mediumIsCompliant = false;
                    if (mediumPhysicalPath != null && File.Exists(mediumPhysicalPath))
                    {
                        using var mediumInspection = new MagickImage(mediumPhysicalPath);
                        mediumIsCompliant = mediumInspection.Width <= GalleryMediumMaxEdge
                            && mediumInspection.Height <= GalleryMediumMaxEdge
                            && (!sourceIsAnimated || AnimatedRasterImage.HasMatchingAnimation(physicalPath, mediumPhysicalPath));
                    }
                    var isCompliant = inspection.Width <= GalleryLargeMaxEdge
                        && inspection.Height <= GalleryLargeMaxEdge
                        && thumbnailIsCompliant
                        && (!mediumRequired || mediumIsCompliant);
                    if (isCompliant)
                    {
                        response.Files.Add(new FileItemDto
                        {
                            Id = source.Id,
                            Guid = source.GuidKey,
                            ThumbnailGuid = thumbnail!.GuidKey,
                            Name = source.OriginalFileName,
                            SourcePath = sourcePath,
                            Path = ApplyOrgToUploadPath(source.DownloadFileName, orgName),
                            ThumbnailPath = ApplyOrgToUploadPath(thumbnail.DownloadFileName, orgName),
                            MediumGuid = mediumRequired && mediumIsCompliant
                                ? medium!.GuidKey
                                : null,
                            MediumPath = mediumRequired && mediumIsCompliant
                                ? ApplyOrgToUploadPath(medium!.DownloadFileName, orgName)
                                : null,
                            Width = (int)inspection.Width,
                            Height = (int)inspection.Height
                        });
                        continue;
                    }

                    await using var stream = File.OpenRead(physicalPath);
                    response.Files.Add(await SaveGalleryImageAsync(
                        stream,
                        source.OriginalFileName,
                        sourcePath
                    ));
                }
                catch (Exception ex)
                {
                    response.ErrorFiles.Add($"{sourcePath}: {ex.Message}");
                }
            }

            response.Success = response.ErrorFiles.Count == 0;
            return response;
        }

        public async Task<CanvasImageInspectOutputDto> inspectCanvasImages(IReadOnlyCollection<string> paths)
        {
            await EnsureCanvasImageImportPermissionAsync();
            var response = new CanvasImageInspectOutputDto { Success = true };
            var orgName = await loginUserData.GetWebsiteOrgName();
            using var concurrency = new SemaphoreSlim(4);

            async Task<CanvasImageSourceDto> InspectOneAsync(string sourcePath)
            {
                var item = new CanvasImageSourceDto
                {
                    Path = sourcePath
                };

                try
                {
                    item.Name = GetCanvasImageName(sourcePath);
                    if (TryResolveInternalCanvasImage(sourcePath, orgName, out var internalPath, out var isOwned))
                    {
                        item.IsInternal = true;
                        item.Exists = File.Exists(internalPath);
                        item.Size = item.Exists ? new FileInfo(internalPath).Length : null;
                        var internalSize = item.Size ?? 0;
                        item.CanImport = item.Exists
                            && !isOwned
                            && internalSize <= CanvasImageImportMaxBytes;
                        if (!item.Exists) item.Error = "圖片實體檔不存在";
                        else if (internalSize > CanvasImageImportMaxBytes)
                            item.Error = "圖片超過可匯入的大小上限";
                    }
                    else if (Uri.TryCreate(sourcePath, UriKind.Absolute, out var uri)
                        && IsHttpUri(uri))
                    {
                        var inspected = await InspectRemoteCanvasImageAsync(uri);
                        item.Exists = inspected.Exists;
                        item.Size = inspected.Size;
                        var withinLimit = !inspected.Size.HasValue
                            || inspected.Size.Value <= CanvasImageImportMaxBytes;
                        item.CanImport = inspected.Exists
                            && withinLimit;
                        item.Error = inspected.Size is long remoteSize && remoteSize > CanvasImageImportMaxBytes
                            ? "圖片超過可匯入的大小上限"
                            : inspected.Error;
                    }
                    else
                    {
                        item.Error = "不是可匯入的圖片路徑";
                    }
                }
                catch (Exception ex)
                {
                    item.Error = ex.Message;
                }
                finally
                {
                    concurrency.Release();
                }
                return item;
            }

            var tasks = NormalizeCanvasImagePaths(paths).Select(async sourcePath =>
            {
                await concurrency.WaitAsync();
                return await InspectOneAsync(sourcePath);
            });
            response.Items.AddRange(await Task.WhenAll(tasks));
            return response;
        }

        public async Task<UploadFileOutputDto> importCanvasImages(IReadOnlyCollection<string> paths)
        {
            await EnsureCanvasImageImportPermissionAsync();
            var response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };
            var orgName = await loginUserData.GetWebsiteOrgName();
            var websiteId = await loginUserData.GetWebsiteId();

            foreach (var sourcePath in NormalizeCanvasImagePaths(paths))
            {
                var sourceKey = CreateCanvasImageSourceKey(websiteId, sourcePath);
                var importLock = AtomicFileLocks.GetOrAdd(
                    $"canvas-image-import:{websiteId}:{sourceKey:N}",
                    _ => new SemaphoreSlim(1, 1));
                await importLock.WaitAsync();
                try
                {
                    var existing = await FindExistingCanvasImportAsync(
                        websiteId,
                        orgName,
                        sourcePath,
                        sourceKey);
                    if (existing != null)
                    {
                        response.Files.Add(existing);
                        continue;
                    }

                    if (TryResolveInternalCanvasImage(sourcePath, orgName, out var internalPath, out var isOwned))
                    {
                        if (isOwned)
                        {
                            response.Files.Add(new FileItemDto
                            {
                                SourcePath = sourcePath,
                                Name = GetCanvasImageName(sourcePath),
                                Path = sourcePath
                            });
                            continue;
                        }

                        if (!File.Exists(internalPath))
                            throw new FileNotFoundException("圖片實體檔不存在");
                        if (new FileInfo(internalPath).Length > CanvasImageImportMaxBytes)
                            throw new InvalidOperationException("圖片超過可匯入的大小上限");

                        await using var stream = File.OpenRead(internalPath);
                        response.Files.Add(await SaveCanvasImageAsync(
                            stream,
                            GetCanvasImageName(sourcePath),
                            sourcePath,
                            sourceKey));
                        continue;
                    }

                    if (!Uri.TryCreate(sourcePath, UriKind.Absolute, out var uri) || !IsHttpUri(uri))
                        throw new InvalidOperationException("不是可匯入的圖片路徑");

                    var remote = await DownloadRemoteCanvasImageAsync(uri);
                    await using var remoteStream = remote.Stream;
                    response.Files.Add(await SaveCanvasImageAsync(
                        remoteStream,
                        remote.FileName,
                        sourcePath,
                        sourceKey));
                }
                catch (Exception ex)
                {
                    response.ErrorFiles.Add($"{sourcePath}: {ex.Message}");
                }
                finally
                {
                    importLock.Release();
                }
            }

            response.Success = response.Files.Count > 0 && response.ErrorFiles.Count == 0;
            if (response.ErrorFiles.Count > 0)
                response.Error = string.Join("\n", response.ErrorFiles);
            return response;
        }

        // 網站爬蟲匯入的 data: 圖片（舊站編輯器直接貼上的 base64 圖）：解碼後比照一般圖片存檔，同內容只存一份。
        internal async Task<string> ImportCrawlDataImageAsync(string dataUri, CancellationToken token)
        {
            await EnsureCanvasImageImportPermissionAsync();
            var comma = dataUri.IndexOf(',');
            if (comma < 0 || !dataUri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)
                || !dataUri[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("不是 base64 格式的圖片。");
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(dataUri[(comma + 1)..].Trim());
            }
            catch (FormatException)
            {
                throw new InvalidOperationException("base64 圖片內容損壞。");
            }
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();
            uploadPathResolver.EnsureRootPath(orgName);
            var source = "data:sha256," + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var key = CreateCanvasImageSourceKey(websiteId, source);
            var gate = AtomicFileLocks.GetOrAdd($"canvas-image-import:{websiteId}:{key:N}", _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token);
            try
            {
                var existing = await FindExistingCanvasImportAsync(websiteId, orgName, source, key);
                if (existing != null) return existing.Path!;
                using var content = new MemoryStream(bytes);
                return (await SaveCanvasImageAsync(content, "crawl-image", source, key)).Path!;
            }
            finally
            {
                gate.Release();
            }
        }

        // 網站爬蟲匯入的列表圖片：比照後台上傳文章圖片，建立一筆 FileBind 綁到指定對象；已綁過就不重複綁。
        internal async Task BindCrawlImageAsync(FileItemDto file, long sid, FileBindTypeEnum type)
        {
            if (file.Id is not > 0) throw new InvalidOperationException("圖片沒有上傳紀錄，無法綁定。");
            var bindType = (int)type;
            var binds = db.FileBinds.Where(b => !b.IsDeleted && b.Sid == sid && b.type == bindType);
            if (await binds.AnyAsync(b => b.FK_FileUploadId == file.Id)) return;
            var userId = await loginUserData.GetUserId();
            var bind = new FileBind
            {
                Guid = Guid.NewGuid(),
                Name = file.Name,
                Sid = sid,
                type = bindType,
                num = 1,
                SerNo = (await binds.MaxAsync(b => (int?)b.SerNo) ?? -1) + 1,
                MediaLink = "",
                FK_FileUploadId = file.Id,
                IsVisible = true,
                AreaKey = ""
            };
            loginUserData.setOptionParameter(bind, userId);
            db.FileBinds.Add(bind);
            await db.SaveChangesAsync();
        }

        // 除了指定來源（舊站預設圖）以外，這個對象還有沒有別的圖片。
        internal async Task<bool> HasOtherImageAsync(Uri source, long sid, FileBindTypeEnum type, CancellationToken token)
        {
            var bindType = (int)type;
            var ids = await CrawlUploadIdsAsync(source, token);
            return await db.FileBinds.AnyAsync(b => !b.IsDeleted && b.Sid == sid && b.type == bindType
                && b.FK_FileUploadId != null && !ids.Contains(b.FK_FileUploadId.Value), token);
        }

        internal async Task<bool> UnbindCrawlImageAsync(Uri source, long sid, FileBindTypeEnum type, CancellationToken token)
        {
            var bindType = (int)type;
            var ids = await CrawlUploadIdsAsync(source, token);
            var binds = await db.FileBinds.Where(b => !b.IsDeleted && b.Sid == sid && b.type == bindType
                && b.FK_FileUploadId != null && ids.Contains(b.FK_FileUploadId.Value)).ToListAsync(token);
            if (binds.Count == 0) return false;
            var userId = await loginUserData.GetUserId();
            foreach (var bind in binds)
            {
                db.FileBinds.Remove(bind);
                loginUserData.setOptionParameter(bind, userId); // 轉成軟刪除
            }
            await db.SaveChangesAsync(token);
            return true;
        }

        // 從舊站這個網址搬過來的檔案（同一張圖可能存過不只一次，檔名也要比對）。
        private async Task<List<long>> CrawlUploadIdsAsync(Uri source, CancellationToken token)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var key = CreateCanvasImageSourceKey(websiteId, source.AbsoluteUri);
            var name = GetCanvasImageName(source.AbsoluteUri);
            return await db.FileUploads.Where(f => f.FK_WebsiteId == websiteId && (f.GuidKey == key || f.OriginalFileName == name))
                .Select(f => f.Id).ToListAsync(token);
        }

        // 網站爬蟲匯入的網站Logo：比照後台網站資料上傳（FileBind 網站Logo＋Website.Logo）。
        // Website.Logo 存不含 orgName 的 DownloadFileName（例 /upload/htmlConten/x.png）：前台 upload 虛擬目錄指向該站目錄，
        // file.Path 是後台網址（/upload/{orgName}/...），存它前台會找不到圖（2026-11-18 站台 110 實測）。
        // 網站已有其他 Logo 時不覆蓋（可能是手動上傳的），回傳 kept；和舊站同一張回傳 unchanged。
        internal async Task<string> SetCrawlWebsiteLogoAsync(FileItemDto file)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var path = await db.FileUploads.Where(x => x.Id == file.Id && x.FK_WebsiteId == websiteId)
                .Select(x => x.DownloadFileName).FirstOrDefaultAsync();
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("圖片沒有上傳紀錄，無法設成網站Logo。");
            var website = await db.Websites.FirstOrDefaultAsync(x => x.Id == websiteId && !x.IsDeleted)
                ?? throw new InvalidOperationException("找不到網站資料。");
            // 舊版匯入誤存成後台網址（含 orgName）時視為同一張，順手改正。
            var orgPath = $"/upload/{website.OrgName}/";
            var current = website.Logo != null && website.OrgName is { Length: > 0 }
                && website.Logo.StartsWith(orgPath, StringComparison.OrdinalIgnoreCase)
                ? "/upload/" + website.Logo[orgPath.Length..] : website.Logo;
            if (string.Equals(current, path, StringComparison.OrdinalIgnoreCase))
            {
                if (website.Logo == path) return "unchanged";
                website.Logo = path;
                await loginUserData.SaveChanges(website);
                return "imported";
            }
            if (!string.IsNullOrEmpty(website.Logo)) return "kept";
            await BindCrawlImageAsync(file, websiteId, FileBindTypeEnum.網站Logo);
            website.Logo = path;
            await loginUserData.SaveChanges(website);
            return "imported";
        }

        internal async Task<FileItemDto> ImportCrawlImageFileAsync(
            Uri uri, string sourceHost, SiteCrawl.SiteCrawlHttp http, CancellationToken token)
        {
            await EnsureCanvasImageImportPermissionAsync();
            // 舊站影片頁用的 YouTube 縮圖不在舊站網域，但可以搬。
            if (SiteCrawl.SiteCrawlHttp.IsVideoThumbnail(uri)) sourceHost = uri.IdnHost;
            if (!SiteCrawl.SiteCrawlHttp.IsAllowed(uri, sourceHost))
                throw new InvalidOperationException("圖片網址超出來源網域範圍。");
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();
            uploadPathResolver.EnsureRootPath(orgName);
            var source = uri.AbsoluteUri;
            var key = CreateCanvasImageSourceKey(websiteId, source);
            var gate = AtomicFileLocks.GetOrAdd($"canvas-image-import:{websiteId}:{key:N}", _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token);
            try
            {
                var existing = await FindExistingCanvasImportAsync(websiteId, orgName, source, key);
                if (existing != null) return existing;
                var remote = await http.GetAsync(uri, sourceHost, image: true, CanvasImageImportMaxBytes, token);
                await using var content = remote.Content;
                token.ThrowIfCancellationRequested();
                return await SaveCanvasImageAsync(content, GetCanvasImageName(remote.Url.AbsoluteUri), source, key);
            }
            finally
            {
                gate.Release();
            }
        }

        // 文章資料匯入（2026-11-23）：客戶表單附在 Google Drive 的圖片，比照網站爬蟲圖片存檔，同一個 Drive 檔案只存一份。
        // 匯入資料開放一般後台使用者（暫不加功能權限），所以不檢查系統管理者。Created = false 表示沿用已存在的檔案。
        internal async Task<(FileItemDto File, bool Created)> ImportArticleImageAsync(
            string sourceUrl,
            Func<CancellationToken, Task<(byte[] Content, string FileName)>> download,
            CancellationToken token)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();
            uploadPathResolver.EnsureRootPath(orgName);
            var key = CreateCanvasImageSourceKey(websiteId, sourceUrl);
            var gate = AtomicFileLocks.GetOrAdd($"canvas-image-import:{websiteId}:{key:N}", _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token);
            try
            {
                var existing = await FindExistingCanvasImportAsync(websiteId, orgName, sourceUrl, key);
                if (existing != null) return (existing, false);
                var (content, fileName) = await download(token);
                using var stream = new MemoryStream(content);
                token.ThrowIfCancellationRequested();
                return (await SaveCanvasImageAsync(stream, fileName, sourceUrl, key), true);
            }
            finally
            {
                gate.Release();
            }
        }

        // 文章資料匯入取消的列：檔案沒有被任何對象綁定才移到資源回收桶（可從檔案管理還原）。
        internal async Task RecycleArticleImportFileAsync(long fileId)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var file = await db.FileUploads.FirstOrDefaultAsync(x =>
                x.Id == fileId && x.FK_WebsiteId == websiteId && !x.IsDeleted);
            if (file == null) return;
            if (await db.FileBinds.AnyAsync(x => x.FK_FileUploadId == fileId && !x.IsDeleted)) return;
            await RecycleUnboundFileAsync(file, websiteId);
        }

        // 網站爬蟲匯入的內文附件（PDF、Word…，使用者 2026-11-17 要求比照圖片搬到新站）：同一個來源網址只存一份。
        // 檔案類型以副檔名判斷（舊站常回 application/octet-stream），且必須在 FileAllow 允許清單內。
        internal async Task<(long Id, string Path)> ImportCrawlFileAsync(
            Uri uri, string sourceHost, SiteCrawl.SiteCrawlHttp http, CancellationToken token)
        {
            await EnsureCanvasImageImportPermissionAsync();
            if (!SiteCrawl.SiteCrawlHttp.IsAllowed(uri, sourceHost))
                throw new InvalidOperationException("檔案網址超出來源網域範圍。");
            var name = SanitizeUploadedFileName(Uri.UnescapeDataString(uri.AbsolutePath));
            var contentType = CrawlFileTypes.GetValueOrDefault(Path.GetExtension(name).TrimStart('.').ToLowerInvariant());
            if (contentType == null || fileAllow.Ext?.Contains(contentType) != true)
                throw new InvalidOperationException("不支援的檔案類型。");
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();
            uploadPathResolver.EnsureRootPath(orgName);
            var key = CreateCanvasImageSourceKey(websiteId, uri.AbsoluteUri);
            var gate = AtomicFileLocks.GetOrAdd($"crawl-file-import:{websiteId}:{key:N}", _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token);
            try
            {
                var existing = await db.FileUploads
                    .Where(file => file.FK_WebsiteId == websiteId && !file.IsDeleted && file.GuidKey == key)
                    .OrderByDescending(file => file.Id)
                    .Select(file => new { file.Id, file.DownloadFileName })
                    .ToListAsync(token);
                foreach (var file in existing)
                    if (file.DownloadFileName is { Length: > 0 } stored &&
                        File.Exists(uploadPathResolver.GetPhysicalPathFromDownloadFileName(orgName, NormalizeStoredUploadPath(stored))))
                        return (file.Id, ApplyOrgToUploadPath(stored, orgName));

                var maxBytes = Math.Max(fileAllow.MaxSize, 1) * 1024L * 1024L;
                var remote = await http.GetAsync(uri, sourceHost, SiteCrawl.SiteCrawlContent.File, maxBytes, token);
                await using var content = remote.Content;
                if (content.Length == 0) throw new InvalidOperationException("檔案是空的。");
                var formFile = new FormFile(content, 0, content.Length, "files", name)
                {
                    Headers = new HeaderDictionary(),
                    ContentType = contentType
                };
                var saved = await SaveFile(formFile, "", "htmlConten", convert: false);
                if (saved.Id is not > 0 || string.IsNullOrWhiteSpace(saved.Path))
                    throw new InvalidOperationException("檔案儲存失敗。");
                var upload = await db.FileUploads.FirstAsync(file => file.Id == saved.Id.Value, token);
                upload.GuidKey = key;
                await db.SaveChangesAsync(token);
                return (upload.Id, saved.Path);
            }
            finally
            {
                gate.Release();
            }
        }

        private static readonly Dictionary<string, string> CrawlFileTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["pdf"] = "application/pdf",
            ["doc"] = "application/msword",
            ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ["xls"] = "application/vnd.ms-excel",
            ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ["ppt"] = "application/vnd.ms-powerpoint",
            ["pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ["odt"] = "application/vnd.oasis.opendocument.text",
            ["ods"] = "application/vnd.oasis.opendocument.spreadsheet",
            ["odp"] = "application/vnd.oasis.opendocument.presentation",
            ["txt"] = "text/plain",
            ["csv"] = "text/csv",
            ["zip"] = "application/zip",
            ["rar"] = "application/vnd.rar",
            ["mp3"] = "audio/mpeg",
            ["mp4"] = "video/mp4"
        };

        private async Task EnsureCanvasImageImportPermissionAsync()
        {
            if (!await loginUserData.isSystemUser())
                throw new UnauthorizedAccessException("只有系統管理者可以匯入外站圖片");
        }

        private async Task<FileItemDto?> FindExistingCanvasImportAsync(
            long websiteId,
            string orgName,
            string sourcePath,
            Guid sourceKey)
        {
            var candidates = await db.FileUploads
                .Where(file => file.FK_WebsiteId == websiteId
                    && !file.IsDeleted
                    && file.ContentType.StartsWith("image/")
                    && file.GuidKey == sourceKey)
                .OrderByDescending(file => file.Id)
                .ToListAsync();

            // Compatibility for images imported before source-key deduplication was added.
            // Internal Coker uploads use a GUID file name, which is safe enough to use as
            // a fallback without treating common names such as logo.jpg as identical.
            var sourceName = GetCanvasImageName(sourcePath);
            if (candidates.Count == 0
                && Guid.TryParse(Path.GetFileNameWithoutExtension(sourceName), out _))
            {
                candidates = await db.FileUploads
                    .Where(file => file.FK_WebsiteId == websiteId
                        && !file.IsDeleted
                        && file.ContentType.StartsWith("image/")
                        && file.OriginalFileName == sourceName)
                    .OrderByDescending(file => file.Id)
                    .ToListAsync();
            }

            foreach (var file in candidates)
            {
                if (string.IsNullOrWhiteSpace(file.DownloadFileName)) continue;
                var physicalPath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                    orgName,
                    NormalizeStoredUploadPath(file.DownloadFileName));
                if (!File.Exists(physicalPath)) continue;
                return new FileItemDto
                {
                    Id = file.Id,
                    Guid = file.GuidKey,
                    Name = file.OriginalFileName,
                    Path = ApplyOrgToUploadPath(file.DownloadFileName, orgName),
                    SourcePath = sourcePath
                };
            }
            return null;
        }

        internal static Guid CreateCanvasImageSourceKey(long websiteId, string sourcePath)
        {
            var normalized = sourcePath.Trim().Replace('\\', '/');
            if (Uri.TryCreate(normalized, UriKind.Absolute, out var uri) && IsHttpUri(uri))
            {
                var builder = new UriBuilder(uri)
                {
                    Scheme = uri.Scheme.ToLowerInvariant(),
                    Host = uri.Host.ToLowerInvariant(),
                    Fragment = ""
                };
                if (uri.IsDefaultPort) builder.Port = -1;
                normalized = builder.Uri.AbsoluteUri;
            }
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
                $"coker-canvas-image-import\n{websiteId}\n{normalized}"));
            return new Guid(hash.AsSpan(0, 16));
        }

        private static IReadOnlyList<string> NormalizeCanvasImagePaths(IReadOnlyCollection<string> paths)
        {
            if (paths == null) return Array.Empty<string>();
            return paths
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path.Trim())
                .Where(path => path.Length <= 2048)
                .Distinct(StringComparer.Ordinal)
                .Take(CanvasImageImportMaxCount)
                .ToList();
        }

        private bool TryResolveInternalCanvasImage(
            string sourcePath,
            string currentOrgName,
            out string physicalPath,
            out bool isOwned)
        {
            physicalPath = "";
            isOwned = false;
            var path = sourcePath;
            var isAbsolute = Uri.TryCreate(sourcePath, UriKind.Absolute, out var absoluteUri);
            if (isAbsolute)
                path = absoluteUri!.AbsolutePath;
            path = path.Split('?', '#')[0].Replace('\\', '/');

            var match = Regex.Match(path, "^/upload/([^/]+)/(.+)$", RegexOptions.IgnoreCase);
            if (!match.Success) return false;

            var sourceOrgName = Uri.UnescapeDataString(match.Groups[1].Value);
            var relativePath = Uri.UnescapeDataString(match.Groups[2].Value);
            if (string.IsNullOrWhiteSpace(sourceOrgName)
                || sourceOrgName.Contains("..", StringComparison.Ordinal)
                || sourceOrgName.IndexOfAny(new[] { '/', '\\' }) >= 0
                || sourceOrgName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidOperationException("圖片網站路徑不合法");

            isOwned = sourceOrgName.Equals(currentOrgName, StringComparison.OrdinalIgnoreCase);
            try
            {
                physicalPath = uploadPathResolver.GetPhysicalPath(sourceOrgName, relativePath);
            }
            catch (DirectoryNotFoundException) when (isAbsolute)
            {
                return false;
            }
            return true;
        }

        private static string GetCanvasImageName(string sourcePath)
        {
            var path = Uri.TryCreate(sourcePath, UriKind.Absolute, out var uri)
                ? uri.AbsolutePath
                : sourcePath.Split('?', '#')[0];
            var name = Path.GetFileName(Uri.UnescapeDataString(path.Replace('\\', '/')));
            return string.IsNullOrWhiteSpace(name) ? "canvas-image" : name;
        }

        private static bool IsHttpUri(Uri uri)
        {
            return uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<(bool Exists, long? Size, string? Error)> InspectRemoteCanvasImageAsync(Uri uri)
        {
            try
            {
                using var response = await SendCanvasImageRequestAsync(uri, HttpMethod.Head);
                if (response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
                    return (true, null, null);
                if (!response.IsSuccessStatusCode)
                    return (false, response.Content.Headers.ContentLength, $"圖片伺服器回傳 {(int)response.StatusCode}");
                if (response.Content.Headers.ContentType?.MediaType is string mediaType
                    && !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    return (false, response.Content.Headers.ContentLength, "網址內容不是圖片");
                return (true, response.Content.Headers.ContentLength, null);
            }
            catch (Exception ex)
            {
                return (false, null, ex.Message);
            }
        }

        private static async Task<(MemoryStream Stream, string FileName)> DownloadRemoteCanvasImageAsync(Uri uri)
        {
            using var response = await SendCanvasImageRequestAsync(uri, HttpMethod.Get);
            response.EnsureSuccessStatusCode();
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!string.IsNullOrWhiteSpace(mediaType)
                && !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("網址內容不是圖片");
            if (response.Content.Headers.ContentLength is long contentLength
                && contentLength > CanvasImageImportMaxBytes)
                throw new InvalidOperationException("圖片超過可匯入的大小上限");

            await using var input = await response.Content.ReadAsStreamAsync();
            var output = new MemoryStream();
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
            {
                total += read;
                if (total > CanvasImageImportMaxBytes)
                {
                    output.Dispose();
                    throw new InvalidOperationException("圖片超過可匯入的大小上限");
                }
                await output.WriteAsync(buffer.AsMemory(0, read));
            }
            output.Position = 0;
            return (output, GetCanvasImageName(response.RequestMessage?.RequestUri?.ToString() ?? uri.ToString()));
        }

        private static async Task<HttpResponseMessage> SendCanvasImageRequestAsync(Uri initialUri, HttpMethod method)
        {
            var uri = initialUri;
            for (var redirect = 0; redirect <= CanvasImageRedirectLimit; redirect++)
            {
                await EnsurePublicCanvasImageHostAsync(uri);
                using var request = new HttpRequestMessage(method, uri);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
                request.Headers.UserAgent.ParseAdd("CokerCanvasImageImporter/1.0");
                var response = await CanvasImageHttpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead);

                if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location == null)
                    return response;

                var next = response.Headers.Location.IsAbsoluteUri
                    ? response.Headers.Location
                    : new Uri(uri, response.Headers.Location);
                response.Dispose();
                uri = next;
            }
            throw new InvalidOperationException("圖片網址重新導向次數過多");
        }

        private static async Task EnsurePublicCanvasImageHostAsync(Uri uri)
        {
            if (!IsHttpUri(uri) || string.IsNullOrWhiteSpace(uri.Host))
                throw new InvalidOperationException("圖片網址不合法");
            if (!string.IsNullOrEmpty(uri.UserInfo)
                || (!uri.IsDefaultPort && uri.Port is not 80 and not 443))
                throw new InvalidOperationException("圖片網址不合法");
            var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost);
            if (addresses.Length == 0 || addresses.Any(IsPrivateAddress))
                throw new InvalidOperationException("不允許存取內部網路圖片");
        }

        internal static bool IsPrivateAddress(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return true;
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                var ipv6 = address.GetAddressBytes();
                return address.IsIPv6LinkLocal
                    || address.IsIPv6SiteLocal
                    || address.Equals(IPAddress.IPv6Any)
                    || (ipv6[0] & 0xfe) == 0xfc
                    || ipv6[0] == 0xff;
            }
            if (address.AddressFamily != AddressFamily.InterNetwork) return true;
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || bytes[0] == 127
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 0)
                || bytes[0] >= 224;
        }

        private async Task<FileItemDto> SaveCanvasImageAsync(
            Stream input,
            string originalFileName,
            string sourcePath,
            Guid sourceKey,
            bool usePerUploadSourceKey = false)
        {
            var buffered = new MemoryStream();
            await input.CopyToAsync(buffered);
            if (buffered.Length == 0 || buffered.Length > CanvasImageImportMaxBytes)
            {
                buffered.Dispose();
                throw new InvalidOperationException("圖片檔案大小不合法");
            }

            buffered.Position = 0;
            MagickFormat format;
            try
            {
                using var image = new MagickImage(buffered);
                format = image.Format;
            }
            catch
            {
                buffered.Dispose();
                throw new InvalidOperationException("檔案內容不是可支援的圖片");
            }

            var contentType = GetMimeType(format);
            var extension = GetExtension(format);
            if (!IsAllowedFileType(contentType) || extension == ".img")
            {
                buffered.Dispose();
                throw new InvalidOperationException("不支援的圖片格式");
            }

            buffered.Position = 0;
            var baseName = Path.GetFileNameWithoutExtension(originalFileName);
            var fileName = $"{(string.IsNullOrWhiteSpace(baseName) ? "canvas-image" : baseName)}{extension}";
            var formFile = new FormFile(buffered, 0, buffered.Length, "files", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = contentType
            };
            try
            {
                var saved = await SaveFile(formFile, "", "htmlConten");
                if (!saved.Id.HasValue || saved.Id.Value <= 0 || string.IsNullOrWhiteSpace(saved.Path))
                    throw new InvalidOperationException("圖片儲存失敗");
                var upload = await db.FileUploads.FirstAsync(file => file.Id == saved.Id.Value);
                var storedSourceKey = usePerUploadSourceKey
                    ? CreateCanvasImageSourceKey(upload.FK_WebsiteId, sourcePath + "#upload:" + upload.Id)
                    : sourceKey;
                upload.GuidKey = storedSourceKey;
                await db.SaveChangesAsync();
                saved.Guid = storedSourceKey;
                saved.SourcePath = sourcePath;
                return saved;
            }
            finally
            {
                buffered.Dispose();
            }
        }

        private async Task<FileItemDto> SaveGalleryImageAsync(
            Stream input,
            string originalFileName,
            string? sourcePath)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();
            var userId = await loginUserData.GetUserId();
            var directory = "htmlConten";
            var directoryPath = uploadPathResolver.GetDirectoryPath(orgName, directory);
            System.IO.Directory.CreateDirectory(directoryPath);

            // Gallery list thumbnails are also published as visible front-end images.
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            buffer.Position = 0;
            using var animation = AnimatedRasterImage.IsAnimated(buffer)
                ? await AnimatedRasterImage.ReadAsync(buffer) : null;
            buffer.Position = 0;
            using var original = animation == null ? new MagickImage(buffer) : animation.Frames[0].Clone();
            original.AutoOrient();
            using var large = original.Clone();
            using var medium = (original.Width > GalleryMediumMaxEdge
                || original.Height > GalleryMediumMaxEdge)
                ? original.Clone()
                : null;
            using var thumbnail = original.Clone();
            var wasResized = ResizeImageToMaxEdge(large, GalleryLargeMaxEdge);
            if (medium != null)
                ResizeImageToMaxEdge(medium, GalleryMediumMaxEdge);
            ResizeImageToMaxEdge(thumbnail, GalleryThumbnailMaxEdge);
            ConfigureGalleryOutput(large);
            if (medium != null)
                ConfigureGalleryOutput(medium);
            ConfigureGalleryOutput(thumbnail);

            var progress = animation == null ? null : UploadProcessingProgress.Current;
            var versionCount = medium == null ? 2 : 3;
            progress?.SetStep($"大圖（1/{versionCount}）");
            var largeAnimation = animation == null ? null : await animation.EncodeAsync(GalleryLargeMaxEdge, true, 82);
            progress?.SetStep($"中圖（2/{versionCount}）");
            var mediumAnimation = animation == null || medium == null
                ? null : await animation.EncodeAsync(GalleryMediumMaxEdge, true, 82);
            progress?.SetStep($"縮圖（{versionCount}/{versionCount}）");
            var thumbnailAnimation = animation == null ? null : await animation.EncodeAsync(GalleryThumbnailMaxEdge, true, 82);
            progress?.SetStep(null);
            progress?.Report("儲存檔案");
            var largeExtension = largeAnimation?.Extension ?? ".webp";
            var mediumExtension = mediumAnimation?.Extension ?? ".webp";
            var thumbnailExtension = thumbnailAnimation?.Extension ?? ".webp";
            var largeKey = Guid.NewGuid();
            var mediumKey = medium == null ? (Guid?)null : Guid.NewGuid();
            var thumbnailKey = Guid.NewGuid();
            var largePath = Path.Combine(directoryPath, $"{largeKey}{largeExtension}");
            var mediumPath = mediumKey.HasValue
                ? Path.Combine(directoryPath, $"{mediumKey.Value}{mediumExtension}")
                : null;
            var thumbnailPath = Path.Combine(directoryPath, $"{thumbnailKey}{thumbnailExtension}");
            if (largeAnimation != null) await File.WriteAllBytesAsync(largePath, largeAnimation.Bytes);
            else await large.WriteAsync(largePath);
            if (medium != null && mediumPath != null)
            {
                if (mediumAnimation != null) await File.WriteAllBytesAsync(mediumPath, mediumAnimation.Bytes);
                else await medium.WriteAsync(mediumPath);
            }
            if (thumbnailAnimation != null) await File.WriteAllBytesAsync(thumbnailPath, thumbnailAnimation.Bytes);
            else await thumbnail.WriteAsync(thumbnailPath);

            var largeUpload = new FileUpload
            {
                FK_WebsiteId = websiteId,
                FileGuid = largeKey,
                GuidKey = Guid.NewGuid(),
                DownloadFileName = $"/upload/{directory}/{largeKey}{largeExtension}",
                OriginalFileName = originalFileName,
                ContentType = largeAnimation?.ContentType ?? "image/webp",
                Size = new FileInfo(largePath).Length,
                CreatorUserId = userId
            };
            var mediumUpload = mediumKey.HasValue && mediumPath != null
                ? new FileUpload
                {
                    FK_WebsiteId = websiteId,
                    FileGuid = mediumKey.Value,
                    GuidKey = Guid.NewGuid(),
                    DownloadFileName = $"/upload/{directory}/{mediumKey.Value}{mediumExtension}",
                    OriginalFileName = originalFileName,
                    ContentType = mediumAnimation?.ContentType ?? "image/webp",
                    Size = new FileInfo(mediumPath).Length,
                    CreatorUserId = userId
                }
                : null;
            var thumbnailUpload = new FileUpload
            {
                FK_WebsiteId = websiteId,
                FileGuid = thumbnailKey,
                GuidKey = Guid.NewGuid(),
                DownloadFileName = $"/upload/{directory}/{thumbnailKey}{thumbnailExtension}",
                OriginalFileName = originalFileName,
                ContentType = thumbnailAnimation?.ContentType ?? "image/webp",
                Size = new FileInfo(thumbnailPath).Length,
                CreatorUserId = userId
            };
            db.FileUploads.Add(largeUpload);
            if (mediumUpload != null)
                db.FileUploads.Add(mediumUpload);
            db.FileUploads.Add(thumbnailUpload);
            await db.SaveChangesAsync();
            var relatedImages = new List<FileBindMore>
            {
                new FileBindMore
                {
                    type = (int)FileBindMoreEnum.相簿縮圖,
                    FK_FileBindGuid = largeUpload.GuidKey,
                    FK_FileUploadId = thumbnailUpload.Id,
                    CreatorUserId = userId
                }
            };
            if (mediumUpload != null)
            {
                relatedImages.Add(new FileBindMore
                {
                    type = (int)FileBindMoreEnum.相簿中圖,
                    FK_FileBindGuid = largeUpload.GuidKey,
                    FK_FileUploadId = mediumUpload.Id,
                    CreatorUserId = userId
                });
            }
            db.FileBindMores.AddRange(relatedImages);
            await db.SaveChangesAsync();

            return new FileItemDto
            {
                Id = largeUpload.Id,
                Guid = largeUpload.GuidKey,
                ThumbnailGuid = thumbnailUpload.GuidKey,
                MediumGuid = mediumUpload?.GuidKey,
                Name = originalFileName,
                SourcePath = sourcePath,
                Path = ApplyOrgToUploadPath(largeUpload.DownloadFileName, orgName),
                ThumbnailPath = ApplyOrgToUploadPath(thumbnailUpload.DownloadFileName, orgName),
                MediumPath = mediumUpload == null
                    ? null
                    : ApplyOrgToUploadPath(mediumUpload.DownloadFileName, orgName),
                Width = (int)large.Width,
                Height = (int)large.Height,
                WasResized = wasResized
            };
        }

        private static bool ResizeImageToMaxEdge(IMagickImage<byte> image, int maxEdge)
        {
            if (image.Width <= maxEdge && image.Height <= maxEdge)
                return false;

            var scale = Math.Min((double)maxEdge / image.Width, (double)maxEdge / image.Height);
            image.FilterType = FilterType.Lanczos;
            image.Resize(
                Math.Max(1u, (uint)Math.Round(image.Width * scale)),
                Math.Max(1u, (uint)Math.Round(image.Height * scale))
            );
            return true;
        }

        private static void ConfigureGalleryOutput(IMagickImage<byte> image)
        {
            image.Strip();
            image.Format = MagickFormat.WebP;
            image.Quality = 82;
        }

        private static string NormalizeGalleryStoredPath(string path, string orgName)
        {
            var value = path.Trim();
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
                value = uri.AbsolutePath;
            value = value.Split('?', '#')[0].Replace('\\', '/');
            var orgPrefix = $"/upload/{orgName}/";
            return value.StartsWith(orgPrefix, StringComparison.OrdinalIgnoreCase)
                ? "/upload/" + value.Substring(orgPrefix.Length)
                : value;
        }
        private async Task<UploadFileOutputDto> uploadFiles(IList<IFormFile> files, string type, bool isTemp = false)
        {
            UploadFileOutputDto response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };
            try
            {
                for (var fileIndex = 0; fileIndex < files.Count; fileIndex++)
                {
                    var file = files[fileIndex];
                    UploadProcessingProgress.Current?.BeginFile(fileIndex, files.Count, file.FileName);
                    FileItemDto item = await SaveFile(file, "", type, isTemp);
                    response.Files.Add(item);
                }
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.ErrorFiles.Add(ex.Message);
            }
            return response;
        }
        public async Task<UploadFileOutputDto> uploadFiles(IList<IFormFile> files, string filename, string areakey, int type, long id, long sid, int serno, string page, bool isVisible, bool isEncryption)
        {
            UploadFileOutputDto response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };
            try
            {
                List<FileItemDto> filds = await SaveFile(files, filename, areakey, type, serno, page, id, sid, isVisible, isEncryption);
                response.Files = filds.FindAll(e => e.Id != 0 && e.Id != null);
                response.ErrorFiles = filds.FindAll(e => e.Id == 0 || e.Id == null).Select(e => e.Name).ToList();
                if (response.ErrorFiles.Count == 0) response.Success = true;
            }
            catch
            {

            }

            if (response.Success && IsMenuFileType(type))
            {
                var websiteId = await loginUserData.GetWebsiteId();
                await websiteCacheStateAppService.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.Menu);
            }
            return response;
        }

        private static bool IsMenuFileType(int type)
        {
            return type == (int)FileBindTypeEnum.選單圖
                || type == (int)FileBindTypeEnum.選單覆蓋
                || type == (int)FileBindTypeEnum.選單Icon;
        }
        public async Task<UploadFileOutputDto> uploadMediaFiles(IList<IFormFile> files, int type, long sid, int serno, string page, bool convert)
        {
            long usetId = await loginUserData.GetUserId();
            ResponseMessageDto DeleResponse;
            UploadFileOutputDto response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };
            try
            {
                var currentWebsiteId = await loginUserData.GetWebsiteId();
                if (IsWebsiteOwnedFileType(type) && sid != currentWebsiteId)
                    throw new UnauthorizedAccessException("不可修改其他網站的檔案");

                if (type == (int)FileBindTypeEnum.自訂廣告)
                {
                    var db_fb = await db.FileBinds.Where(e => e.Sid == sid && e.type == (int)FileBindTypeEnum.自訂廣告 && !e.IsDeleted).FirstOrDefaultAsync();
                    if (db_fb != null)
                    {
                        var db_fu = await db.FileUploads.Where(e => e.Id == db_fb.FK_FileUploadId).FirstOrDefaultAsync();
                        if (db_fu != null)
                        {
                            DeleResponse = await this.deleteFile(db_fu.GuidKey);
                            if (!DeleResponse.Success)
                                throw new InvalidOperationException(
                                    DeleResponse.Error ?? "舊檔案移至資源回收桶失敗");
                        }
                    }
                }
                using var productVariants = files.Count == 1 &&
                    (type == (int)FileBindTypeEnum.產品 || type == (int)FileBindTypeEnum.產品規格圖 ||
                        files[0].ContentType is ("image/gif" or "image/webp" or "image/avif")) &&
                    files[0].ContentType is ("image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/avif")
                        ? await ProductImageVariants.CreateAsync(files[0]) : null;
                if (productVariants != null) files = productVariants.Files;
                List<FileItemDto> items = await SaveImage(files, type, (int)FileBindMoreEnum.壓縮圖片, serno, page, sid, convert);
                foreach (var item in items)
                {
                    response.Files.Add(item);
                }
                response.Success = true;

                var websiteid = currentWebsiteId;
                switch (type)
                {
                    case (int)FileBindTypeEnum.網站圖示:
                        var icon_db_website = await db.Websites
                            .Where(e => e.Id == sid && e.Id == websiteid)
                            .FirstOrDefaultAsync();
                        if (icon_db_website != null) icon_db_website.Icon = response.Files[0].Path;
                        break;
                    case (int)FileBindTypeEnum.網站Logo:
                        var logo_db_website = await db.Websites
                            .Where(e => e.Id == sid && e.Id == websiteid)
                            .FirstOrDefaultAsync();
                        if (logo_db_website != null) logo_db_website.Logo = response.Files[0].Path;
                        break;
                    case (int)FileBindTypeEnum.選單圖:
                        var db_bind = await db.WebMenus.Where(e => e.Id == sid && !e.IsDeleted && e.FK_WebsiteId == websiteid).FirstOrDefaultAsync();
                        if (db_bind != null) db_bind.ImgId = response.Files[0].Id;
                        break;
                    case (int)FileBindTypeEnum.選單覆蓋:
                        var db_bind_over = await db.WebMenus.Where(e => e.Id == sid && !e.IsDeleted && e.FK_WebsiteId == websiteid).FirstOrDefaultAsync();
                        if (db_bind_over != null) db_bind_over.OverImgId = response.Files[0].Id;
                        break;
                    case (int)FileBindTypeEnum.選單Icon:
                        var db_bind_icon = await db.WebMenus.Where(e => e.Id == sid && !e.IsDeleted && e.FK_WebsiteId == websiteid).FirstOrDefaultAsync();
                        if (db_bind_icon != null) db_bind_icon.icon = $"IconId:{response.Files[0].Id}";
                        break;
                }
                db.SaveChanges();
                return response;
            }
            catch (Exception ex)
            {
                response.ErrorFiles.Add(ex.Message);
                return response;
            }
        }

        private static bool IsWebsiteOwnedFileType(int type)
        {
            return type == (int)FileBindTypeEnum.網站圖示
                || type == (int)FileBindTypeEnum.網站Logo;
        }

        private static string SanitizeUploadedFileName(string? fileName)
        {
            var value = (fileName ?? "").Trim();
            var extensionStart = value.LastIndexOf('.');
            var generatedSuffix = extensionStart >= 0 ? value.IndexOf(':', extensionStart) : -1;
            if (generatedSuffix > extensionStart)
                value = value.Substring(0, generatedSuffix);

            value = value.Replace('\\', '/');
            var slash = value.LastIndexOf('/');
            if (slash >= 0) value = value.Substring(slash + 1);
            return string.IsNullOrWhiteSpace(value) ? "file" : value;
        }

        private static string GetSafeUploadExtension(IFormFile file)
        {
            var extension = Path.GetExtension(SanitizeUploadedFileName(file.FileName)).TrimStart('.');
            if (!Regex.IsMatch(extension, "^[A-Za-z0-9]{1,10}$"))
                throw new InvalidOperationException("檔案副檔名格式錯誤");
            return extension.ToLowerInvariant();
        }

        internal static string NormalizeStoredUploadPath(string? path)
        {
            var value = (path ?? "").Trim();
            var suffix = value.IndexOf(":upload/", StringComparison.OrdinalIgnoreCase);
            if (suffix < 0) suffix = value.IndexOf(":/upload/", StringComparison.OrdinalIgnoreCase);
            return suffix > 0 ? value.Substring(0, suffix) : value;
        }

        private static string ApplyOrgToUploadPath(string? path, string orgName)
        {
            var value = NormalizeStoredUploadPath(path).Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(orgName) || !value.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase))
                return value;

            var afterUpload = value.Substring("/upload/".Length);
            if (afterUpload.StartsWith(orgName + "/", StringComparison.OrdinalIgnoreCase))
                return value;
            return $"/upload/{orgName}/{afterUpload}";
        }
        public async Task<UploadFileOutputDto> upload360Files(
            IList<IFormFile> files,
            IList<int> fileIndexes,
            IList<long> frameIds,
            int type,
            long sid,
            int serno,
            long id,
            string page)
        {
            UploadFileOutputDto response = new UploadFileOutputDto
            {
                Files = new List<FileItemDto>(),
                ErrorFiles = new List<string>()
            };
            try
            {
                if (type != (int)FileBindTypeEnum.產品)
                    throw new InvalidOperationException("不支援的 360 圖片綁定類型");
                if (frameIds == null || frameIds.Count == 0)
                    throw new InvalidOperationException("360 圖片至少需要一張影格");
                if (files.Count != fileIndexes.Count)
                    throw new InvalidOperationException("360 圖片與影格位置數量不一致");

                var uploadedByIndex = new Dictionary<int, IFormFile>();
                for (var i = 0; i < files.Count; i++)
                {
                    var index = fileIndexes[i];
                    if (index < 0 || index >= frameIds.Count || !uploadedByIndex.TryAdd(index, files[i]))
                        throw new InvalidOperationException("360 圖片影格位置無效或重複");
                }
                for (var i = 0; i < frameIds.Count; i++)
                {
                    if (frameIds[i] <= 0 && !uploadedByIndex.ContainsKey(i))
                        throw new InvalidOperationException($"第 {i + 1} 張 360 影格缺少檔案");
                }

                var websiteId = await loginUserData.GetWebsiteId();
                var userId = await loginUserData.GetUserId();
                var ownsProduct = await db.Prods.AnyAsync(e => !e.IsDeleted && e.Id == sid && e.FK_WebsiteId == websiteId);
                if (!ownsProduct)
                    throw new UnauthorizedAccessException("商品不存在或不屬於目前網站");
                var orgName = await loginUserData.GetWebsiteOrgName();
                var now = DateTime.Now;
                var removedFiles = new List<FileUpload>();
                var strategy = db.Database.CreateExecutionStrategy();

                await strategy.ExecuteAsync(async () =>
                {
                    var desiredIds = frameIds.ToList();
                    var oldGroupIds = new List<long>();
                    removedFiles = new List<FileUpload>();

                    await using var transaction = await db.Database.BeginTransactionAsync();
                    try
                    {
                        FileBind? bind = null;
                        FileUpload? oldParent = null;
                        List<FileBindMore> oldRelations = new List<FileBindMore>();

                    if (id > 0)
                    {
                        bind = await db.FileBinds
                            .Where(e => !e.IsDeleted && e.Sid == sid && e.type == type && e.FK_FileUploadId == id)
                            .FirstOrDefaultAsync();
                        oldParent = await db.FileUploads
                            .Where(e => !e.IsDeleted && e.Id == id && e.FK_WebsiteId == websiteId)
                            .FirstOrDefaultAsync();
                        if (bind == null || oldParent == null)
                            throw new UnauthorizedAccessException("360 圖片群組不存在或不屬於目前網站");

                        oldRelations = await db.FileBindMores
                            .Where(e => !e.IsDeleted && e.type == (int)FileBindMoreEnum.立體圖片 && e.FK_FileBindGuid == oldParent.GuidKey)
                            .OrderBy(e => e.Id)
                            .ToListAsync();
                        oldGroupIds.Add(oldParent.Id);
                        oldGroupIds.AddRange(oldRelations.Where(e => e.FK_FileUploadId.HasValue).Select(e => e.FK_FileUploadId!.Value));

                        if (desiredIds.Any(frameId => frameId > 0 && !oldGroupIds.Contains(frameId)))
                            throw new UnauthorizedAccessException("360 影格不屬於目前群組");
                    }
                    else if (desiredIds.Any(frameId => frameId > 0))
                    {
                        throw new InvalidOperationException("新建 360 圖片不可引用既有影格");
                    }

                    foreach (var pair in uploadedByIndex.OrderBy(e => e.Key))
                    {
                        var saved = await SaveFile(pair.Value, "", $"{page}/360", convert: false);
                        if (!saved.Id.HasValue || saved.Id.Value <= 0)
                            throw new InvalidOperationException($"第 {pair.Key + 1} 張 360 影格上傳失敗");
                        desiredIds[pair.Key] = saved.Id.Value;
                    }

                    if (desiredIds.Distinct().Count() != desiredIds.Count)
                        throw new InvalidOperationException("360 圖片不可重複使用同一影格");

                    var desiredUploads = await db.FileUploads
                        .Where(e => !e.IsDeleted && e.FK_WebsiteId == websiteId && desiredIds.Contains(e.Id))
                        .ToListAsync();
                    if (desiredUploads.Count != desiredIds.Count)
                        throw new UnauthorizedAccessException("部分 360 影格不存在或不屬於目前網站");
                    var desiredMap = desiredUploads.ToDictionary(e => e.Id);
                    var parent = desiredMap[desiredIds[0]];

                    foreach (var relation in oldRelations)
                    {
                        relation.IsDeleted = true;
                        relation.DeletionTime = now;
                        relation.DeleterUserId = userId;
                    }

                    if (bind == null)
                    {
                        bind = new FileBind
                        {
                            Guid = Guid.NewGuid(),
                            Sid = sid,
                            type = type,
                            CreatorUserId = userId,
                            CreationTime = now
                        };
                        db.FileBinds.Add(bind);
                    }
                    else
                    {
                        bind.LastModifierUserId = userId;
                        bind.LastModificationTime = now;
                    }

                    bind.Name = $"360°（{desiredIds.Count} 張）";
                    bind.num = desiredIds.Count;
                    bind.SerNo = serno;
                    bind.MediaLink = "";
                    bind.FK_FileUploadId = parent.Id;

                    for (var i = 1; i < desiredIds.Count; i++)
                    {
                        db.FileBindMores.Add(new FileBindMore
                        {
                            type = (int)FileBindMoreEnum.立體圖片,
                            FK_FileBindGuid = parent.GuidKey,
                            FK_FileUploadId = desiredIds[i],
                            CreatorUserId = userId,
                            CreationTime = now.AddTicks(i)
                        });
                    }

                    var removedIds = oldGroupIds.Except(desiredIds).ToList();
                    if (removedIds.Count > 0)
                    {
                        removedFiles = await db.FileUploads
                            .Where(e => !e.IsDeleted && e.FK_WebsiteId == websiteId && removedIds.Contains(e.Id))
                            .ToListAsync();
                    }

                    await db.SaveChangesAsync();
                    response.Files = desiredIds.Select(frameId =>
                    {
                        var upload = desiredMap[frameId];
                        var path = ApplyOrgToUploadPath(upload.DownloadFileName, orgName);
                        return new FileItemDto
                        {
                            Id = upload.Id,
                            Guid = upload.GuidKey,
                            Name = upload.OriginalFileName,
                            Path = path
                        };
                    }).ToList();
                    await transaction.CommitAsync();
                    response.Success = true;
                    }
                    catch
                    {
                        await transaction.RollbackAsync();
                        throw;
                    }
                });

                foreach (var removed in removedFiles)
                {
                    var deleteResponse = await deleteFile(removed.GuidKey);
                    if (!deleteResponse.Success)
                        throw new InvalidOperationException(
                            deleteResponse.Error ?? "360 圖片移至資源回收桶失敗");
                }
            }
            catch (Exception ex)
            {
                response.Success = false;
                response.ErrorFiles!.Add(ex.Message);
                response.Error = ex.Message;
            }
            return response;
        }
        private static bool TryNormalizeExternalVideo(string value, out string contentType, out string storedValue, out string canonicalUrl)
        {
            const string prefix = "external-video:v1:";
            contentType = "youtube";
            storedValue = value?.Trim() ?? "";
            canonicalUrl = $"https://www.youtube.com/watch?v={storedValue}";

            if (storedValue.Length > 200) return false;
            if (!storedValue.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return Regex.IsMatch(storedValue, @"^[\w-]{6,20}(&t=\d+)?$");

            var remainder = storedValue[prefix.Length..];
            var separator = remainder.IndexOf(':');
            if (separator <= 0) return false;

            var provider = remainder[..separator].ToLowerInvariant();
            string decodedUrl;
            try { decodedUrl = Uri.UnescapeDataString(remainder[(separator + 1)..]); }
            catch { return false; }

            if (!Uri.TryCreate(decodedUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;

            var host = uri.Host.ToLowerInvariant();
            var allowed = provider switch
            {
                "youtube" => host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtu.be",
                "facebook" => host is "facebook.com" or "www.facebook.com" or "fb.watch",
                "instagram" => host is "instagram.com" or "www.instagram.com",
                "threads" => host is "threads.com" or "www.threads.com" or "threads.net" or "www.threads.net",
                "x" => host is "x.com" or "www.x.com" or "twitter.com" or "www.twitter.com",
                _ => false
            };
            if (!allowed) return false;
            if (provider == "instagram" &&
                !Regex.IsMatch(uri.AbsolutePath, @"^/(p|reels?|tv)/[\w-]+/?$", RegexOptions.IgnoreCase)) return false;
            if (provider == "threads" &&
                !Regex.IsMatch(uri.AbsolutePath, @"^/@[\w.]+/post/[\w-]+/?$", RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(uri.AbsolutePath, @"^/t/[\w-]+/?$", RegexOptions.IgnoreCase)) return false;

            contentType = $"external-video/{provider}";
            canonicalUrl = uri.AbsoluteUri;
            return true;
        }

        private const string ExternalVideoMetadataPrefix = "external-video-meta:v1:";

        private static string NormalizeExternalVideoAspectRatio(string? value)
        {
            return value?.Trim().ToLowerInvariant() switch
            {
                "16:9" => "16:9",
                "9:16" => "9:16",
                "1:1" => "1:1",
                "4:3" => "4:3",
                _ => "auto"
            };
        }

        private static void ParseExternalVideoMetadata(string? areaKey, out string thumbnail, out string aspectRatio)
        {
            thumbnail = "";
            aspectRatio = "auto";
            var value = areaKey?.Trim() ?? "";
            if (value.Length == 0) return;

            if (!value.StartsWith(ExternalVideoMetadataPrefix, StringComparison.OrdinalIgnoreCase))
            {
                // 舊資料的 AreaKey 只存封面路徑。
                thumbnail = value;
                return;
            }

            var metadata = value.Substring(ExternalVideoMetadataPrefix.Length);
            var separator = metadata.IndexOf('|');
            if (separator < 0)
            {
                aspectRatio = NormalizeExternalVideoAspectRatio(metadata);
                return;
            }

            aspectRatio = NormalizeExternalVideoAspectRatio(metadata.Substring(0, separator));
            thumbnail = metadata.Substring(separator + 1);
        }

        private static string? BuildExternalVideoMetadata(string? thumbnail, string? aspectRatio)
        {
            var normalizedThumbnail = thumbnail?.Trim() ?? "";
            var normalizedAspectRatio = NormalizeExternalVideoAspectRatio(aspectRatio);
            if (normalizedThumbnail.Length == 0 && normalizedAspectRatio == "auto") return null;
            return $"{ExternalVideoMetadataPrefix}{normalizedAspectRatio}|{normalizedThumbnail}";
        }

        public Task<ResponseMessageDto> uploadYTLink(FileYTLinkUploadDto dto)
        {
            return uploadExternalVideo(dto, null, false, "auto");
        }

        public async Task<ResponseMessageDto> uploadExternalVideo(FileYTLinkUploadDto dto, IFormFile? thumbnail, bool removeThumbnail, string? aspectRatio)
        {
            ResponseMessageDto response = new ResponseMessageDto() { Success = true };

            try
            {
                if (!TryNormalizeExternalVideo(dto.File, out var contentType, out var storedValue, out var canonicalUrl))
                {
                    response.Success = false;
                    response.Error = "不支援的外嵌影片網址。支援 YouTube watch/shorts/youtu.be、Facebook watch/reel/videos/fb.watch、Instagram p/reel/reels/tv、Threads post/t、X 或 Twitter status 網址。";
                    return response;
                }

                long userId = await loginUserData.GetUserId();
                long savedId = 0;
                aspectRatio = NormalizeExternalVideoAspectRatio(aspectRatio);
                string? thumbnailPath = null;
                if (thumbnail != null && thumbnail.Length > 0)
                {
                    if (thumbnail.Length > 10 * 1024 * 1024 ||
                        !thumbnail.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("封面圖片僅支援 10 MB 以下的圖片檔案");

                    var thumbnailFile = await SaveFile(
                        thumbnail,
                        "",
                        "ExternalVideoThumbnail",
                        isTemp: true,
                        convert: true);
                    thumbnailPath = thumbnailFile.Path;
                }

                if (dto.Id == 0)
                {
                    long WebsiteID = await loginUserData.GetWebsiteId();
                    Guid key = Guid.NewGuid();

                    Core.Models.FileUpload fu = new Core.Models.FileUpload
                    {
                        FK_WebsiteId = WebsiteID,
                        GuidKey = Guid.NewGuid(),
                        ContentType = contentType,
                        OriginalFileName = storedValue,
                        DownloadFileName = canonicalUrl,
                        Size = 0,
                        FileGuid = key,
                        CreatorUserId = userId,
                        CreationTime = DateTime.Now,
                    };
                    db.FileUploads.Add(fu);
                    db.SaveChanges();

                    Core.Models.FileBind fb = new Core.Models.FileBind
                    {
                        Guid = Guid.NewGuid(),
                        Name = fu.OriginalFileName,
                        Sid = dto.SId,
                        type = dto.Type,
                        num = 1,
                        SerNo = dto.SerNo,
                        MediaLink = fu.DownloadFileName,
                        AreaKey = BuildExternalVideoMetadata(thumbnailPath, aspectRatio),
                        FK_FileUploadId = fu.Id,
                        CreatorUserId = userId,
                        CreationTime = DateTime.Now,
                    };
                    db.FileBinds.Add(fb);
                    savedId = fu.Id;
                    db.SaveChanges();
                }
                else
                {
                    var db_fu = db.FileUploads.Where(e => e.Id == dto.Id).FirstOrDefault();
                    if (db_fu != null)
                    {
                        db_fu.ContentType = contentType;
                        db_fu.OriginalFileName = storedValue;
                        db_fu.DownloadFileName = canonicalUrl;
                        db_fu.Size = 0;
                        db_fu.LastModificationTime = DateTime.Now;
                        db_fu.LastModifierUserId = userId;

                        var db_fb = db.FileBinds.Where(e => e.FK_FileUploadId == dto.Id).FirstOrDefault();
                        if (db_fb != null)
                        {

                            db_fb.SerNo = dto.SerNo;
                            db_fb.Name = db_fu.OriginalFileName;
                            db_fb.MediaLink = db_fu.DownloadFileName;
                            ParseExternalVideoMetadata(db_fb.AreaKey, out var existingThumbnail, out _);
                            if (removeThumbnail) existingThumbnail = "";
                            else if (!string.IsNullOrWhiteSpace(thumbnailPath)) existingThumbnail = thumbnailPath;
                            db_fb.AreaKey = BuildExternalVideoMetadata(existingThumbnail, aspectRatio);
                            db_fb.LastModifierUserId = userId;
                            db_fb.LastModificationTime = DateTime.Now;
                            savedId = db_fu.Id;
                            thumbnailPath = existingThumbnail;
                        }
                        else
                        {
                            response.Success = false;
                        }
                    }
                    else
                    {
                        response.Success = false;
                    }
                }
                db.SaveChanges();
                if (response.Success)
                {
                    response.Object = new { Id = savedId, Thumbnail = thumbnailPath, AspectRatio = aspectRatio };
                }

            }
            catch (Exception e)
            {
                response.Success = false;
                response.Error = e.Message;
            }

            return response;
        }
        public async Task<ResponseMessageDto> uploadImageLink(List<FileImageImportDto> dto)
        {
            ResponseMessageDto response = new ResponseMessageDto() { Success = true };
            if (dto.Count == 0) return response;

            List<FileUpload> files = await AddFileUploads(dto);
            db.FileUploads.AddRange(files);
            await db.SaveChangesAsync();

            List<FileBind> FileBinds = await AddFileBinds(dto);
            db.FileBinds.AddRange(FileBinds);
            await db.SaveChangesAsync();
            return response;
        }
        private async Task<List<FileUpload>> AddFileUploads(List<FileImageImportDto> dto)
        {
            long WebsiteID = await loginUserData.GetWebsiteId();
            string OrgName = await loginUserData.GetWebsiteOrgName();
            long userId = await loginUserData.GetUserId();
            List<FileUpload> files = new List<FileUpload>();
            List<string> fileNames = dto.Where(e => !string.IsNullOrEmpty(e.mediaLink)).Select(e => e.mediaLink).ToList();
            List<FileUpload> nowFiles = db.FileUploads
                                        .Where(e => !e.IsDeleted)
                                        .Where(e => e.DownloadFileName != null && fileNames.Contains(e.DownloadFileName))
                                        .Where(e => e.FK_WebsiteId == WebsiteID)
                                        .ToList();
            foreach (var file in dto)
            {
                try
                {
                    /*string dir = "";
					switch (file.Type)
					{
						case FileBindTypeEnum.產品:
							dir = "Product";
							break;
						case FileBindTypeEnum.技術證照:
							dir = "TechnicalCertificate";
							break;
						default:
							dir = "Orthers";
							break;
					}
					if (!(new Regex("^http")).IsMatch(file.mediaLink)) file.mediaLink = $"/upload/{dir}/{file.mediaLink}";*/

                    var myFile = nowFiles.Find(e => e.DownloadFileName == file.mediaLink);
                    var hasFile = files.Find(e => e.DownloadFileName == file.mediaLink);
                    if (myFile == null && hasFile == null)
                    {


                        Guid key = Guid.NewGuid();
                        FileUpload fu = new FileUpload
                        {
                            FK_WebsiteId = WebsiteID,
                            GuidKey = Guid.NewGuid(),
                            ContentType = "image/",
                            OriginalFileName = file.mediaLink,
                            DownloadFileName = file.mediaLink,
                            Size = 0,
                            FileGuid = key,
                            CreatorUserId = userId
                        };
                        files.Add(fu);
                    }
                }
                catch (Exception e)
                {

                }
            }
            return files;
        }
        private async Task<List<FileBind>> AddFileBinds(List<FileImageImportDto> dto)
        {
            long WebsiteID = await loginUserData.GetWebsiteId();
            long userId = await loginUserData.GetUserId();
            var filesName = dto.Select(o => o.mediaLink).ToList();
            var allFile = await db.FileUploads
                            .Where(e => e.FK_WebsiteId == WebsiteID)
                            .Where(e => !e.IsDeleted)
                            .Where(f => filesName.Contains(f.DownloadFileName))
                            .ToListAsync();
            var fileByName = allFile
                .Where(e => !string.IsNullOrEmpty(e.DownloadFileName))
                .GroupBy(e => e.DownloadFileName!)
                .ToDictionary(e => e.Key, e => e.First());
            var fileIds = allFile.Select(e => e.Id).ToList();
            var sideIds = dto.Select(e => e.SId).Distinct().ToList();
            var bindTypes = dto.Select(e => (int)e.Type).Distinct().ToList();
            var existingBinds = await db.FileBinds
                .Where(e => !e.IsDeleted
                    && e.FK_FileUploadId.HasValue
                    && fileIds.Contains(e.FK_FileUploadId.Value)
                    && sideIds.Contains(e.Sid)
                    && bindTypes.Contains(e.type))
                .ToListAsync();
            var bindByKey = existingBinds
                .GroupBy(e => (e.FK_FileUploadId!.Value, e.Sid, e.type))
                .ToDictionary(e => e.Key, e => e.First());
            List<FileBind> FileBinds = new List<FileBind>();
            foreach (var file in dto)
            {
                if (!fileByName.TryGetValue(file.mediaLink, out var uploadedFile))
                    continue;
                var key = (uploadedFile.Id, file.SId, (int)file.Type);
                bindByKey.TryGetValue(key, out var myFileBind);
                if (myFileBind == null)
                {
                    FileBind fb = new FileBind
                    {
                        Guid = Guid.NewGuid(),
                        Name = string.IsNullOrEmpty(file.Name) ? file.mediaLink : file.Name,
                        Sid = file.SId,
                        type = (int)file.Type,
                        num = 1,
                        SerNo = file.SerNo,
                        MediaLink = file.mediaLink,
                        FK_FileUploadId = uploadedFile.Id,
                        CreatorUserId = userId,
                        CreationTime = DateTime.Now,
                    };
                    FileBinds.Add(fb);
                    bindByKey[key] = fb;
                }
                else if (myFileBind != null)
                {
                    myFileBind.SerNo = file.SerNo;
                    myFileBind.Name = string.IsNullOrEmpty(file.Name) ? file.mediaLink : file.Name;
                    myFileBind.FK_FileUploadId = uploadedFile.Id;
                    myFileBind.MediaLink = file.mediaLink;
                    myFileBind.LastModifierUserId = userId;
                    myFileBind.LastModificationTime = DateTime.Now;
                }
            }
            return FileBinds;
        }
        public async Task<ResponseMessageDto> uploadImageLink(FileImageImportDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto() { Success = true };

            try
            {
                long WebsiteID = await loginUserData.GetWebsiteId();
                long userId = await loginUserData.GetUserId();
                var myFile = await db.FileUploads.Where(e => e.DownloadFileName == dto.mediaLink).FirstOrDefaultAsync();
                if (myFile != null) dto.Id = myFile.Id;
                else
                {
                    Guid key = Guid.NewGuid();
                    FileUpload fu = new FileUpload
                    {
                        FK_WebsiteId = WebsiteID,
                        GuidKey = Guid.NewGuid(),
                        ContentType = "image/",
                        OriginalFileName = dto.mediaLink,
                        DownloadFileName = dto.mediaLink,
                        Size = 0,
                        FileGuid = key,
                        CreatorUserId = userId
                    };
                    db.FileUploads.Add(fu);
                    db.SaveChanges();
                    dto.Id = fu.Id;
                }
                var myFileBind = db.FileBinds
                        .Where(e => e.FK_FileUploadId == dto.Id)
                        .Where(e => e.Sid == dto.SId)
                        .Where(e => e.type == (int)dto.Type)
                        .FirstOrDefault();
                if (myFileBind == null)
                {
                    FileBind fb = new FileBind
                    {
                        Guid = Guid.NewGuid(),
                        Name = dto.mediaLink,
                        Sid = dto.SId,
                        type = (int)dto.Type,
                        num = 1,
                        SerNo = dto.SerNo,
                        MediaLink = dto.mediaLink,
                        FK_FileUploadId = dto.Id,
                        CreatorUserId = userId,
                        CreationTime = DateTime.Now,
                    };
                    db.FileBinds.Add(fb);
                }
                else
                {
                    myFileBind.SerNo = dto.SerNo;
                    myFileBind.Name = dto.mediaLink;
                    myFileBind.FK_FileUploadId = dto.Id;
                    myFileBind.MediaLink = dto.mediaLink;
                    myFileBind.LastModifierUserId = userId;
                    myFileBind.LastModificationTime = DateTime.Now;
                }
                db.SaveChanges();
            }
            catch (Exception e)
            {
                response.Success = false;
                response.Error = e.Message;
            }

            return response;
        }
        // size = 1 原圖 2中縮圖 3小縮圖
        public async Task<List<FileGetImgDto>> getImgFiles(FileGetImgInputDto dto)
        {
            if (dto == null) return new();
            return await getImgsFiles(new FileGetImgsInputDto
            {
                Sid = new List<long> { dto.Sid },
                Type = dto.Type,
                Size = dto.Size
            });
        }
        public async Task<List<FileGetImgDto>> getImgsFiles(FileGetImgsInputDto dto)
        {
            if (dto?.Sid == null || dto.Sid.Count == 0) return new();

            var binds = await db.FileBinds
                .AsNoTracking()
                .Where(b => !b.IsDeleted && dto.Sid.Contains(b.Sid) && b.type == dto.Type)
                .Where(b => b.FK_FileUploadId.HasValue)
                .Select(b => new { b.Sid, UploadId = b.FK_FileUploadId!.Value, b.SerNo, b.Name }) // 取出 FileBinds.Name
                .ToListAsync();

            if (binds.Count == 0) return new();

            var uploadIds = binds.Select(x => x.UploadId).Distinct().ToList();

            // 不同文章的封面可共用同一份匯入圖片，每篇文章都要有自己的 Sid。
            if (dto.Type == (int)FileBindTypeEnum.文章管理)
            {
                var images = (await _getLinksByUploadIdsAsync(uploadIds, dto.Size)).ToDictionary(image => image.Id);
                var articleOrder = dto.Sid.Select((id, index) => (id, index)).ToDictionary(item => item.id, item => item.index);
                return binds.Where(bind => images.ContainsKey(bind.UploadId))
                    .OrderBy(bind => articleOrder[bind.Sid]).ThenBy(bind => bind.SerNo).ThenBy(bind => bind.UploadId)
                    .DistinctBy(bind => (bind.Sid, bind.UploadId))
                    .Select(bind =>
                    {
                        var image = images[bind.UploadId];
                        return new FileGetImgDto
                        {
                            Id = image.Id,
                            Sid = bind.Sid,
                            Name = string.IsNullOrWhiteSpace(bind.Name) ? image.Name : bind.Name,
                            Link = image.Link,
                            Size = image.Size
                        };
                    }).ToList();
            }

            // 同一 UploadId 可能對應多筆 bind，沿用 SerNo 最小者
            var uploadIdMeta = binds
                .GroupBy(x => x.UploadId)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var first = g.OrderBy(x => x.SerNo).First();
                        return (Sid: first.Sid, BindName: first.Name);
                    });

            var imgDtos = await _getLinksByUploadIdsAsync(uploadIds, dto.Size, uploadIdMeta);

            var serNoMap = binds
                .GroupBy(b => b.UploadId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Min(x => x.SerNo)
                );

            var sidOrder = dto.Sid
                .Select((sid, index) => new { sid, index })
                .ToDictionary(x => x.sid, x => x.index);

            imgDtos = imgDtos
                .OrderBy(d => sidOrder.TryGetValue(d.Sid, out var idx) ? idx : int.MaxValue)
                .ThenBy(d => serNoMap.TryGetValue(d.Id, out var serno) ? serno : int.MaxValue)
                .ThenBy(d => d.Id)
                .ToList();

            return imgDtos;
        }
        public async Task<List<string>> getImgFilesById(List<long> ids, int size)
        {
            var imgDtos = await _getLinksByUploadIdsAsync(ids, size);
            return imgDtos.Select(i => i.Link).ToList();
        }
        public async Task<Dictionary<long, string>> GetImgFileMapByIdAsync(List<long> ids, int size)
        {
            var distinctIds = ids?.Where(id => id > 0).Distinct().ToList() ?? new List<long>();
            if (distinctIds.Count == 0) return new Dictionary<long, string>();

            var imgDtos = await _getLinksByUploadIdsAsync(distinctIds, size);
            return imgDtos
                .GroupBy(image => image.Id)
                .ToDictionary(group => group.Key, group => group.First().Link);
        }
        private async Task<List<FileGetImgDto>> _getLinksByUploadIdsAsync(
            List<long> uploadIds, int size,
            Dictionary<long, (long Sid, string? BindName)>? uploadIdMeta = null)
        {
            var result = new List<FileGetImgDto>();
            if (uploadIds == null || uploadIds.Count == 0) return result;

            long websiteId = await loginUserData.GetWebsiteId();
            if (websiteId == 0) websiteId = configuration.GetValue<long>("WebConfig:SiteId");

            string orgName = await loginUserData.GetWebsiteOrgName();
            orgName = string.IsNullOrEmpty(orgName) ? "" : $"/{orgName}";

            var uploads = await db.FileUploads
                .AsNoTracking()
                .Where(u => uploadIds.Contains(u.Id) && !u.IsDeleted && u.FK_WebsiteId == websiteId)
                .Select(u => new { u.Id, u.FK_WebsiteId, u.GuidKey, u.DownloadFileName, u.OriginalFileName, u.Size })
                .ToListAsync();

            if (uploads.Count == 0) return result;

            var allSiteIds = new HashSet<long>(uploads.Select(u => (long)u.FK_WebsiteId)) { websiteId };

            Dictionary<Guid, List<long>>? moreIdsByGuid = null;
            Dictionary<long, (long Size, string Download, string Original, long FK_WebsiteId)>? childUploadMap = null;

            if (size != 1)
            {
                var guids = uploads.Where(u => u.GuidKey != Guid.Empty).Select(u => u.GuidKey).Distinct().ToList();
                if (guids.Count > 0)
                {
                    var more = await db.FileBindMores
                        .AsNoTracking()
                        .Where(m => !m.IsDeleted && m.type == (int)FileBindMoreEnum.壓縮圖片
                            && guids.Contains(m.FK_FileBindGuid) && m.FK_FileUploadId.HasValue)
                        .Select(m => new { m.FK_FileBindGuid, FK_FileUploadId = m.FK_FileUploadId!.Value })
                        .ToListAsync();

                    moreIdsByGuid = more
                        .GroupBy(m => m.FK_FileBindGuid)
                        .ToDictionary(g => g.Key, g => g.Select(x => x.FK_FileUploadId).ToList());

                    var childIds = more.Select(x => x.FK_FileUploadId).Distinct().ToList();
                    if (childIds.Count > 0)
                    {
                        var childs = await db.FileUploads
                            .AsNoTracking()
                            .Where(u => childIds.Contains(u.Id))
                            .Select(u => new { u.Id, u.FK_WebsiteId, u.DownloadFileName, u.OriginalFileName, u.Size })
                            .ToListAsync();

                        childUploadMap = childs.ToDictionary(
                            u => u.Id,
                            u => (u.Size, u.DownloadFileName ?? "", u.OriginalFileName, u.FK_WebsiteId));

                        foreach (var w in childs.Select(c => (long)c.FK_WebsiteId).Distinct())
                            allSiteIds.Add(w);
                    }
                }
            }

            var siteOrgMap = await db.Websites
                .AsNoTracking()
                .Where(w => allSiteIds.Contains(w.Id))
                .Select(w => new { w.Id, w.OrgName })
                .ToDictionaryAsync(w => (long)w.Id, w => w.OrgName);

            string BuildLink(string downloadFileName, long fileWebsiteId)
            {
                var imageOrgName = orgName;
                if (!string.IsNullOrEmpty(imageOrgName) && fileWebsiteId != websiteId)
                {
                    if (siteOrgMap.TryGetValue(fileWebsiteId, out var otherOrg) && !string.IsNullOrEmpty(otherOrg))
                        imageOrgName = $"/{otherOrg}";
                }
                return downloadFileName.Replace("upload", $"upload{imageOrgName}");
            }

            static string FileNameOnly(string? path)
            {
                if (string.IsNullOrEmpty(path)) return "";
                return System.IO.Path.GetFileName(path); // 自動只留檔名（支援 / 與 \）
            }

            foreach (var up in uploads)
            {
                string link = BuildLink(up.DownloadFileName, up.FK_WebsiteId);
                string originalName = up.OriginalFileName; // 可能含路徑，稍後只取檔名

                if (size != 1 && up.GuidKey != Guid.Empty &&
                    moreIdsByGuid != null && childUploadMap != null &&
                    moreIdsByGuid.TryGetValue(up.GuidKey, out var childIds) &&
                    childIds.Count > 0)
                {
                    var candidates = childIds
                        .Where(id => childUploadMap.ContainsKey(id))
                        .Select(id => childUploadMap[id])
                        .OrderByDescending(x => x.Size)
                        .ToList();

                    if (candidates.Count == 2 && (size - 2) >= 0 && (size - 2) < 2)
                    {
                        var pick = candidates[size - 2];
                        link = BuildLink(pick.Download, pick.FK_WebsiteId);
                        originalName = pick.Original;
                    }
                    else if (candidates.Count == 1)
                    {
                        var pick = candidates[0];
                        link = BuildLink(pick.Download, pick.FK_WebsiteId);
                        originalName = pick.Original;
                    }
                }

                // 這裡優先使用 FileBinds.Name
                long sid = 0;
                string name = FileNameOnly(originalName); // 預設退回「只保留檔名」

                if (uploadIdMeta != null && uploadIdMeta.TryGetValue(up.Id, out var meta))
                {
                    sid = meta.Sid;
                    if (!string.IsNullOrWhiteSpace(meta.BindName))
                        name = meta.BindName!;
                }

                result.Add(new FileGetImgDto
                {
                    Id = up.Id,
                    Name = name,     // ← 以 FileBinds.Name 為主；空時退回檔名
                    Link = link,
                    Sid = sid,
                    Size = up.Size
                });
            }

            return result;
        }
        public async Task<List<FileGetProdDisplayDto>> getProdFiles(long Pid)
        {
            var output = new List<FileGetProdDisplayDto>();
            string orgName = await loginUserData.GetWebsiteOrgName();
            try
            {
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
                if (websiteId == 0)
                {
                    websiteId = await loginUserData.GetWebsiteId();
                }

                var fbs = await (db.FileBinds.Where(e => e.Sid == Pid && e.type == (int)FileBindTypeEnum.產品檔案).Where(e => !e.IsDeleted).OrderBy(e => e.SerNo)).ToListAsync();
                if (fbs != null)
                {
                    foreach (var fb in fbs)
                    {
                        var fu = await (db.FileUploads.Where(e => e.Id == fb.FK_FileUploadId)).FirstOrDefaultAsync();
                        if (fu != null)
                        {
                            string MediaLink = fb.MediaLink;
                            if (orgName != "")
                            {
                                MediaLink = MediaLink.Replace("upload", $"upload/{orgName}");
                            }
                            output.Add(new FileGetProdDisplayDto
                            {
                                Id = fu.Id,
                                Name = string.IsNullOrEmpty(fb.Name) ? fu.OriginalFileName : fb.Name,
                                FileType = 5,
                                Link = new List<string> { MediaLink },
                                SerNo = fb.SerNo,
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {

            }
            return output;
        }
        public async Task<List<FileGetArticleDisplayDto>> getArticleFiles(long Aid)
        {
            var output = new List<FileGetArticleDisplayDto>();
            string orgName = await loginUserData.GetWebsiteOrgName();
            try
            {
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
                if (websiteId == 0)
                {
                    websiteId = await loginUserData.GetWebsiteId();
                }

                var fbs = await (db.FileBinds.Where(e => e.Sid == Aid && e.type == (int)FileBindTypeEnum.文章檔案).Where(e => !e.IsDeleted).OrderBy(e => e.SerNo)).ToListAsync();
                if (fbs != null)
                {
                    foreach (var fb in fbs)
                    {
                        var fu = await (db.FileUploads.Where(e => e.Id == fb.FK_FileUploadId)).FirstOrDefaultAsync();
                        if (fu != null)
                        {
                            string MediaLink = fb.MediaLink;
                            if (orgName != "")
                            {
                                MediaLink = MediaLink.Replace("upload", $"upload/{orgName}");
                            }
                            if (MediaLink == "") MediaLink = fu.DownloadFileName ?? "";

                            var size = "0";

                            if (fu.Size < 1024) size = $"{fu.Size} B";
                            else if (fu.Size < 1024 * 1024) size = $"{fu.Size / 1024.0:F1} KB";
                            else if (fu.Size < 1024 * 1024 * 1024) size = $"{fu.Size / (1024.0 * 1024):F1} MB";
                            else size = $"{fu.Size / (1024.0 * 1024 * 1024):F1} GB";

                            var link = fu.IsEncryption ? $"/api/FileUpload/DecryptFile?fid={fu.Id}" : MediaLink.Replace("upload", $"upload/{orgName}");

                            output.Add(new FileGetArticleDisplayDto
                            {
                                Id = fu.Id,
                                Name = fb.Name,
                                Extension = GetExtension(fu.ContentType),
                                FileType = 5,
                                Link = new List<string> { link },
                                SerNo = fb.SerNo,
                                isEncryption = fu.IsEncryption,
                                isVisible = fb.IsVisible,
                                areakey = fb.AreaKey ?? "",
                                size = size,
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {

            }
            return output;
        }
        private string GetExtension(string ContentType)
        {
            var mimeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // Office
                { "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx" },
                { "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx" },
                { "application/vnd.openxmlformats-officedocument.presentationml.presentation", "pptx" },
                { "application/msword", "doc" },
                { "application/vnd.ms-excel", "xls" },
                { "application/vnd.ms-powerpoint", "ppt" },

                // PDF
                { "application/pdf", "pdf" },

                // Text
                { "text/plain", "txt" },

                // Images
                { "image/png", "png" },
                { "image/jpeg", "jpg" },
                { "image/jpg", "jpg" },
                { "image/gif", "gif" },
                { "image/webp", "webp" },
                { "image/avif", "avif" },
                { "image/svg+xml", "svg" },
                { "image/bmp", "bmp" },

                // Archive
                { "application/zip", "zip" },
                { "application/x-rar-compressed", "rar" },
                { "application/x-7z-compressed", "7z" },
            };

            string ext = mimeMap.TryGetValue(ContentType, out var value) ? value : "";

            return ext;
        }
        public async Task<List<FileGetDisplayDto>> getAdvertiseFiles(long Aid, int type)
        {
            var filesByAdvertise = await GetAdvertiseFilesBatchAsync(new[] { Aid }, type);
            return filesByAdvertise.GetValueOrDefault(Aid) ?? new List<FileGetDisplayDto>();
        }

        public async Task<Dictionary<long, List<FileGetDisplayDto>>> GetAdvertiseFilesBatchAsync(
            IReadOnlyCollection<long> advertiseIds,
            int type)
        {
            var ids = advertiseIds?.Where(id => id > 0).Distinct().ToList() ?? new List<long>();
            var output = ids.ToDictionary(id => id, _ => new List<FileGetDisplayDto>());
            if (!ids.Any()) return output;

            var orgName = await loginUserData.GetWebsiteOrgName();
            var fileRows = await (
                from bind in db.FileBinds.AsNoTracking()
                join upload in db.FileUploads.AsNoTracking()
                    on bind.FK_FileUploadId equals (long?)upload.Id
                where ids.Contains(bind.Sid)
                    && bind.type == type
                    && !bind.IsDeleted
                    && !upload.IsDeleted
                orderby bind.Sid, bind.SerNo, bind.Id
                select new
                {
                    AdvertiseId = bind.Sid,
                    FileId = upload.Id,
                    bind.Name,
                    bind.MediaLink,
                    upload.DownloadFileName,
                    upload.ContentType
                }).ToListAsync();

            foreach (var fileRow in fileRows)
            {
                var mediaLink = string.IsNullOrWhiteSpace(fileRow.MediaLink)
                    ? fileRow.DownloadFileName ?? string.Empty
                    : fileRow.MediaLink;
                var contentType = fileRow.ContentType ?? string.Empty;
                var fileType = contentType.Equals("youtube", StringComparison.OrdinalIgnoreCase) ||
                    IsYoutubeMediaLink(mediaLink)
                    ? 3
                    : contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                        ? 1
                        : contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
                            ? 2
                            : 0;

                output[fileRow.AdvertiseId].Add(new FileGetDisplayDto
                {
                    Id = fileRow.FileId,
                    Link = ApplyAdvertiseMediaPath(mediaLink, orgName),
                    Name = fileRow.Name,
                    FileType = fileType,
                    Video_Type = fileType == 2 ? contentType : null
                });
            }

            return output;
        }

        private static bool IsYoutubeMediaLink(string mediaLink)
        {
            if (!Uri.TryCreate(mediaLink, UriKind.Absolute, out var uri)) return false;

            var host = uri.Host;
            return host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) ||
                host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase) ||
                host.Equals("youtube-nocookie.com", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".youtube-nocookie.com", StringComparison.OrdinalIgnoreCase);
        }

        private static string ApplyAdvertiseMediaPath(string mediaLink, string orgName)
        {
            if (string.IsNullOrWhiteSpace(orgName) ||
                !mediaLink.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase) ||
                mediaLink.StartsWith($"/upload/{orgName}/", StringComparison.OrdinalIgnoreCase))
            {
                return mediaLink;
            }

            return $"/upload/{orgName}/{mediaLink.Substring("/upload/".Length)}";
        }

        public Task<List<FileGetProdDisplayDto>> getProdMultimedia(long Pid, int size)
        {
            return getBindMultimedia(Pid, size, FileBindTypeEnum.產品);
        }

        public Task<List<FileGetProdDisplayDto>> getSpecMultimedia(long Pid, int size)
        {
            return getBindMultimedia(Pid, size, FileBindTypeEnum.產品規格圖);
        }

        public async Task<int> CountBindFilesAsync(long sid, int type)
        {
            return await db.FileBinds
                .Where(e => e.Sid == sid && e.type == type && !e.IsDeleted)
                .CountAsync();
        }

        private async Task<List<FileGetProdDisplayDto>> getBindMultimedia(long Pid, int size, FileBindTypeEnum bindType)
        {
            var output = new List<FileGetProdDisplayDto>();
            string orgName = await loginUserData.GetWebsiteOrgName();

            try
            {
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
                if (websiteId == 0)
                {
                    websiteId = await loginUserData.GetWebsiteId();
                }

                var fbs = await (db.FileBinds.Where(e => e.Sid == Pid && e.type == (int)bindType).Where(e => !e.IsDeleted)).ToListAsync();

                if (fbs != null)
                {
                    foreach (var fb in fbs)
                    {
                        if (fb.MediaLink != "")
                        {
                            var file_type = 0;
                            var fu = await (db.FileUploads.Where(e => e.Id == fb.FK_FileUploadId)).FirstOrDefaultAsync();

                            if (fu != null && (
                                Regex.IsMatch(fu.ContentType ?? "", @"^(youtube|external-video/)", RegexOptions.IgnoreCase) ||
                                Regex.IsMatch(fb.MediaLink, @"^https://(www\.)?youtube.com/[\w\W]*", RegexOptions.IgnoreCase)))
                            {
                                file_type = 4;
                            }
                            else
                            {
                                if (fu != null)
                                {
                                    if (Regex.IsMatch(fu.ContentType, @"^image/[\w\W]*", RegexOptions.IgnoreCase))
                                    {
                                        file_type = fb.num == 1 ? 1 : 2;
                                    }
                                    else if (Regex.IsMatch(fu.ContentType, @"^video/[\w\W]*", RegexOptions.IgnoreCase))
                                    {
                                        file_type = 3;
                                    }
                                }
                            }

                            if (fu == null) continue;
                            var links = new List<string> { fb.MediaLink };
                            if (file_type == 4)
                            {
                                ParseExternalVideoMetadata(fb.AreaKey, out var externalVideoThumbnail, out var externalVideoAspectRatio);
                                links.Add(externalVideoThumbnail);
                                links.Add(externalVideoAspectRatio);
                            }

                            output.Add(new FileGetProdDisplayDto
                            {
                                Id = fu.Id,
                                Name = file_type == 1 ? GetProductImageDisplayName(fb, fu) : fb.Name,
                                OriginalName = file_type == 1 ? ProductImageName.Default(fu.OriginalFileName) : null,
                                Alt = file_type == 1 ? ProductImageName.Alt(fb.Name, fu.OriginalFileName, fb.MediaLink) : null,
                                FileType = file_type,
                                Link = links,
                                SerNo = fb.SerNo,
                            });
                        }
                        else
                        {
                            var fu = await (db.FileUploads.Where(e => e.Id == fb.FK_FileUploadId)).FirstOrDefaultAsync();
                            if (fu != null)
                            {
                                if (Regex.IsMatch(fu.ContentType, @"^image/[\w\W]*", RegexOptions.IgnoreCase))
                                {
                                    if (fb.num == 1)
                                    {
                                        var ids = new List<long> { fu.Id };
                                        var file_link = await this.getImgFilesById(ids, size);

                                        output.Add(new FileGetProdDisplayDto
                                        {
                                            Id = fu.Id,
                                            Name = GetProductImageDisplayName(fb, fu),
                                            OriginalName = ProductImageName.Default(fu.OriginalFileName),
                                            Alt = ProductImageName.Alt(fb.Name, fu.OriginalFileName, fb.MediaLink),
                                            FileType = 1,
                                            Link = file_link,
                                            SerNo = fb.SerNo,
                                        });
                                    }
                                    else
                                    {
                                        var relations = await db.FileBindMores
                                            .Where(e => !e.IsDeleted && e.type == (int)FileBindMoreEnum.立體圖片 && e.FK_FileBindGuid == fu.GuidKey)
                                            .OrderBy(e => e.Id)
                                            .ToListAsync();
                                        var frameIds = new List<long> { fu.Id };
                                        frameIds.AddRange(relations
                                            .Where(e => e.FK_FileUploadId.HasValue)
                                            .Select(e => e.FK_FileUploadId!.Value));

                                        var frameUploads = await db.FileUploads
                                            .Where(e => !e.IsDeleted && e.FK_WebsiteId == websiteId && frameIds.Contains(e.Id))
                                            .ToListAsync();
                                        var frameMap = frameUploads.ToDictionary(e => e.Id);
                                        var orderedIds = frameIds.Where(frameMap.ContainsKey).ToList();
                                        var links = orderedIds
                                            .Select(frameId => NormalizeStoredUploadPath(frameMap[frameId].DownloadFileName))
                                            .ToList();

                                        if (links.Count > 0)
                                        {
                                            output.Add(new FileGetProdDisplayDto
                                            {
                                                Id = fu.Id,
                                                Name = fb.Name,
                                                FileType = 2,
                                                Link = links,
                                                FrameIds = orderedIds,
                                                AmountX = links.Count,
                                                SerNo = fb.SerNo,
                                            });
                                        }
                                    }
                                }
                                else if (Regex.IsMatch(fu.ContentType, @"^video/[\w\W]*", RegexOptions.IgnoreCase))
                                {
                                    output.Add(new FileGetProdDisplayDto
                                    {
                                        Id = fu.Id,
                                        Name = fb.Name,
                                        FileType = 3,
                                        Link = new List<string> { fu.DownloadFileName == null ? "" : fu.DownloadFileName },
                                        SerNo = fb.SerNo,
                                    });
                                }
                            }
                        }
                    }
                }

                output.Sort((x, y) => (x.SerNo.CompareTo(y.SerNo) * 2 + x.Id.CompareTo(y.Id)));
                for (var i = 0; i < output.Count; i++)
                {
                    for (var j = 0; j < output[i].Link.Count; j++)
                    {
                        if (orgName != "")
                        {
                            output[i].Link[j] = ApplyOrgToUploadPath(output[i].Link[j], orgName);
                        }
                    }
                }

                return output;
            }
            catch (Exception e)
            {
                return output;
            }
        }
        private static string GetProductImageDisplayName(FileBind bind, Core.Models.FileUpload upload) =>
            ProductImageName.Custom(bind.Name, upload.OriginalFileName, bind.MediaLink)
                ?? ProductImageName.Default(upload.OriginalFileName);

        // 商品頁首圖的 alt：先找商品圖，再找該商品的規格圖；使用者沒改過名稱時回傳 null
        public async Task<string?> GetProductImageAltAsync(long prodId, long uploadId)
        {
            var bind = await db.FileBinds.AsNoTracking()
                .Where(e => !e.IsDeleted && e.num == 1 && e.FK_FileUploadId == uploadId
                    && e.fileUpload!.ContentType.StartsWith("image/")
                    && ((e.type == (int)FileBindTypeEnum.產品 && e.Sid == prodId)
                        || (e.type == (int)FileBindTypeEnum.產品規格圖
                            && db.Prod_Stocks.Any(s => s.Id == e.Sid && s.FK_Pid == prodId && !s.IsDeleted))))
                .OrderBy(e => e.type == (int)FileBindTypeEnum.產品 ? 0 : 1).ThenBy(e => e.SerNo).ThenBy(e => e.Id)
                .Select(e => new { e.Name, e.MediaLink, e.fileUpload!.OriginalFileName })
                .FirstOrDefaultAsync();
            return bind == null ? null : ProductImageName.Alt(bind.Name, bind.OriginalFileName, bind.MediaLink);
        }

        public async Task<string> getImgUrl(long? imgid, long websiteid)
        {
            try
            {
                var files = await (db.FileUploads
                            .Where(e => e.FK_WebsiteId == websiteid)
                            .Where(e => e.Id == imgid)
                            .Where(e => !e.IsDeleted)
                            .Select(e => e.DownloadFileName).FirstOrDefaultAsync());
                return files;
            }
            catch (Exception ex)
            {
                return "";
            }
        }
        public async Task<ResponseMessageDto> fileSortChange(FileChangeSortDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var checkStatus = new List<int> { (int)FileBindTypeEnum.產品, (int)FileBindTypeEnum.產品規格圖, (int)FileBindTypeEnum.產品檔案, (int)FileBindTypeEnum.文章檔案 };
                var userid = await loginUserData.GetUserId();
                var db_fb = await db.FileBinds.Where(e => !e.IsDeleted && e.Sid == dto.sid && e.FK_FileUploadId == dto.id)
                    .Where(e => checkStatus.Contains(e.type))
                    .FirstOrDefaultAsync();
                if (db_fb != null)
                {
                    db_fb.SerNo = dto.SerNo;
                    db_fb.LastModifierUserId = userid;
                    db_fb.LastModificationTime = DateTime.Now;
                }
                db.SaveChanges();
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            return response;

        }
        public async Task<ResponseMessageDto> fileDataChange(FileDataChangeDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var userid = await loginUserData.GetUserId();
                var type = dto.Type ?? (int)FileBindTypeEnum.文章檔案;
                if (!await IsFileOwnerInCurrentWebsiteAsync(type, dto.SId)) throw new Exception("查無對應FileBinds");
                var db_fb = await db.FileBinds.Include(e => e.fileUpload)
                    .Where(e => !e.IsDeleted && e.Sid == dto.SId && e.FK_FileUploadId == dto.Id)
                    .Where(e => e.type == type)
                    .FirstOrDefaultAsync();
                if (db_fb != null)
                {
                    if (dto.SerNo.HasValue) db_fb.SerNo = dto.SerNo.Value;
                    if (dto.FileName != null)
                    {
                        if (type == (int)FileBindTypeEnum.文章檔案) db_fb.Name = dto.FileName;
                        else if (db_fb.num == 1 && db_fb.fileUpload?.ContentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true)
                            db_fb.Name = ProductImageName.ToStored(dto.FileName, db_fb.fileUpload.OriginalFileName);
                        else throw new Exception("只有一般圖片可以修改名稱");
                    }
                    if (dto.AreaKey != null) db_fb.AreaKey = dto.AreaKey;
                    if (dto.IsVisible.HasValue) db_fb.IsVisible = dto.IsVisible.Value;
                    db_fb.LastModifierUserId = userid;
                    db_fb.LastModificationTime = DateTime.Now;

                    db.SaveChanges();
                    response.Success = true;
                }
                else throw new Exception("查無對應FileBinds");
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }
            return response;
        }
        // 檔案綁定的對象（商品、規格、文章）必須屬於目前網站
        private async Task<bool> IsFileOwnerInCurrentWebsiteAsync(int type, long sid)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            return type switch
            {
                (int)FileBindTypeEnum.產品 => await db.Prods.AnyAsync(p => p.Id == sid && p.FK_WebsiteId == websiteId && !p.IsDeleted),
                (int)FileBindTypeEnum.產品規格圖 => await db.Prod_Stocks.AnyAsync(s => s.Id == sid && !s.IsDeleted
                    && db.Prods.Any(p => p.Id == s.FK_Pid && p.FK_WebsiteId == websiteId && !p.IsDeleted)),
                (int)FileBindTypeEnum.文章檔案 => await db.Article.AnyAsync(a => a.Id == sid && a.FK_WebsiteId == websiteId && !a.IsDeleted),
                _ => false
            };
        }
        public async Task<ResponseMessageDto> deleteFile(string path)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            if (fileReferenceScanner == null)
            {
                response.Success = false;
                response.Error = "目前執行環境未啟用檔案回收權限";
                return response;
            }
            try
            {
                if (File.Exists(path))
                {
                    File.Delete($"{path}");
                }
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            await loginUserData.SetLogs(path, JsonConvert.SerializeObject(response));
            return response;
        }
        public async Task<ResponseMessageDto> deleteFile(Guid key)
        {
            var response = new ResponseMessageDto();
            if (fileReferenceScanner == null)
            {
                response.Success = false;
                response.Error = "目前執行環境未啟用檔案回收權限";
                return response;
            }
            try
            {
                var websiteId = await loginUserData.GetWebsiteId();
                var file = await db.FileUploads
                    .Where(e => e.GuidKey == key)
                    .Where(e => e.FK_WebsiteId == websiteId)
                    .Where(e => !e.IsDeleted)
                    .FirstOrDefaultAsync();
                if (file == null)
                    throw new Exception("檔案不存在");

                var bindings = await db.FileBinds
                    .Where(item => item.FK_FileUploadId == file.Id && !item.IsDeleted)
                    .Select(item => new { item.Sid, item.type })
                    .Distinct()
                    .ToListAsync();
                if (bindings.Count == 0)
                {
                    await RecycleUnboundFileAsync(file, websiteId);
                }
                else
                {
                    foreach (var binding in bindings)
                    {
                        var result = await RecycleBoundFilesAsync(new FileDeleteDto
                        {
                            Sid = binding.Sid,
                            Type = binding.type,
                            Fid = new List<long> { file.Id }
                        });
                        if (!result.Success)
                            throw new InvalidOperationException(result.Error ?? "檔案移至資源回收桶失敗");
                        if (IsMenuFileType(binding.type))
                        {
                            await websiteCacheStateAppService.TouchByWebsiteIdAsync(
                                websiteId,
                                WebsiteCacheKeys.Menu);
                        }
                    }
                }
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            await loginUserData.SetLogs(key.ToString(), JsonConvert.SerializeObject(response));
            return response;
        }
        public async Task<ResponseMessageDto> deleteFileById(FileDeleteDto dto)
        {
            var response = await RecycleBoundFilesAsync(dto);
            await loginUserData.SetLogs(
                dto.Fid == null ? dto.Sid.ToString() : string.Join(",", dto.Fid),
                JsonConvert.SerializeObject(response));
            if (response.Success && IsMenuFileType(dto.Type))
            {
                await websiteCacheStateAppService.TouchByWebsiteIdAsync(
                    await loginUserData.GetWebsiteId(),
                    WebsiteCacheKeys.Menu);
            }
            return response;
        }

        private async Task<ResponseMessageDto> RecycleBoundFilesAsync(FileDeleteDto dto)
        {
            var response = new ResponseMessageDto();
            var referenceScanner = fileReferenceScanner;
            if (referenceScanner == null)
            {
                response.Success = false;
                response.Error = "目前執行環境未啟用檔案引用掃描與回收權限";
                return response;
            }
            var movedFiles = new List<FileRecycleMove>();
            try
            {
                var websiteId = await loginUserData.GetWebsiteId();
                var orgName = await loginUserData.GetWebsiteOrgName();
                var userId = await loginUserData.GetUserId();
                if (IsWebsiteOwnedFileType(dto.Type) && dto.Sid != websiteId)
                    throw new UnauthorizedAccessException("不可刪除其他網站的檔案");

                var bindingsQuery = db.FileBinds
                    .Where(item => item.Sid == dto.Sid && !item.IsDeleted);
                if (dto.Fid != null && dto.Fid.Count > 0)
                {
                    bindingsQuery = bindingsQuery.Where(item => item.type == dto.Type
                        && item.FK_FileUploadId.HasValue
                        && dto.Fid.Contains(item.FK_FileUploadId.Value));
                }
                else
                {
                    var relatedTypes = GetRelatedFileBindTypes(dto.Type);
                    bindingsQuery = bindingsQuery.Where(item => relatedTypes.Contains(item.type));
                }

                var bindings = await bindingsQuery.ToListAsync();
                if (bindings.Count == 0)
                {
                    response.Success = true;
                    response.Error = "找不到需要移除的檔案關聯";
                    return response;
                }

                var fileIds = bindings
                    .Where(item => item.FK_FileUploadId.HasValue)
                    .Select(item => item.FK_FileUploadId!.Value)
                    .Distinct()
                    .ToList();
                var files = await db.FileUploads
                    .Where(item => item.FK_WebsiteId == websiteId
                        && fileIds.Contains(item.Id))
                    .ToListAsync();
                if (files.Count != fileIds.Count)
                    throw new UnauthorizedAccessException("檔案不屬於目前網站或已不存在");

                var now = DateTime.Now;
                await UpsertRecycleBindingsAsync(bindings, websiteId, now, userId);
                await UpsertRecycleEntriesAsync(
                    files,
                    websiteId,
                    now,
                    userId,
                    "由編輯頁移除關聯");
                foreach (var binding in bindings)
                {
                    binding.IsDeleted = true;
                    binding.DeletionTime = now;
                    binding.DeleterUserId = userId;
                }
                foreach (var slot in bindings.Select(item => new { item.type, item.Sid }).Distinct())
                    await ClearBoundFileSlotAsync(slot.type, slot.Sid, websiteId);

                // 先儲存解除關聯，引用掃描才能依最新狀態判斷是否可隔離實體檔案。
                await db.SaveChangesAsync();
                var referencedIds = await referenceScanner.GetReferencedFileIdsAsync(websiteId);
                var familyGraph = await GetRecycleFamilyGraphAsync(websiteId);
                var quarantineIds = new HashSet<long>();
                foreach (var fileId in fileIds)
                {
                    var familyIds = ExpandRecycleFamily(fileId, familyGraph);
                    if (!familyIds.Any(referencedIds.Contains))
                        quarantineIds.UnionWith(familyIds);
                }

                if (quarantineIds.Count > 0)
                {
                    var quarantineFiles = await db.FileUploads
                        .Where(item => item.FK_WebsiteId == websiteId
                            && quarantineIds.Contains(item.Id))
                        .ToListAsync();
                    movedFiles.AddRange(FileRecycleStorage.MoveToRecycleBin(
                        uploadPathResolver,
                        orgName,
                        quarantineFiles));
                    foreach (var file in quarantineFiles)
                    {
                        file.IsDeleted = true;
                        file.DeletionTime = now;
                        file.DeleterUserId = userId;
                    }
                    await UpsertRecycleEntriesAsync(
                        quarantineFiles,
                        websiteId,
                        now,
                        userId,
                        "由編輯頁移除最後一個引用");
                }

                await db.SaveChangesAsync();
                response.Success = true;
            }
            catch (Exception ex)
            {
                FileRecycleStorage.RestoreMovedFiles(movedFiles);
                response.Success = false;
                response.Error = ex.Message;
            }
            return response;
        }

        private async Task RecycleUnboundFileAsync(FileUpload file, long websiteId)
        {
            var orgName = await loginUserData.GetWebsiteOrgName();
            var userId = await loginUserData.GetUserId();
            var now = DateTime.Now;
            var familyGraph = await GetRecycleFamilyGraphAsync(websiteId);
            var familyIds = ExpandRecycleFamily(file.Id, familyGraph);
            var files = await db.FileUploads
                .Where(item => item.FK_WebsiteId == websiteId
                    && familyIds.Contains(item.Id))
                .ToListAsync();
            var movedFiles = FileRecycleStorage.MoveToRecycleBin(
                uploadPathResolver,
                orgName,
                files);
            try
            {
                foreach (var item in files)
                {
                    item.IsDeleted = true;
                    item.DeletionTime = now;
                    item.DeleterUserId = userId;
                }
                await UpsertRecycleEntriesAsync(
                    files,
                    websiteId,
                    now,
                    userId,
                    "由編輯頁移除未綁定檔案");
                await db.SaveChangesAsync();
            }
            catch
            {
                FileRecycleStorage.RestoreMovedFiles(movedFiles);
                throw;
            }
        }

        private async Task UpsertRecycleBindingsAsync(
            IReadOnlyCollection<FileBind> bindings,
            long websiteId,
            DateTime now,
            long userId)
        {
            var bindingGuids = bindings.Select(item => item.Guid).ToHashSet();
            var entries = await db.FileRecycleBinBindings.IgnoreQueryFilters()
                .Where(item => item.FK_WebsiteId == websiteId
                    && bindingGuids.Contains(item.FK_FileBindGuid))
                .ToListAsync();
            foreach (var binding in bindings.Where(item => item.FK_FileUploadId.HasValue))
            {
                var entry = entries.FirstOrDefault(item => item.FK_FileBindGuid == binding.Guid);
                if (entry == null)
                {
                    db.FileRecycleBinBindings.Add(new FileRecycleBinBinding
                    {
                        FK_WebsiteId = websiteId,
                        FK_FileUploadId = binding.FK_FileUploadId!.Value,
                        FK_FileBindGuid = binding.Guid,
                        CreatorUserId = userId,
                        CreationTime = now
                    });
                    continue;
                }
                entry.IsDeleted = false;
                entry.DeletionTime = null;
                entry.DeleterUserId = null;
                entry.FK_FileUploadId = binding.FK_FileUploadId!.Value;
                entry.LastModificationTime = now;
                entry.LastModifierUserId = userId;
            }
        }

        private async Task UpsertRecycleEntriesAsync(
            IReadOnlyCollection<FileUpload> files,
            long websiteId,
            DateTime now,
            long userId,
            string reason)
        {
            var fileIds = files.Select(item => item.Id).ToHashSet();
            var entries = await db.FileRecycleBinItems.IgnoreQueryFilters()
                .Where(item => item.FK_WebsiteId == websiteId
                    && fileIds.Contains(item.FK_FileUploadId))
                .ToListAsync();
            foreach (var file in files)
            {
                var entry = entries.FirstOrDefault(item => item.FK_FileUploadId == file.Id);
                if (entry == null)
                {
                    db.FileRecycleBinItems.Add(new FileRecycleBinItem
                    {
                        FK_WebsiteId = websiteId,
                        FK_FileUploadId = file.Id,
                        RecycledTime = now,
                        OriginalPath = file.DownloadFileName ?? string.Empty,
                        Reason = reason,
                        CreatorUserId = userId,
                        CreationTime = now
                    });
                    continue;
                }
                entry.IsDeleted = false;
                entry.DeletionTime = null;
                entry.DeleterUserId = null;
                entry.RecycledTime = now;
                entry.OriginalPath = file.DownloadFileName ?? entry.OriginalPath;
                entry.Reason = reason;
                entry.LastModificationTime = now;
                entry.LastModifierUserId = userId;
            }
        }

        private async Task<Dictionary<long, HashSet<long>>> GetRecycleFamilyGraphAsync(
            long websiteId)
        {
            var uploads = await db.FileUploads.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId)
                .Select(item => new { item.Id, item.GuidKey })
                .ToListAsync();
            // 外站匯入的 GuidKey 是依來源網址算出的，重新匯入會留下同 key 的多筆，不能假設唯一。
            var uploadsByGuid = uploads
                .GroupBy(item => item.GuidKey)
                .ToDictionary(group => group.Key, group => group.Select(item => item.Id).ToList());
            var uploadIds = uploads.Select(item => item.Id).ToHashSet();
            var relations = await db.FileBindMores.IgnoreQueryFilters().AsNoTracking()
                .Where(item => !item.IsDeleted && item.FK_FileUploadId.HasValue)
                .Select(item => new { item.FK_FileBindGuid, FileId = item.FK_FileUploadId!.Value })
                .ToListAsync();
            var graph = new Dictionary<long, HashSet<long>>();
            foreach (var relation in relations)
            {
                if (!uploadsByGuid.TryGetValue(relation.FK_FileBindGuid, out var parentIds)
                    || !uploadIds.Contains(relation.FileId))
                    continue;
                foreach (var parentId in parentIds)
                {
                    AddRecycleFamilyEdge(graph, parentId, relation.FileId);
                    AddRecycleFamilyEdge(graph, relation.FileId, parentId);
                }
            }
            return graph;
        }

        private static HashSet<long> ExpandRecycleFamily(
            long rootId,
            Dictionary<long, HashSet<long>> graph)
        {
            var result = new HashSet<long> { rootId };
            var pending = new Queue<long>();
            pending.Enqueue(rootId);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                if (!graph.TryGetValue(current, out var related))
                    continue;
                foreach (var id in related)
                {
                    if (result.Add(id))
                        pending.Enqueue(id);
                }
            }
            return result;
        }

        private static void AddRecycleFamilyEdge(
            Dictionary<long, HashSet<long>> graph,
            long source,
            long target)
        {
            if (!graph.TryGetValue(source, out var related))
            {
                related = new HashSet<long>();
                graph[source] = related;
            }
            related.Add(target);
        }

        private async Task ClearBoundFileSlotAsync(int type, long sid, long websiteId)
        {
            switch (type)
            {
                case (int)FileBindTypeEnum.網站圖示:
                    var websiteIcon = await db.Websites
                        .FirstOrDefaultAsync(item => item.Id == sid && item.Id == websiteId);
                    if (websiteIcon != null) websiteIcon.Icon = null;
                    break;
                case (int)FileBindTypeEnum.網站Logo:
                    var websiteLogo = await db.Websites
                        .FirstOrDefaultAsync(item => item.Id == sid && item.Id == websiteId);
                    if (websiteLogo != null) websiteLogo.Logo = null;
                    break;
                case (int)FileBindTypeEnum.選單圖:
                    var menuImage = await db.WebMenus.FirstOrDefaultAsync(item =>
                        item.Id == sid && !item.IsDeleted && item.FK_WebsiteId == websiteId);
                    if (menuImage != null) menuImage.ImgId = null;
                    break;
                case (int)FileBindTypeEnum.選單覆蓋:
                    var menuOverImage = await db.WebMenus.FirstOrDefaultAsync(item =>
                        item.Id == sid && !item.IsDeleted && item.FK_WebsiteId == websiteId);
                    if (menuOverImage != null) menuOverImage.OverImgId = null;
                    break;
                case (int)FileBindTypeEnum.選單Icon:
                    var menuIcon = await db.WebMenus.FirstOrDefaultAsync(item =>
                        item.Id == sid && !item.IsDeleted && item.FK_WebsiteId == websiteId);
                    if (menuIcon != null) menuIcon.icon = "empty";
                    break;
                case (int)FileBindTypeEnum.右側浮動廣告:
                case (int)FileBindTypeEnum.進入廣告:
                    var html = await db.Html_Contents.FirstOrDefaultAsync(item =>
                        item.Id == sid && !item.IsDeleted && item.FK_WebsiteId == websiteId);
                    if (html != null) html.Img = null;
                    break;
            }
        }

        private static int[] GetRelatedFileBindTypes(int type)
        {
            if (type == (int)FileBindTypeEnum.產品)
            {
                return new[]
                {
                    (int)FileBindTypeEnum.產品,
                    (int)FileBindTypeEnum.產品檔案
                };
            }
            if (type == (int)FileBindTypeEnum.文章管理)
            {
                return new[]
                {
                    (int)FileBindTypeEnum.文章管理,
                    (int)FileBindTypeEnum.文章檔案
                };
            }
            return new[] { type };
        }
        public async Task<ResponseMessageDto> insertNotFondFile(InsertNotFoundFileDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto { Success = true };
            if (string.IsNullOrWhiteSpace(dto?.Url))
                return response;

            // 站台一律由伺服器決定，不採用前端傳入的 FK_WebsiteID，避免寫到別站
            long websiteId = await loginUserData.GetCommonWebsiteId();
            if (websiteId == 0)
                return response;

            bool haveUri = await db.NotFoundImage.AnyAsync(e => e.FK_WebsiteId == websiteId && e.Url == dto.Url);
            if (haveUri)
                return response;

            var entity = new NotFoundImage
            {
                FK_WebsiteId = websiteId,
                Url = dto.Url,
                From = dto.From ?? ""
            };
            db.NotFoundImage.Add(entity);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
            {
                // 其他裝置同時回報同一張圖，被唯一索引擋下，視為已記錄
                db.Entry(entity).State = EntityState.Detached;
            }
            return response;
        }
        // 後台指定的預設圖片（Prod.CoverFileUploadId）仍有效才回傳：
        // 必須是該商品的商品圖，或該商品未刪除規格的規格圖，且是單張圖片（不含 360、影片）
        public async Task<Dictionary<long, long>> GetValidCoverUploadIdMapAsync(List<long> prodIds, long websiteId)
        {
            var ids = prodIds?.Where(id => id > 0).Distinct().ToList() ?? new List<long>();
            if (ids.Count == 0) return new Dictionary<long, long>();

            var coverRows = await db.Prods.AsNoTracking()
                .Where(p => ids.Contains(p.Id)
                    && p.FK_WebsiteId == websiteId
                    && !p.IsDeleted
                    && p.CoverFileUploadId != null)
                .Select(p => new { ProdId = p.Id, UploadId = p.CoverFileUploadId!.Value })
                .ToListAsync();
            if (coverRows.Count == 0) return new Dictionary<long, long>();

            var validPairs = await QueryProductImageBindingsAsync(
                coverRows.Select(x => x.ProdId).ToList(),
                coverRows.Select(x => x.UploadId).Distinct().ToList(),
                websiteId);

            return coverRows
                .Where(x => validPairs.Contains((x.ProdId, x.UploadId)))
                .ToDictionary(x => x.ProdId, x => x.UploadId);
        }

        public async Task<bool> IsProductCoverCandidateAsync(long prodId, long uploadId, long websiteId)
        {
            if (prodId <= 0 || uploadId <= 0) return false;

            var validPairs = await QueryProductImageBindingsAsync(
                new List<long> { prodId },
                new List<long> { uploadId },
                websiteId);
            return validPairs.Contains((prodId, uploadId));
        }

        // 商品要顯示的圖（後台列表、行銷活動、前台目錄卡片共用）：
        // 後台指定的預設圖片 → 第一張商品圖 → 第一張規格圖；回傳 商品Id → FileUpload.Id
        public async Task<Dictionary<long, long>> GetProductDisplayUploadIdMapAsync(List<long> prodIds, long websiteId)
        {
            var ids = prodIds?.Where(id => id > 0).Distinct().ToList() ?? new List<long>();
            if (ids.Count == 0) return new Dictionary<long, long>();

            var result = await GetValidCoverUploadIdMapAsync(ids, websiteId);

            // 把「網站邊界」綁死在查詢裡，避免跨站撈圖
            var siteProdIds =
                from p in db.Prods
                where p.FK_WebsiteId == websiteId
                   && !p.IsDeleted
                   && ids.Contains(p.Id)
                select p.Id;

            var missingProdIds = ids.Where(id => !result.ContainsKey(id)).ToList();
            if (missingProdIds.Count > 0)
            {
                var imageBinds = await (
                    from fb in db.FileBinds.AsNoTracking()
                    join f in db.FileUploads.AsNoTracking() on fb.FK_FileUploadId equals f.Id
                    join pid in siteProdIds on fb.Sid equals pid
                    where fb.type == (int)FileBindTypeEnum.產品
                       && missingProdIds.Contains(fb.Sid)
                       && !fb.IsDeleted
                       && fb.num == 1
                       && !f.IsDeleted
                       && f.FK_WebsiteId == websiteId
                       && f.ContentType != null
                       && f.ContentType.StartsWith("image/")
                    select new
                    {
                        ProdId = fb.Sid,
                        UploadId = f.Id,
                        SerNo = fb.SerNo,
                        CreationTime = fb.CreationTime,
                        BindId = fb.Id
                    }
                ).ToListAsync();

                foreach (var g in imageBinds.GroupBy(x => x.ProdId))
                {
                    result[g.Key] = g
                        .OrderBy(x => x.SerNo)
                        .ThenBy(x => x.CreationTime)
                        .ThenBy(x => x.BindId)
                        .First()
                        .UploadId;
                }
            }

            missingProdIds = ids.Where(id => !result.ContainsKey(id)).ToList();
            if (missingProdIds.Count > 0)
            {
                var specImageBinds = await (
                    from s in db.Prod_Stocks.AsNoTracking()
                    join pid in siteProdIds on s.FK_Pid equals pid
                    join fb in db.FileBinds.AsNoTracking() on s.Id equals fb.Sid
                    join f in db.FileUploads.AsNoTracking() on fb.FK_FileUploadId equals f.Id
                    where !s.IsDeleted
                       && missingProdIds.Contains(s.FK_Pid)
                       && fb.type == (int)FileBindTypeEnum.產品規格圖
                       && !fb.IsDeleted
                       && fb.num == 1
                       && !f.IsDeleted
                       && f.FK_WebsiteId == websiteId
                       && f.ContentType != null
                       && f.ContentType.StartsWith("image/")
                    select new
                    {
                        ProdId = s.FK_Pid,
                        UploadId = f.Id,
                        StockSerNo = s.Ser_No,
                        SerNo = fb.SerNo,
                        CreationTime = fb.CreationTime,
                        BindId = fb.Id
                    }
                ).ToListAsync();

                foreach (var g in specImageBinds.GroupBy(x => x.ProdId))
                {
                    result[g.Key] = g
                        .OrderBy(x => x.StockSerNo)
                        .ThenBy(x => x.SerNo)
                        .ThenBy(x => x.CreationTime)
                        .ThenBy(x => x.BindId)
                        .First()
                        .UploadId;
                }
            }

            return result;
        }

        public async Task<Dictionary<long, string>> GetProductDisplayImageMapAsync(List<long> prodIds, long websiteId, int size)
        {
            var uploadIdByProd = await GetProductDisplayUploadIdMapAsync(prodIds, websiteId);
            if (uploadIdByProd.Count == 0) return new Dictionary<long, string>();

            var linkByUploadId = await GetImgFileMapByIdAsync(uploadIdByProd.Values.Distinct().ToList(), size);
            var output = new Dictionary<long, string>();
            foreach (var (prodId, uploadId) in uploadIdByProd)
            {
                if (linkByUploadId.TryGetValue(uploadId, out var link) && !string.IsNullOrWhiteSpace(link))
                    output[prodId] = link;
            }
            return output;
        }

        private async Task<HashSet<(long ProdId, long UploadId)>> QueryProductImageBindingsAsync(
            List<long> prodIds, List<long> uploadIds, long websiteId)
        {
            var prodBinds = await (
                from fb in db.FileBinds.AsNoTracking()
                join f in db.FileUploads.AsNoTracking() on fb.FK_FileUploadId equals f.Id
                join p in db.Prods.AsNoTracking() on fb.Sid equals p.Id
                where fb.type == (int)FileBindTypeEnum.產品
                   && prodIds.Contains(p.Id)
                   && uploadIds.Contains(f.Id)
                   && p.FK_WebsiteId == websiteId
                   && !p.IsDeleted
                   && !fb.IsDeleted
                   && fb.num == 1
                   && !f.IsDeleted
                   && f.FK_WebsiteId == websiteId
                   && f.ContentType != null
                   && f.ContentType.StartsWith("image/")
                select new { ProdId = p.Id, UploadId = f.Id }
            ).ToListAsync();

            var specBinds = await (
                from fb in db.FileBinds.AsNoTracking()
                join f in db.FileUploads.AsNoTracking() on fb.FK_FileUploadId equals f.Id
                join s in db.Prod_Stocks.AsNoTracking() on fb.Sid equals s.Id
                join p in db.Prods.AsNoTracking() on s.FK_Pid equals p.Id
                where fb.type == (int)FileBindTypeEnum.產品規格圖
                   && prodIds.Contains(p.Id)
                   && uploadIds.Contains(f.Id)
                   && p.FK_WebsiteId == websiteId
                   && !p.IsDeleted
                   && !s.IsDeleted
                   && !fb.IsDeleted
                   && fb.num == 1
                   && !f.IsDeleted
                   && f.FK_WebsiteId == websiteId
                   && f.ContentType != null
                   && f.ContentType.StartsWith("image/")
                select new { ProdId = p.Id, UploadId = f.Id }
            ).ToListAsync();

            return prodBinds.Concat(specBinds)
                .Select(x => (x.ProdId, x.UploadId))
                .ToHashSet();
        }

        private class ProductListCompressedImageRow
        {
            public Guid GuidKey { get; set; }
            public string? Path { get; set; }
            public long? Size { get; set; }
        }
        public async Task<Dictionary<long, string>> GetMinImageMapAsync(List<long> prodIds)
        {
            if (prodIds == null || prodIds.Count == 0)
                return new Dictionary<long, string>();

            // 後台由登入身分取得網站；Public 專案則必須由 WebConfig 取得前台網站。
            // 使用 Common 版本可同時涵蓋兩種情境，避免匿名前台取得 websiteId=0 而全部回傳 noImg。
            long webid = await loginUserData.GetCommonWebsiteId();
            string orgName = await loginUserData.GetWebsiteOrgName(webid);

            // 依「後台指定的預設圖片 → 第一張商品圖 → 第一張規格圖」挑出每個商品要顯示的圖
            var uploadIdByProd = await GetProductDisplayUploadIdMapAsync(prodIds, webid);
            var displayUploadIds = uploadIdByProd.Values.Distinct().ToList();

            var uploadMap = new Dictionary<long, (Guid GuidKey, string? OriginalPath)>();
            if (displayUploadIds.Count > 0)
            {
                var uploadRows = await db.FileUploads.AsNoTracking()
                    .Where(f => displayUploadIds.Contains(f.Id) && !f.IsDeleted && f.FK_WebsiteId == webid)
                    .Select(f => new { f.Id, f.GuidKey, f.DownloadFileName })
                    .ToListAsync();
                foreach (var row in uploadRows)
                    uploadMap[row.Id] = (row.GuidKey, row.DownloadFileName);
            }

            var firstImageMap = new Dictionary<long, (Guid GuidKey, string? OriginalPath)>();
            foreach (var (prodId, uploadId) in uploadIdByProd)
            {
                if (uploadMap.TryGetValue(uploadId, out var upload))
                    firstImageMap[prodId] = upload;
            }

            if (firstImageMap.Count == 0)
                return new Dictionary<long, string>();

            // 若有壓縮圖，列表優先使用壓縮圖；但選哪一張圖仍以上面挑出的第一張為準
            var guidKeys = firstImageMap.Values
                .Where(x => x.GuidKey != Guid.Empty)
                .Select(x => x.GuidKey)
                .Distinct()
                .ToList();

            var compressedRows = new List<ProductListCompressedImageRow>();

            if (guidKeys.Count > 0)
            {
                compressedRows = await (
                    from m in db.FileBindMores.AsNoTracking()
                    join fc in db.FileUploads.AsNoTracking() on m.FK_FileUploadId equals fc.Id
                    where !m.IsDeleted
                       && !fc.IsDeleted
                       && m.type == (int)FileBindMoreEnum.壓縮圖片
                       && guidKeys.Contains(m.FK_FileBindGuid)
                       && fc.ContentType != null
                       && fc.ContentType.StartsWith("image/")
                    select new ProductListCompressedImageRow
                    {
                        GuidKey = m.FK_FileBindGuid,
                        Path = fc.DownloadFileName,
                        Size = fc.Size
                    }
                ).ToListAsync();
            }

            var compressedMap = compressedRows
                .GroupBy(x => x.GuidKey)
                .ToDictionary(
                    g => g.Key,
                    g => g
                        .OrderBy(x => x.Size ?? long.MaxValue)
                        .Select(x => x.Path)
                        .FirstOrDefault()
                );

            return firstImageMap.ToDictionary(
                x => x.Key,
                x =>
                {
                    var (guidKey, originalPath) = x.Value;
                    var path = originalPath;

                    if (guidKey != Guid.Empty &&
                        compressedMap.TryGetValue(guidKey, out var compressedPath) &&
                        !string.IsNullOrWhiteSpace(compressedPath))
                    {
                        path = compressedPath;
                    }

                    return BuildBackendUploadPath(path, orgName, "/images/noImg.jpg");
                }
            );
        }
        private string BuildBackendUploadPath(string? path, string orgName, string fallback = "/images/noImg.jpg")
        {
            if (string.IsNullOrWhiteSpace(path)) return fallback;

            var p = path.Trim().Replace("\\", "/");

            // 絕對 URL 或 data URI 直接通過
            if (p.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return p;

            const string root = "/upload/";
            if (!p.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return p; // 非 /upload/ 開頭就不處理（例如 /images/noImg.jpg）

            // 已經含 orgName 就不重複加
            var after = p.Substring(root.Length);
            if (after.StartsWith(orgName + "/", StringComparison.OrdinalIgnoreCase))
                return p;

            return (root + orgName + "/" + after).Replace("//", "/");
        }
        private async Task<List<FileItemDto>> SaveFile(IList<IFormFile> files, string filename, string areakey, int asotype, int serno, string directory, long id, long sid, bool isVisible, bool isEncryption)
        {
            List<FileItemDto> outputs = new List<FileItemDto>();
            List<FileBind> fileBinds = new List<FileBind>();
            long userId = await loginUserData.GetUserId();
            if (files.Any())
            {
                foreach (var file in files)
                {
                    outputs.Add(await SaveFile(file, areakey, directory, false, true, id, isEncryption));
                }
                ;
            }
            else if (id != 0)
            {
                outputs.Add(await SaveFile(null, "", directory, false, true, id, isEncryption));
            }
            outputs.ForEach(e =>
            {
                if (e.Id != 0)
                {
                    FileBind fb = new FileBind
                    {
                        Guid = Guid.NewGuid(),
                        Name = string.IsNullOrWhiteSpace(filename) ? e.Name : filename,
                        type = asotype,
                        Sid = sid,
                        num = 1,
                        SerNo = serno,
                        MediaLink = "",
                        FK_FileUploadId = e.Id,
                        IsVisible = isVisible,
                        AreaKey = areakey
                    };
                    loginUserData.setOptionParameter(fb, userId);
                    fileBinds.Add(fb);
                }
            });
            db.FileBinds.AddRange(fileBinds);
            db.SaveChanges();
            return outputs;
        }
        private async Task<FileItemDto> SaveFile(IFormFile? file, string areakey, string directory, bool isTemp = false, bool convert = true, long id = 0, bool isEncryption = false)
        {
            if ((file != null && file.Length > 0) || id > 0)
            {
                string orgName = await loginUserData.GetWebsiteOrgName();
                Guid key = Guid.NewGuid();
                var rootPath = uploadPathResolver.GetRootPath(orgName);
                var directoryPath = uploadPathResolver.GetDirectoryPath(orgName, directory);

                if ((file != null && file.Length > 0))
                {
                    var originalFileName = SanitizeUploadedFileName(file.FileName);
                    var ext = GetSafeUploadExtension(file);
                    var path = $"/{directory}/{key}.{ext}";

                    if (!fileAllow.Ext.Contains(file.ContentType)) throw new Exception("Type Error");
                    if (!System.IO.Directory.Exists(directoryPath)) System.IO.Directory.CreateDirectory(directoryPath);
                    using (var stream = file.OpenReadStream())
                    {
                        string ContentType = file.ContentType;
                        long fileLength = file.Length;
                        if (convert && IsAllowedFileType(file.ContentType))
                        {
                            var fileInfo = await ConvertImageAsync(stream, directoryPath, directory, key.ToString());
                            path = fileInfo.Path;
                            ContentType = fileInfo.ContentType;
                            fileLength = fileInfo.FileLength;
                        }
                        else
                        {
                            var physicalPath = uploadPathResolver.GetPhysicalPath(orgName, path);
                            if (IsAllowedFileType(file.ContentType))
                            {
                                await using var limitedImageStream = await ResizeUploadedRasterImageAsync(stream);
                                using var fileStream = new FileStream(physicalPath, FileMode.Create);
                                if (isEncryption) await EncryptAndSaveAsync(fileStream, limitedImageStream);
                                else await limitedImageStream.CopyToAsync(fileStream);
                                fileLength = limitedImageStream.Length;
                            }
                            else
                            {
                                using var fileStream = new FileStream(physicalPath, FileMode.Create);
                                if (isEncryption) await EncryptAndSaveAsync(fileStream, stream);
                                else await stream.CopyToAsync(fileStream);
                            }
                        }
                        if (isTemp)
                        {
                            return new FileItemDto
                            {
                                Name = originalFileName,
                                Path = $@"/upload{path}".Replace("/upload/", $"/upload/{orgName}/"),
                                Guid = Guid.NewGuid()
                            };
                        }
                        else
                        {
                            try
                            {
                                FileUpload fileUpload = new FileUpload
                                {
                                    FK_WebsiteId = await loginUserData.GetWebsiteId(),
                                    FileGuid = key,
                                    GuidKey = Guid.NewGuid(),
                                    DownloadFileName = $@"/upload{path}",
                                    OriginalFileName = originalFileName,
                                    ContentType = ContentType,
                                    Size = fileLength,
                                    IsEncryption = isEncryption,
                                };

                                db.FileUploads.Add(fileUpload);
                                await loginUserData.SaveChanges(fileUpload);
                                return new FileItemDto
                                {
                                    Id = fileUpload.Id,
                                    Name = fileUpload.OriginalFileName,
                                    Path = fileUpload.DownloadFileName.Replace("/upload/", $"/upload/{orgName}/"),
                                    Guid = fileUpload.GuidKey,
                                };
                            }
                            catch (Exception e)
                            {
                                return new FileItemDto
                                {
                                    Id = 0,
                                    Name = originalFileName
                                };
                            }
                        }
                    }
                }
                else if (id != 0 && isEncryption)
                {
                    var siteId = configuration.GetValue<long>("WebConfig:SiteId");
                    var website = await db.Websites.Where(e => e.Id == siteId).FirstOrDefaultAsync();

                    var fileUpload = await db.FileUploads.Where(f => f.Id == id).FirstOrDefaultAsync();
                    if (fileUpload == null) throw new Exception("查無檔案");
                    if (fileUpload.IsEncryption) throw new Exception("原檔案已加密");

                    string[] sp = fileUpload.OriginalFileName.Split('.');
                    string ext = sp[sp.Length - 1];
                    var path = $"/{directory}/{key}.{ext}";

                    string physicalPath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                        orgName,
                        fileUpload.DownloadFileName ?? ""
                    );

                    if (!System.IO.File.Exists(physicalPath)) throw new Exception("查無檔案位置");

                    var newPhysicalPath = uploadPathResolver.GetPhysicalPath(orgName, path);

                    long filelength;
                    using (var fileStream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read))
                    using (var fileStream_temp = new FileStream(newPhysicalPath, FileMode.Create, FileAccess.Write))
                    {
                        filelength = fileStream.Length;
                        await EncryptAndSaveAsync(fileStream_temp, fileStream);
                    }

                    if (isTemp)
                    {
                        return new FileItemDto
                        {
                            Name = file.FileName,
                            Path = fileUpload.DownloadFileName,
                            Guid = Guid.NewGuid()
                        };
                    }
                    else
                    {
                        try
                        {
                            FileUpload new_fileUpload = new FileUpload
                            {
                                FK_WebsiteId = await loginUserData.GetWebsiteId(),
                                FileGuid = key,
                                GuidKey = Guid.NewGuid(),
                                DownloadFileName = $@"/upload{path}",
                                OriginalFileName = fileUpload.OriginalFileName,
                                ContentType = fileUpload.ContentType,
                                Size = filelength,
                                IsEncryption = isEncryption
                            };

                            db.FileUploads.Add(new_fileUpload);
                            await loginUserData.SaveChanges(new_fileUpload);

                            await deleteFile(fileUpload.GuidKey);

                            return new FileItemDto
                            {
                                Id = new_fileUpload.Id,
                                Name = new_fileUpload.OriginalFileName,
                                Path = new_fileUpload.DownloadFileName.Replace("/upload/", $"/upload/{orgName}/"),
                                Guid = new_fileUpload.GuidKey,
                            };
                        }
                        catch (Exception e)
                        {
                            return new FileItemDto
                            {
                                Id = 0,
                                Name = file.FileName
                            };
                        }
                    }
                }
                else throw new Exception("上傳失敗");
            }
            else throw new Exception("上傳失敗");
        }
        private async Task<List<FileItemDto>> SaveImage(IList<IFormFile> files, int asotype, int bindtype, int serno, string directory, long sid, bool convert = true)
        {
            if (files.Count() > 0)
            {
                Guid faimg_id = new Guid();
                string orgName = await loginUserData.GetWebsiteOrgName();
                var return_item = new List<FileItemDto>();
                try
                {
                    foreach (var file in files)
                    {
                        Guid key = Guid.NewGuid();
                        string ext = GetSafeUploadExtension(file);
                        var rootPath = uploadPathResolver.GetRootPath(orgName);
                        var directoryPath = uploadPathResolver.GetDirectoryPath(orgName, directory);
                        var path = asotype == (int)FileBindTypeEnum.網站圖示 ? $"/favicon.ico" : $"/{directory}/{key}.{ext}";
                        if (!fileAllow.Ext.Contains(file.ContentType)) throw new Exception();
                        if (!System.IO.Directory.Exists(directoryPath)) System.IO.Directory.CreateDirectory(directoryPath);
                        using (var stream = file.OpenReadStream())
                        {
                            string ContentType = file.ContentType;
                            long fileLength = file.Length;
                            if (convert && asotype != (int)FileBindTypeEnum.網站圖示 && asotype != (int)FileBindTypeEnum.分享圖示 && IsAllowedFileType(file.ContentType))
                            {
                                var fileInfo = await ConvertImageAsync(stream, directoryPath, directory, key.ToString());
                                path = fileInfo.Path;
                                ContentType = fileInfo.ContentType;
                                fileLength = fileInfo.FileLength;
                            }
                            else
                            {
                                var physicalPath = uploadPathResolver.GetPhysicalPath(orgName, path);
                                if (IsAllowedFileType(file.ContentType))
                                {
                                    await using var limitedImageStream = await ResizeUploadedRasterImageAsync(stream);
                                    if (asotype == (int)FileBindTypeEnum.網站圖示)
                                    {
                                        await WriteFileAtomicallyAsync(limitedImageStream, physicalPath);
                                    }
                                    else
                                    {
                                        using var fileStream = new FileStream(physicalPath, FileMode.Create);
                                        await limitedImageStream.CopyToAsync(fileStream);
                                    }
                                    fileLength = limitedImageStream.Length;
                                }
                                else if (asotype == (int)FileBindTypeEnum.網站圖示)
                                {
                                    await WriteFileAtomicallyAsync(stream, physicalPath);
                                }
                                else
                                {
                                    using var fileStream = new FileStream(physicalPath, FileMode.Create);
                                    await stream.CopyToAsync(fileStream);
                                }
                            }

                            FileUpload fileUpload = new FileUpload
                            {
                                FK_WebsiteId = await loginUserData.GetWebsiteId(),
                                FileGuid = key,
                                GuidKey = Guid.NewGuid(),
                                DownloadFileName = $@"/upload{path}",
                                OriginalFileName = SanitizeUploadedFileName(file.FileName),
                                ContentType = ContentType,
                                Size = fileLength
                            };
                            db.FileUploads.Add(fileUpload);
                            await loginUserData.SaveChanges(fileUpload);
                            if (faimg_id != Guid.Empty)
                            {
                                FileBindMore fileBindMore = new FileBindMore
                                {
                                    type = bindtype,
                                    FK_FileBindGuid = faimg_id,
                                    FK_FileUploadId = fileUpload.Id
                                };
                                db.FileBindMores.Add(fileBindMore);
                                await loginUserData.SaveChanges(fileBindMore);
                            }
                            else
                            {
                                faimg_id = fileUpload.GuidKey;
                                long userid = await loginUserData.GetUserId();
                                Core.Models.FileBind fb = new Core.Models.FileBind
                                {
                                    Guid = Guid.NewGuid(),
                                    Name = fileUpload.OriginalFileName,
                                    type = asotype,
                                    Sid = sid,
                                    num = 1,
                                    SerNo = serno,
                                    MediaLink = "",
                                    FK_FileUploadId = fileUpload.Id,
                                    CreatorUserId = userid,
                                };
                                db.FileBinds.Add(fb);
                                db.SaveChanges();
                            }
                            return_item.Add(new FileItemDto
                            {
                                Id = fileUpload.Id,
                                Name = fileUpload.OriginalFileName,
                                Path = fileUpload.DownloadFileName,
                                Guid = fileUpload.GuidKey,
                            });
                        }
                    }
                    return return_item;
                }
                catch (Exception ex)
                {
                    throw new Exception(ex.ToString());
                }
            }
            else throw new Exception("上傳失敗");
        }

        private static async Task WriteFileAtomicallyAsync(Stream source, string targetPath)
        {
            var directory = Path.GetDirectoryName(targetPath)
                ?? throw new Exception("無法取得網站圖示目錄");
            System.IO.Directory.CreateDirectory(directory);

            var fileLock = AtomicFileLocks.GetOrAdd(targetPath, _ => new SemaphoreSlim(1, 1));
            await fileLock.WaitAsync();
            var tempPath = Path.Combine(directory, $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");
            var backupPath = Path.Combine(directory, $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.bak");

            try
            {
                await using (var fileStream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await source.CopyToAsync(fileStream);
                    await fileStream.FlushAsync();
                }

                if (!File.Exists(tempPath) || new FileInfo(tempPath).Length == 0)
                    throw new InvalidDataException("網站圖示寫入失敗或檔案內容為空");

                if (File.Exists(targetPath))
                {
                    File.Replace(tempPath, targetPath, backupPath, true);
                    try
                    {
                        if (File.Exists(backupPath)) File.Delete(backupPath);
                    }
                    catch
                    {
                        // 備份清除失敗不影響已完成的原子替換，保留給後續維運清理。
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch
                {
                    // 暫存檔清理不應覆蓋真正的上傳結果或原始例外。
                }
                fileLock.Release();
            }
        }

        private static async Task<MemoryStream> ResizeUploadedRasterImageAsync(Stream input)
        {
            var buffered = new MemoryStream();
            await input.CopyToAsync(buffered);
            buffered.Position = 0;

            if (AnimatedRasterImage.IsAnimated(buffered))
            {
                try
                {
                    using var animation = await AnimatedRasterImage.ReadAsync(buffered);
                    var result = await animation.EncodeAsync(UploadedRasterImageMaxEdge, false);
                    return new MemoryStream(result.Bytes);
                }
                finally { buffered.Dispose(); }
            }

            using var image = new MagickImage(buffered);
            if (!ResizeImageToMaxEdge(image, UploadedRasterImageMaxEdge))
            {
                buffered.Position = 0;
                return buffered;
            }

            var resized = new MemoryStream();
            await image.WriteAsync(resized);
            resized.Position = 0;
            buffered.Dispose();
            return resized;
        }

        private bool IsAllowedFileType(string contentType)
        {
            string[] allowedTypes = {
                "image/jpeg",
                "image/jpg",
                "image/pjpeg",
                "image/png",
                "image/gif",
                "image/webp",
                "image/avif",
                "image/bmp",
                "image/heic",
                "image/heif"
            };
            return Array.Exists(allowedTypes, type => type == contentType);
        }
        private async Task<ImageConversionResultDto> ConvertImageAsync(Stream inputStream, string directoryPath, string baseUrlPath, string key)
        {
            // 複製到MemoryStream確保可重複使用
            using var memoryStream = new MemoryStream();
            await inputStream.CopyToAsync(memoryStream);
            var originalSize = memoryStream.Length;

            memoryStream.Position = 0;
            if (AnimatedRasterImage.IsAnimated(memoryStream))
            {
                using var animation = await AnimatedRasterImage.ReadAsync(memoryStream);
                var result = await animation.EncodeAsync(UploadedRasterImageMaxEdge, true);
                var animationPath = Path.Combine(directoryPath, key + result.Extension);
                await File.WriteAllBytesAsync(animationPath, result.Bytes);
                return new ImageConversionResultDto
                {
                    Path = $"/{baseUrlPath}/{key}{result.Extension}",
                    ContentType = result.ContentType,
                    FileLength = result.Bytes.LongLength
                };
            }
            using var original = new MagickImage(memoryStream);
            var originalFormat = original.Format;
            var wasResized = ResizeImageToMaxEdge(original, UploadedRasterImageMaxEdge);
            var extension = GetExtension(originalFormat);
            var contentType = GetMimeType(originalFormat);
            var fallbackPath = Path.Combine(directoryPath, $"{key}{extension}");

            // 若為 AVIF，直接儲存
            if (originalFormat == MagickFormat.Avif)
            {
                var avifPath = Path.Combine(directoryPath, $"{key}.avif");
                await original.WriteAsync(avifPath);
                return new ImageConversionResultDto
                {
                    Path = $"/{baseUrlPath}/{key}.avif",
                    ContentType = "image/avif",
                    FileLength = new FileInfo(avifPath).Length
                };
            }

            // 若檔案小於40KB，直接存原始
            if (!wasResized && originalSize < 40 * 1024)
            {
                memoryStream.Position = 0;
                using (var fs = File.Create(fallbackPath))
                {
                    await memoryStream.CopyToAsync(fs);
                }

                return new ImageConversionResultDto
                {
                    Path = $"/{baseUrlPath}/{key}{extension}",
                    ContentType = contentType,
                    FileLength = originalSize
                };
            }

            // 嘗試轉 AVIF
            var avifPathTry = Path.Combine(directoryPath, $"{key}.avif");
            original.Format = MagickFormat.Avif;

            if (originalSize < 250 * 1024)
                original.Quality = 88;
            else if (originalSize < 500 * 1024)
                original.Quality = 80;
            else
                original.Quality = 73;

            original.Settings.SetDefines(new ImageMagick.Formats.HeicWriteDefines
            {
                Chroma = ImageMagick.Formats.HeicChroma.Chroma444,
                Speed = 6
            });

            await original.WriteAsync(avifPathTry);

            var avifSize = new FileInfo(avifPathTry).Length;

            if (avifSize < originalSize)
            {
                return new ImageConversionResultDto
                {
                    Path = $"/{baseUrlPath}/{key}.avif",
                    ContentType = "image/avif",
                    FileLength = avifSize
                };
            }

            // AVIF未壓縮成功，刪除
            File.Delete(avifPathTry);

            if (wasResized)
            {
                // AVIF 沒有比原始上傳檔小時，仍需保存已套用解析度上限的版本，
                // 不能退回未縮小的原始位元組。
                original.Format = originalFormat;
                await original.WriteAsync(fallbackPath);
                return new ImageConversionResultDto
                {
                    Path = $"/{baseUrlPath}/{key}{extension}",
                    ContentType = contentType,
                    FileLength = new FileInfo(fallbackPath).Length
                };
            }

            // 儲存原始格式
            memoryStream.Position = 0;
            using (var fs = File.Create(fallbackPath))
            {
                await memoryStream.CopyToAsync(fs);
            }

            return new ImageConversionResultDto
            {
                Path = $"/{baseUrlPath}/{key}{extension}",
                ContentType = contentType,
                FileLength = originalSize
            };
        }
        private string GetExtension(MagickFormat format)
        {
            return format switch
            {
                MagickFormat.Jpeg => ".jpg",
                MagickFormat.Png => ".png",
                MagickFormat.WebP => ".webp",
                MagickFormat.Gif => ".gif",
                MagickFormat.Bmp => ".bmp",
                MagickFormat.Avif => ".avif",
                MagickFormat.Heic => ".heic",
                MagickFormat.Heif => ".heif",
                _ => ".img"
            };
        }
        private string GetMimeType(MagickFormat format)
        {
            return format switch
            {
                MagickFormat.Jpeg => "image/jpeg",
                MagickFormat.Png => "image/png",
                MagickFormat.WebP => "image/webp",
                MagickFormat.Gif => "image/gif",
                MagickFormat.Bmp => "image/bmp",
                MagickFormat.Avif => "image/avif",
                MagickFormat.Heic => "image/heic",
                MagickFormat.Heif => "image/heif",
                _ => "application/octet-stream"
            };
        }
        private async Task<ResponseMessageDto> EncryptAndSaveAsync(FileStream fileStream, Stream stream)
        {
            var response = new ResponseMessageDto();

            try
            {
                byte[] fileKey = RandomNumberGenerator.GetBytes(32);
                byte[] nonce = RandomNumberGenerator.GetBytes(12);

                const int TagSize = 16;
                using var aes = new AesGcm(fileKey, TagSize);

                using var ms = new MemoryStream();
                await stream.CopyToAsync(ms);
                byte[] plaintext = ms.ToArray();
                byte[] ciphertext = new byte[plaintext.Length];

                byte[] tag = new byte[16];
                aes.Encrypt(nonce, plaintext, ciphertext, tag);

                // 加密資料存入Header
                // 1. magic = 識別碼 判斷是否為加密檔(File ENCryption)以及其版本(1)
                // 2. 加密的版本
                // 3. nonce
                // 4. tag
                // 5. fileKey的長度
                // 6. fileKey

                byte[] magic = System.Text.Encoding.ASCII.GetBytes("FENC1");
                await fileStream.WriteAsync(magic);
                await fileStream.WriteAsync(new byte[] { 1 });
                await fileStream.WriteAsync(nonce);
                await fileStream.WriteAsync(tag);
                byte[] encryptedFileKey = ProtectedFileKey(fileKey);
                byte[] keyLengthBytes = BitConverter.GetBytes(encryptedFileKey.Length);
                await fileStream.WriteAsync(keyLengthBytes);
                await fileStream.WriteAsync(encryptedFileKey);

                await fileStream.WriteAsync(ciphertext);

                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }
            return response;
        }
        private byte[] ProtectedFileKey(byte[] fileKey)
        {
            using var aes = Aes.Create();

            var MasterKey = configuration.GetValue<string>("Security:FILE_MASTER_KEY");
            if (string.IsNullOrEmpty(MasterKey)) throw new Exception("FILE_MASTER_KEY 未設定");

            byte[] masterKey = Convert.FromBase64String(MasterKey);
            if (masterKey.Length != 32) throw new Exception("FILE_MASTER_KEY 長度錯誤，必須是 32 bytes");

            aes.Key = masterKey;
            aes.GenerateIV();

            using var encryptor = aes.CreateEncryptor();
            var cipher = encryptor.TransformFinalBlock(fileKey, 0, fileKey.Length);

            return aes.IV.Concat(cipher).ToArray();
        }
        public async Task<DownloadPayload> DecryptFile(long fid)
        {
            var response = new DownloadPayload();
            var siteId = configuration.GetValue<long>("WebConfig:SiteId");

            var isFront = siteId != 0;

            try
            {
                var isLogin = false;
                if (isFront) isLogin = (await tokenAppService.CheckToken(null)).IsLogin;
                else
                {
                    siteId = await loginUserData.GetWebsiteId();
                    isLogin = loginUserData.IsLoggedIn();
                }

                var website = await db.Websites.Where(e => e.Id == siteId).FirstOrDefaultAsync();

                if (!isLogin) throw new Exception("加密檔需登入後才可進行預覽或下載");

                var fileUpload = await db.FileUploads
                    .Where(f => f.Id == fid)
                    .Where(f => f.FK_WebsiteId == siteId)
                    .Where(f => !f.IsDeleted)
                    .FirstOrDefaultAsync();
                if (fileUpload == null) throw new Exception("查無檔案");
                response.ContentType = fileUpload.ContentType;
                response.FileName = fileUpload.OriginalFileName;

                if (website == null || string.IsNullOrWhiteSpace(website.OrgName))
                    throw new Exception("查無網站 OrgName");

                string physicalPath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                    website.OrgName,
                    fileUpload.DownloadFileName ?? ""
                );

                if (!System.IO.File.Exists(physicalPath)) throw new Exception("查無檔案位置");

                if (!fileUpload.IsEncryption)
                {
                    response.IsEncryptedFile = false;
                    var fs = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    response.PhysicalPath = physicalPath;
                }
                else
                {
                    response.IsEncryptedFile = true;
                    using var fileStream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read);

                    byte[] magic = new byte[5];
                    fileStream.Read(magic, 0, 5);
                    string magicString = Encoding.UTF8.GetString(magic);

                    if (magicString != "FENC1") throw new Exception("檔案格式不正確");

                    int version = fileStream.ReadByte();

                    byte[] nonce = new byte[12];
                    fileStream.Read(nonce, 0, 12);

                    byte[] tag = new byte[16];
                    fileStream.Read(tag, 0, 16);

                    byte[] keyLengthBytes = new byte[4];
                    fileStream.Read(keyLengthBytes, 0, 4);

                    int keyLength = BitConverter.ToInt32(keyLengthBytes, 0);

                    byte[] encryptedFileKey = new byte[keyLength];
                    fileStream.Read(encryptedFileKey, 0, keyLength);

                    long cipherLength = fileStream.Length - fileStream.Position;
                    byte[] ciphertext = new byte[cipherLength];
                    fileStream.Read(ciphertext, 0, (int)cipherLength);

                    byte[] fileKey = UnprotectFileKey(encryptedFileKey);
                    byte[] plaintext = new byte[ciphertext.Length];
                    using var aes = new AesGcm(fileKey, tagSizeInBytes: 16);
                    aes.Decrypt(nonce, ciphertext, tag, plaintext);

                    response.Bytes = plaintext;
                }
            }
            catch (Exception ex)
            {
                response.Success = false;
                response.ErrorMessage = ex.Message;
            }
            return response;
        }
        private byte[] UnprotectFileKey(byte[] encrypted)
        {
            using var aes = Aes.Create();

            var MasterKey = configuration.GetValue<string>("Security:FILE_MASTER_KEY");
            if (string.IsNullOrEmpty(MasterKey)) throw new Exception("FILE_MASTER_KEY 未設定");

            byte[] masterKey = Convert.FromBase64String(MasterKey);
            if (masterKey.Length != 32) throw new Exception("FILE_MASTER_KEY 長度錯誤，必須是 32 bytes");

            aes.Key = masterKey;

            byte[] iv = encrypted[..16];
            byte[] cipher = encrypted[16..];
            aes.IV = iv;
            using var decryptor = aes.CreateDecryptor();
            return decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
        }
    }
}
