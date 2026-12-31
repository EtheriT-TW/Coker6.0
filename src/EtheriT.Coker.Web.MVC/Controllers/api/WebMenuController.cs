using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Authorization;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using EtheriT.Coker.Application.Dto.AuditLog;
using EtheriT.Coker.Web.MVC.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    public class WebMenuController : Controller
    {
        private readonly ILogger<WebMenuController> _logger;
        private readonly IWebMenuApplication webMenuApplication;
        public WebMenuController(ILogger<WebMenuController> logger, IWebMenuApplication webMenuApplication)
        {
            this._logger = logger;
            this.webMenuApplication = webMenuApplication;
        }
        [HttpGet]
        [Authorize]
        public async Task<MenuEditorTreeDto> GetAll()
        {
            return await webMenuApplication.GetAll();
        }
        [HttpGet]
        [Authorize]
        public async Task<MenuEditorTreeDto> GetMainMenu()
        {
            return await webMenuApplication.GetAll();
        }
        [HttpPost]
        [Authorize]
        public async Task<ResponseMessageDto> CreateOrEdit(MenuItemDto dto)
        {
            return await webMenuApplication.CreateOrEdit(dto);
        }
        [HttpGet]
        [Authorize]
        public async Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions, [FromQuery] long? mid = null)
        {
            return await webMenuApplication.GetAllList(loadOptions, mid);
        }
        [HttpGet]
        [Authorize]
        public async Task<MenuEditorDetailDto> GetEditorDetail(long id)
        {
            return await webMenuApplication.GetEditorDetail(id);
        }
        [HttpPost]
        [Authorize]
        [KeepCanvasOriginal(CanvasAuditLogSource.WebMenu)]
        public async Task<ResponseMessageDto> saveConten(MenuSaveContenDto dto)
        {
            return await webMenuApplication.saveConten(dto);
        }
        [HttpPost]
        [Authorize]
        [KeepCanvasOriginal(CanvasAuditLogSource.WebMenu)]
        public async Task<ResponseMessageDto> importConten(MenuSaveContenDto dto)
        {
            return await webMenuApplication.importConten(dto);
        }
        [HttpDelete]
        [Authorize]
        public async Task<ResponseMessageDto> Delete(DataDelectDto dto)
        {
            return await webMenuApplication.Delete(dto);
        }
        [HttpPost]
        [Authorize]
        public async Task<ResponseMessageDto> updateLevelAndSerNo(UpdateSerNoListDto dto)
        {
            return await webMenuApplication.updateSerNo(dto);
        }
        [HttpPost]
        [Authorize]
        public async Task<GetMenuContenDto> GetConten(SearchIDDto dto)
        {
            return await webMenuApplication.GetConten(dto);
        }
        [HttpGet]
        [Authorize]
        public PageTypeDto GetPageTypeList()
        {
            return webMenuApplication.GetPageTypeList();
        }
        [HttpPost]
        [Authorize]
        public async Task<ResponseMessageDto> SetVisible(SetVisibleDto dto) { 
            return await webMenuApplication.SetVisible(dto);
        }
    }
}
