using EtheriT.Coker.Application.Shared.Announcement;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using IODirectory = System.IO.Directory;

namespace EtheriT.Coker.Application.BackgroundJob
{
    /// <summary>
    /// 清除沒有任何公告使用的圖片。相同圖片只存一個檔案、可能由多則公告共用，
    /// 所以不在編輯時刪除，而是每天對照所有公告。
    /// </summary>
    public sealed class AnnouncementImageCleanupWorking(
        CokerDbContext db,
        IConfiguration configuration,
        ILogger<AnnouncementImageCleanupWorking> logger)
    {
        /// <summary>最後一次上傳或從公告移除後保留的天數，讓編輯中還沒儲存的圖片不會被刪。</summary>
        public const int RetentionDays = 7;

        public async Task CleanupAsync()
        {
            var directory = AnnouncementFiles.GetDirectory(configuration);
            if (directory is null || !IODirectory.Exists(directory))
            {
                logger.LogWarning("公告圖片清除略過：{SettingKey} 未設定或資料夾不存在", AnnouncementFiles.SettingKey);
                return;
            }

            var thresholdUtc = DateTime.UtcNow.AddDays(-RetentionDays);
            var candidates = IODirectory.EnumerateFiles(directory)
                .Where(path => AnnouncementFiles.IsImageFileName(Path.GetFileName(path))
                    && File.GetLastWriteTimeUtc(path) < thresholdUtc)
                .ToList();
            if (candidates.Count == 0)
                return;

            // 不分狀態，草稿與已刪除的公告也算使用中；查詢失敗會拋出例外，不會進入刪除
            var contents = await db.SystemAnnouncements
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.Content.Contains(AnnouncementFiles.RequestPath))
                .Select(item => item.Content)
                .ToListAsync();
            var used = contents
                .SelectMany(AnnouncementFiles.FindFileNames)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var deletedFiles = 0;
            foreach (var path in candidates.Where(path => !used.Contains(Path.GetFileName(path))))
            {
                try
                {
                    // 查詢期間可能又被上傳或存進公告，刪除前再確認一次時間
                    if (File.GetLastWriteTimeUtc(path) >= thresholdUtc)
                        continue;

                    File.Delete(path);
                    deletedFiles++;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "公告圖片清除無法刪除檔案：{File}", path);
                }
            }

            logger.LogInformation(
                "公告圖片清除完成：保留 {RetentionDays} 天，檢查 {CandidateFiles} 個檔案，刪除 {DeletedFiles} 個檔案",
                RetentionDays, candidates.Count, deletedFiles);
        }
    }
}
