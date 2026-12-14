using EtheriT.Coker.Application.Shared.Dto.Announcement;

namespace EtheriT.Coker.Application.Shared.Announcement
{
    public interface ISystemAnnouncementAppService
    {
        Task<List<SystemAnnouncementSummaryDto>> GetSummaries(CancellationToken cancellationToken = default);
        Task<SystemAnnouncementPageDto> GetPage(int page, int pageSize, CancellationToken cancellationToken = default);
        Task<SystemAnnouncementDetailDto?> GetDetail(long id, CancellationToken cancellationToken = default);
    }
}
