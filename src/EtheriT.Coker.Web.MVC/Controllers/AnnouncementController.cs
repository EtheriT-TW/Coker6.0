using EtheriT.Coker.Application.Shared.Announcement;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers
{
    [Microsoft.AspNetCore.Authorization.Authorize]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class AnnouncementController : Controller
    {
        private const int PageSize = 10;

        private readonly ISystemAnnouncementAppService announcementAppService;

        public AnnouncementController(ISystemAnnouncementAppService announcementAppService)
        {
            this.announcementAppService = announcementAppService;
        }

        /// <param name="page">第幾頁；超出範圍會自動拉回第一頁或最後一頁</param>
        public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default)
        {
            var result = await announcementAppService.GetPage(page, PageSize, cancellationToken);
            return View(result);
        }

        /// <param name="id">公告 Id</param>
        /// <param name="page">從列表第幾頁點進來，「返回公告列表」會回到那一頁</param>
        public async Task<IActionResult> Detail(long id, int page = 1, CancellationToken cancellationToken = default)
        {
            var detail = await announcementAppService.GetDetail(id, cancellationToken);
            if (detail is null)
                return RedirectToAction(nameof(Index));

            ViewData["ReturnPage"] = Math.Max(1, page);
            return View(detail);
        }
    }
}
