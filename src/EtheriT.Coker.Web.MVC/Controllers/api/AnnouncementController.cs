using EtheriT.Coker.Application.Shared.Announcement;
using EtheriT.Coker.Application.Shared.Dto.Announcement;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    [Authorize]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class AnnouncementController : Controller
    {
        private readonly ISystemAnnouncementAppService announcementAppService;

        public AnnouncementController(ISystemAnnouncementAppService announcementAppService)
        {
            this.announcementAppService = announcementAppService;
        }

        [HttpGet]
        public Task<List<SystemAnnouncementSummaryDto>> GetSummaries(CancellationToken cancellationToken)
        {
            return announcementAppService.GetSummaries(cancellationToken);
        }
    }
}
