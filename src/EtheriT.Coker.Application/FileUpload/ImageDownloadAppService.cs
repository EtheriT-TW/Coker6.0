using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Dto.Files;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;

namespace EtheriT.Coker.Application
{
    /// <summary>
    /// 前台「下載圖片」：jpg/png/gif 與動畫 AVIF/WebP 直接給；其他圖片轉成 JPG（有透明度轉 PNG）。
    /// 轉好的檔案放該站 upload 目錄下的 temp/ImageDownloadCache（temp 會被未追蹤檔案登記略過，不會寫進 FileUploads），
    /// 命中時更新修改時間，由前台 ImageDownloadCacheCleaner 清掉久未下載的檔案。
    /// </summary>
    public class ImageDownloadAppService : IImageDownloadAppService
    {
        public const string CacheFolderName = "ImageDownloadCache";
        private const string UploadTempFolderName = "temp";
        private const int JpegQuality = 90;
        private const int MaxConcurrentConversions = 2;

        private static readonly SemaphoreSlim ConversionGate = new(MaxConcurrentConversions, MaxConcurrentConversions);
        private static readonly HashSet<string> PassThroughExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif" };
        private static readonly HashSet<string> ConvertExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".avif", ".webp", ".heic", ".heif", ".bmp" };

        private readonly CokerDbContext db;
        private readonly IUploadPathResolver uploadPathResolver;
        private readonly IConfiguration configuration;
        private readonly ILogger<ImageDownloadAppService> logger;

        public ImageDownloadAppService(
            CokerDbContext db,
            IUploadPathResolver uploadPathResolver,
            IConfiguration configuration,
            ILogger<ImageDownloadAppService> logger)
        {
            this.db = db;
            this.uploadPathResolver = uploadPathResolver;
            this.configuration = configuration;
            this.logger = logger;
        }

        public static string GetCacheDirectory(string siteUploadRoot)
        {
            return Path.Combine(siteUploadRoot, UploadTempFolderName, CacheFolderName);
        }

        public async Task<ImageDownloadResultDto> PrepareAsync(string? imagePath, CancellationToken token)
        {
            try
            {
                var siteId = configuration.GetValue<long>("WebConfig:SiteId");
                if (siteId <= 0) return Fail("僅提供前台使用");

                var orgName = await db.Websites.AsNoTracking()
                    .Where(w => w.Id == siteId)
                    .Select(w => w.OrgName)
                    .FirstOrDefaultAsync(token);
                if (string.IsNullOrWhiteSpace(orgName)) return Fail("查無網站");

                var uploadPath = NormalizeImagePath(imagePath);
                if (uploadPath == null) return Fail("圖片路徑不合法");

                // 內含路徑穿越檢查，超出網站 upload 目錄會丟例外
                var sourcePath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(orgName, uploadPath);
                if (!File.Exists(sourcePath)) return Fail("查無圖片");

                var baseName = await GetDownloadBaseNameAsync(siteId, sourcePath, token);
                var sourceExtension = Path.GetExtension(sourcePath).ToLowerInvariant();

                if (PassThroughExtensions.Contains(sourceExtension))
                    return Ok(sourcePath, GetContentType(sourceExtension), baseName + sourceExtension);

                // Inspect before looking up the old static download cache.
                if ((sourceExtension is ".avif" or ".webp") && AnimatedRasterImage.IsAnimated(sourcePath))
                    return Ok(sourcePath, GetContentType(sourceExtension), baseName + sourceExtension);

                var convertedPath = await GetOrConvertAsync(orgName, sourcePath, token);
                var convertedExtension = Path.GetExtension(convertedPath);
                return Ok(convertedPath, GetContentType(convertedExtension), baseName + convertedExtension);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "圖片下載準備失敗 {ImagePath}", imagePath);
                return Fail("圖片下載失敗");
            }
        }

        private static string? NormalizeImagePath(string? imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath)) return null;
            var value = imagePath.Trim();

            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var absolute)) return null;
                value = absolute.AbsolutePath;
            }

            var cut = value.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0) value = value[..cut];
            value = Uri.UnescapeDataString(value).Replace('\\', '/');

            if (!value.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase)) return null;

            var extension = Path.GetExtension(value);
            if (!PassThroughExtensions.Contains(extension) && !ConvertExtensions.Contains(extension)) return null;
            return value;
        }

        private async Task<string> GetDownloadBaseNameAsync(long siteId, string sourcePath, CancellationToken token)
        {
            var stem = Path.GetFileNameWithoutExtension(sourcePath);
            if (!Guid.TryParse(stem, out var fileGuid)) return stem;

            var originalName = await db.FileUploads.AsNoTracking()
                .Where(f => f.FK_WebsiteId == siteId && f.FileGuid == fileGuid && !f.IsDeleted)
                .OrderByDescending(f => f.Id)
                .Select(f => f.OriginalFileName)
                .FirstOrDefaultAsync(token);

            var cleaned = CleanOriginalBaseName(originalName);
            return string.IsNullOrWhiteSpace(cleaned) ? stem : cleaned;
        }

        private static string CleanOriginalBaseName(string? originalName)
        {
            var value = (originalName ?? "").Trim().Replace('\\', '/');

            // 舊資料會是「xxx.jpg:upload」，切掉副檔名後面冒號開始的字
            var extensionStart = value.LastIndexOf('.');
            var suffix = extensionStart >= 0 ? value.IndexOf(':', extensionStart) : -1;
            if (suffix > extensionStart) value = value[..suffix];

            value = value[(value.LastIndexOf('/') + 1)..];
            value = Path.GetFileNameWithoutExtension(value);
            foreach (var invalid in Path.GetInvalidFileNameChars())
                value = value.Replace(invalid, '_');
            return value.Trim();
        }

        private async Task<string> GetOrConvertAsync(string orgName, string sourcePath, CancellationToken token)
        {
            var cacheDirectory = GetCacheDirectory(uploadPathResolver.GetRootPath(orgName));
            var cacheKey = CreateCacheKey(new FileInfo(sourcePath));

            var cached = FindCached(cacheDirectory, cacheKey);
            if (cached != null) return cached;

            await ConversionGate.WaitAsync(token);
            try
            {
                // 排隊期間可能已有別人轉好
                cached = FindCached(cacheDirectory, cacheKey);
                if (cached != null) return cached;

                System.IO.Directory.CreateDirectory(cacheDirectory);
                using var image = new MagickImage(sourcePath);
                var keepTransparency = image.HasAlpha && !image.IsOpaque;
                var extension = keepTransparency ? ".png" : ".jpg";
                var format = keepTransparency ? MagickFormat.Png : MagickFormat.Jpeg;
                if (!keepTransparency) image.Quality = JpegQuality;

                var targetPath = Path.Combine(cacheDirectory, cacheKey + extension);
                var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
                try
                {
                    // 暫存檔副檔名是 .tmp，Magick.NET 會依檔名猜格式而失敗，所以改寫入 stream 並明確指定格式
                    await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write))
                    {
                        await image.WriteAsync(stream, format);
                    }
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                finally
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                return targetPath;
            }
            finally
            {
                ConversionGate.Release();
            }
        }

        /// <summary>原圖路徑＋修改時間＋大小決定快取鍵；原圖被換掉時自然產生新快取。</summary>
        private static string CreateCacheKey(FileInfo source)
        {
            var raw = $"{source.FullName.ToLowerInvariant()}|{source.LastWriteTimeUtc.Ticks}|{source.Length}";
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(hash)[..32];
        }

        private static string? FindCached(string cacheDirectory, string cacheKey)
        {
            foreach (var extension in new[] { ".jpg", ".png" })
            {
                var path = Path.Combine(cacheDirectory, cacheKey + extension);
                if (!File.Exists(path)) continue;
                TouchCache(path);
                return path;
            }
            return null;
        }

        /// <summary>命中就更新修改時間，清理程式以此判斷「多久沒人下載」。</summary>
        private static void TouchCache(string path)
        {
            try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string GetContentType(string extension) => extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".avif" => "image/avif",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };

        private static ImageDownloadResultDto Ok(string path, string contentType, string fileName) =>
            new() { Success = true, PhysicalPath = path, ContentType = contentType, FileName = fileName };

        private static ImageDownloadResultDto Fail(string message) =>
            new() { Success = false, ErrorMessage = message };
    }
}
