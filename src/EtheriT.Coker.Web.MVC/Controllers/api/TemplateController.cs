using DevExpress.CodeParser;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.Templates;
using EtheriT.Coker.Application.Shared.Templates;
using EtheriT.Coker.Application.Dto.AuditLog;
using EtheriT.Coker.Web.MVC.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    [Authorize]
    public class TemplateController : Controller
    {
        private readonly ITemplatesApplicationService templatesApplicationService;
        public TemplateController(ITemplatesApplicationService templatesApplicationService)
        {
            this.templatesApplicationService = templatesApplicationService;
        }
        [HttpGet]
        public async Task<ResponseMessageDto> getDefaultFooter()
        {
            return await templatesApplicationService.GetDefaultFooterTemplatesAsync();
        }
        [HttpPost]
        [KeepCanvasOriginal(CanvasAuditLogSource.TemplateFooter)]
        public async Task<ResponseMessageDto> saveDefaultFooter(MenuSaveContenDto dto)
        {
            return await templatesApplicationService.saveDefaultFooter(dto);
        }
        [HttpPost]
        [KeepCanvasOriginal(CanvasAuditLogSource.TemplateFooter)]
        public async Task<ResponseMessageDto> importDefaultFooter(MenuSaveContenDto dto)
        {
            return await templatesApplicationService.importDefaultFooter(dto);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> saveDefaultHeader(HeaderTemplateDto dto)
        {
            return await templatesApplicationService.saveDefaultHeader(dto);
        }
        [HttpGet]
        public async Task<ResponseMessageDto> getDefaultHeader() {
            return await templatesApplicationService.getDefaultHeader();
        }
        [HttpGet]
        public async Task<ResponseMessageDto> getGlobalSettings()
        {
            return await templatesApplicationService.getGlobalSettings();
        }
        [HttpPost]
        public async Task<ResponseMessageDto> saveGlobalSettings(GlobalSettingsDto dto)
        {
            return await templatesApplicationService.saveGlobalSettings(dto);
        }
    }
}
