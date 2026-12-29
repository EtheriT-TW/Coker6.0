using EtheriT.Coker.Application.Shared;
using Microsoft.AspNetCore.Mvc;
using System.Text;

namespace EtheriT.Coker.Web.Public.Controllers
{
    /// <summary>/llms.txt：給 AI 工具的網站導覽（Markdown），內容由各站現有設定自動產生。</summary>
    public sealed class LlmsTxtController : Controller
    {
        private readonly ILlmsTxt llmsTxt;
        private readonly ILogger<LlmsTxtController> logger;

        public LlmsTxtController(ILlmsTxt llmsTxt, ILogger<LlmsTxtController> logger)
        {
            this.llmsTxt = llmsTxt;
            this.logger = logger;
        }

        [HttpGet]
        [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Index()
        {
            try
            {
                var content = await llmsTxt.BuildAsync();
                return content == null ? NotFound() : Content(content, "text/markdown; charset=utf-8", Encoding.UTF8);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "無法產生 llms.txt。");
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}
