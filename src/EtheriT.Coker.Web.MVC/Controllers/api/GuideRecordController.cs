using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Guides;
using EtheriT.Coker.Application.Shared.Dto.Guides;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 操作教學的「第一次使用」詢問。只讀寫目前登入帳號自己的紀錄。
[ApiController, Authorize, Route("api/[controller]/[action]")]
public sealed class GuideRecordController(GuideRecordAppService records) : ControllerBase
{
    [HttpGet]
    public Task<GuideRecordStateDto> ShouldAsk(string key) => records.GetStateAsync(key);

    [HttpPost]
    public Task<ResponseMessageDto> Save(GuideRecordSaveDto input) => records.SaveAsync(input);
}
