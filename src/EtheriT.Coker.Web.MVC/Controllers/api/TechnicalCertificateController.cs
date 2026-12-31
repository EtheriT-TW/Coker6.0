using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Article;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.TechnicalCertificate;
using EtheriT.Coker.Application.Shared.TechnicalCertificate;
using EtheriT.Coker.Application.Dto.AuditLog;
using EtheriT.Coker.Web.MVC.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    [Authorize]
    public class TechnicalCertificateController : Controller
    {

        private readonly ITechnicalCertificateAppService technicalCertificateAppService;
        public TechnicalCertificateController(
            ITechnicalCertificateAppService technicalCertificateAppService
            )
        {
            this.technicalCertificateAppService = technicalCertificateAppService;
        }
        [HttpPost]
        public async Task<ResponseMessageDto> AddUp(TechCertDto dto)
        {
            return await technicalCertificateAppService.AddUp(dto);
        }
        [HttpGet]
        public async Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions)
        {
            return await technicalCertificateAppService.GetAllList(loadOptions);
        }
        [HttpGet]
        public async Task<TechCertDto> GetOne(int id)
        {
            return await technicalCertificateAppService.GetOne(id);
        }
        [HttpPost]
        public async Task<GetTechnicalCertificateContenDto> GetConten(SearchIDDto dto)
        {
            return await technicalCertificateAppService.GetConten(dto);
        }
        [HttpPost]
        [KeepCanvasOriginal(CanvasAuditLogSource.TechnicalCertificate)]
        public async Task<ResponseMessageDto> SaveConten(TechnicalCertificateSaveContenDto dto)
        {
            return await technicalCertificateAppService.SaveConten(dto);
        }
        [HttpGet]
        public async Task<ResponseMessageDto> Delete(long Id)
        {
            return await technicalCertificateAppService.Delete(Id);
        }
        [HttpPost]
        [KeepCanvasOriginal(CanvasAuditLogSource.TechnicalCertificate)]
        public async Task<ResponseMessageDto> ImportConten(TechnicalCertificateSaveContenDto dto)
        {
            return await technicalCertificateAppService.ImportConten(dto);
        }
    }
}

