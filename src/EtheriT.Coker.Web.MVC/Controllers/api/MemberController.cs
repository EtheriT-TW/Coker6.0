using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Authorization;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Member;
using EtheriT.Coker.Application.Shared.Member;
using EtheriT.Coker.Application.Tag;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    [Authorize]
    public class MemberController : Controller
    {
        private readonly IMemberAppService memberAppService;
        private readonly IBackstageAccountAppService accountAppService;
        public MemberController(
            IMemberAppService memberAppService,
            IBackstageAccountAppService accountAppService
        )
        {
            this.memberAppService = memberAppService;
            this.accountAppService = accountAppService;
        }
        [HttpGet]
        public async Task<JsonResult> GetAllFrontList(DataSourceLoadOptions loadOptions)
        {
            return await memberAppService.GetAllFrontList(loadOptions);
        }

        [HttpGet]
        public Task<MemberListSummaryDto> GetFrontListSummary(CancellationToken cancellationToken)
        {
            return memberAppService.GetFrontListSummary(cancellationToken);
        }

        [HttpGet]
        public async Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions)
        {
            return await memberAppService.GetAllList(loadOptions);
        }
        [HttpGet]
        public async Task<JsonResult> GetAllManagerList(DataSourceLoadOptions loadOptions)
        {
            return await memberAppService.GetAllManagerList(loadOptions);
        }

        [HttpGet]
        public async Task<MemberGetAllDataDto> GetAllData(long id)
        {
            return await memberAppService.GetAllData(id);
        }
        [HttpGet]
        public async Task<MemberGetAllDataDto> GetFrontAllData(long id)
        {
            return await memberAppService.GetFrontAllData(id);
        }
        [HttpGet]
        public async Task<MemberGetAllDataDto> GetSelfData()
        {
            return await memberAppService.GetSelfData();
        }
        [HttpPost]
        public async Task<ResponseMessageDto> ForgetPassword(long UserId)
        {
            return await accountAppService.SendForget(UserId);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> ResendFrontUserCreateNoticeMailAsync(ResendFrontUserMailInputDto dto)
        {
            return await memberAppService.ResendFrontUserCreateNoticeMailAsync(dto.UserId);
        }

        [HttpPost]
        public async Task<ResponseMessageDto> Update(MemberUpdateDto dto)
        {
            return await memberAppService.Update(dto);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> FrontAddUpdate(MemberUpdateDto dto)
        {
            return await memberAppService.FrontAddUpdate(dto);
        }
        [HttpGet]
        public async Task<List<MemberRoleSelectDto>> GetAllRole()
        {
            return await memberAppService.GetAllRole();
        }
        [HttpGet]
        public async Task<JsonResult> GetDevAllRole(DataSourceLoadOptions loadOptions)
        {
            return await memberAppService.GetDevAllRole(loadOptions);
        }
        /*[HttpPost]
        //[ValidateAntiForgeryToken] //驗證異常暫時關閉
        [Consumes("application/x-www-form-urlencoded")]*/
        public async Task<ResponseMessageDto> RoleAddUp([FromForm] DevExpressDto dto)
        {
            return await memberAppService.RoleAddUp(dto);
        }
        [HttpDelete]
        public async Task<ResponseMessageDto> RoleDelete(long Id) {
            return await memberAppService.RoleDelete(Id);
        }
    }
}
