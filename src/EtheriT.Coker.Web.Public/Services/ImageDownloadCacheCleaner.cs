using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.Public.Services;

/// <summary>
/// 每天清一次圖片下載快取：超過保留天數沒被下載（修改時間沒更新）的檔案刪除。
/// 快取放在該站 upload 目錄下的 temp/ImageDownloadCache，要先查 OrgName 才知道位置。
/// </summary>
public sealed class ImageDownloadCacheCleaner(IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    ILogger<ImageDownloadCacheCleaner> logger) : BackgroundService
{
    private const int DefaultRetentionDays = 7;
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                await CleanOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task CleanOnceAsync(CancellationToken token)
    {
        var siteId = configuration.GetValue<long>("WebConfig:SiteId");
        if (siteId <= 0) return;

        var cacheDirectory = await GetCacheDirectoryAsync(siteId, token);
        if (cacheDirectory == null) return;

        var directory = new DirectoryInfo(cacheDirectory);
        if (!directory.Exists) return;

        var retentionDays = Math.Max(configuration.GetValue<int?>("ImageDownload:RetentionDays") ?? DefaultRetentionDays, 1);
        var expiredBefore = DateTime.UtcNow.AddDays(-retentionDays);
        var deleted = 0;

        foreach (var file in directory.EnumerateFiles())
        {
            if (file.LastWriteTimeUtc >= expiredBefore) continue;
            try
            {
                file.Delete();
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "圖片下載快取刪除失敗 {File}", file.FullName);
            }
        }

        if (deleted > 0)
            logger.LogInformation("已清除 {Count} 個過期的圖片下載快取", deleted);
    }

    // 查不到站台或 upload 目錄時只記 log，不能讓例外跑出去把整個網站停掉
    private async Task<string?> GetCacheDirectoryAsync(long siteId, CancellationToken token)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
            var uploadPathResolver = scope.ServiceProvider.GetRequiredService<IUploadPathResolver>();

            var orgName = await db.Websites.AsNoTracking()
                .Where(w => w.Id == siteId)
                .Select(w => w.OrgName)
                .FirstOrDefaultAsync(token);
            if (string.IsNullOrWhiteSpace(orgName)) return null;

            return ImageDownloadAppService.GetCacheDirectory(uploadPathResolver.GetRootPath(orgName));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "圖片下載快取清理：取得快取目錄失敗");
            return null;
        }
    }
}
