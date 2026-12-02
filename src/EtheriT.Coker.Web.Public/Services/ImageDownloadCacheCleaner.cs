using EtheriT.Coker.Application;

namespace EtheriT.Coker.Web.Public.Services;

/// <summary>每天清一次圖片下載快取：超過保留天數沒被下載（修改時間沒更新）的檔案刪除。</summary>
public sealed class ImageDownloadCacheCleaner(IConfiguration configuration,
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
                CleanOnce();
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CleanOnce()
    {
        var siteId = configuration.GetValue<long>("WebConfig:SiteId");
        if (siteId <= 0) return;

        var directory = new DirectoryInfo(ImageDownloadAppService.GetCacheDirectory(configuration, siteId));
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
}
