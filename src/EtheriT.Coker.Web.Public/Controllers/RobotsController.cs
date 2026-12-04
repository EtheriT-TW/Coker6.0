using EtheriT.Coker.Application;
using Microsoft.AspNetCore.Mvc;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.StoreSet;
using System.Text;

namespace EtheriT.Coker.Web.Public.Controllers
{
    public sealed class RobotsController : Controller
    {
        private readonly LoginUserData loginUserData;
        private readonly ILogger<RobotsController> logger;
        private readonly IStoreSetAppService storeSetAppService;

        public RobotsController(
            LoginUserData loginUserData,
            ILogger<RobotsController> logger,
            IStoreSetAppService storeSetAppService)
        {
            this.loginUserData = loginUserData;
            this.logger = logger;
            this.storeSetAppService = storeSetAppService;
        }

        [HttpGet]
        [Produces("text/plain")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Index()
        {
            var settings = await storeSetAppService.getValues(new StoreSetGetValueInput
            {
                SiteId = loginUserData.GetFrontWebsiteId(),
                key = SearchIndexRules.SiteSettingKey
            });
            if (!settings.Success)
            {
                logger.LogError("無法產生 robots.txt：讀取全站搜尋收錄設定失敗。");
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
            if (SearchIndexRules.SiteNoIndex(settings.detailItem?.value))
                return Content(SearchIndexRules.RobotsContent(true), "text/plain", Encoding.UTF8);

            var websiteUrl = await loginUserData.GetFrontWebsiteUrl();

            if (!Uri.TryCreate(websiteUrl, UriKind.Absolute, out var websiteUri) ||
                (websiteUri.Scheme != Uri.UriSchemeHttp &&
                 websiteUri.Scheme != Uri.UriSchemeHttps))
            {
                logger.LogError(
                    "無法產生 robots.txt：網站 DefaultUrl 設定不正確。DefaultUrl={DefaultUrl}",
                    websiteUrl);

                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            var sitemapUrl = new Uri(websiteUri, "/sitemap.xml").AbsoluteUri;
            var content = SearchIndexRules.RobotsContent(false, sitemapUrl);

            return Content(content, "text/plain", Encoding.UTF8);
        }
    }
}
