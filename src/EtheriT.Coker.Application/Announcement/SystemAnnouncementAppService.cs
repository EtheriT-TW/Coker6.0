using EtheriT.Coker.Application.Shared.Announcement;
using EtheriT.Coker.Application.Shared.Dto.Announcement;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.Announcement
{
    /// <summary>
    /// 系統公告（唯讀）。公告是全系統共用，所以這裡「刻意不帶 FK_WebsiteId 過濾」，
    /// 不要把這個寫法複製到一般站台資料。
    /// </summary>
    public class SystemAnnouncementAppService : ISystemAnnouncementAppService
    {
        // 通知按鈕只需要算未讀數（超過 9 顯示 9+），不必拿全部
        private const int SummaryLimit = 100;

        private readonly CokerDbContext db;

        private readonly LoginUserData? user;
        public SystemAnnouncementAppService(CokerDbContext db, LoginUserData? user = null)
        {
            this.db = db;
            this.user = user;
        }

        public async Task<List<SystemAnnouncementSummaryDto>> GetSummaries(CancellationToken cancellationToken = default)
        {
            return await (await Ordered())
                .Take(SummaryLimit)
                .Select(item => new SystemAnnouncementSummaryDto
                {
                    Id = item.Id,
                    Title = item.Title,
                    PublishDate = item.PublishDate
                })
                .ToListAsync(cancellationToken);
        }

        /// <summary>頁碼超出範圍時拉回第一頁或最後一頁，不回空白頁。</summary>
        public async Task<SystemAnnouncementPageDto> GetPage(int page, int pageSize, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

            var totalCount = await (await Visible()).CountAsync(cancellationToken);
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            var currentPage = Math.Clamp(page, 1, totalPages);

            var items = await (await Ordered())
                .Skip((currentPage - 1) * pageSize)
                .Take(pageSize)
                .Select(item => new SystemAnnouncementSummaryDto
                {
                    Id = item.Id,
                    Title = item.Title,
                    PublishDate = item.PublishDate
                })
                .ToListAsync(cancellationToken);

            return new SystemAnnouncementPageDto
            {
                Items = items,
                Page = currentPage,
                PageSize = pageSize,
                TotalCount = totalCount
            };
        }

        public async Task<SystemAnnouncementDetailDto?> GetDetail(long id, CancellationToken cancellationToken = default)
        {
            return await (await Visible())
                .Where(item => item.Id == id)
                .Select(item => new SystemAnnouncementDetailDto
                {
                    Id = item.Id,
                    Title = item.Title,
                    PublishDate = item.PublishDate,
                    Content = item.Content
                })
                .FirstOrDefaultAsync(cancellationToken);
        }

        /// <summary>客戶後台看得到的公告：草稿只在 Platform 看得到，這裡只撈發佈的。</summary>
        private async Task<IQueryable<SystemAnnouncement>> Visible()
        {
            var systemUser = user != null && await user.isSystemUser();
            return db.SystemAnnouncements
                .AsNoTracking()
                .Where(item => !item.IsDeleted && item.Status == SystemAnnouncementStatusEnum.發佈
                    && ((!item.SystemAdministratorsOnly && item.SecurityCve == null)
                        || systemUser && (item.SystemAdministratorsOnly || item.SecurityCve != null)
                            && (item.SecurityCve == null || db.SecurityFindings.Any(f => f.Cve == item.SecurityCve && !f.IsClosed))));
        }

        private async Task<IQueryable<SystemAnnouncement>> Ordered()
        {
            return (await Visible())
                .OrderByDescending(item => item.PublishDate)
                .ThenByDescending(item => item.Id);
        }
    }
}
