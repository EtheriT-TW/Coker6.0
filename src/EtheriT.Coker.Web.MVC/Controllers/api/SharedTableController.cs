using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.SharedTables;
using EtheriT.Coker.Application.SharedTables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

// 畫布的「我的表格」。和各畫布的儲存 API 相同：登入後只能存取目前的網站。
[ApiController, Authorize, Route("api/[controller]/[action]")]
public sealed class SharedTableController(LoginUserData user, SharedTableAppService tables) : ControllerBase, IAsyncActionFilter
{
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await tables.GetListAsync());

    [HttpGet]
    public async Task<IActionResult> Get(Guid key) => await tables.GetAsync(key) is { } table ? Ok(table) : NotFound();

    [HttpGet]
    public async Task<IActionResult> Usage(Guid key) => Ok(await tables.GetUsageAsync(key));

    [HttpPost]
    public Task<ResponseMessageDto> Save(SharedTableSaveDto input) => tables.SaveAsync(input);

    [HttpPost]
    public Task<ResponseMessageDto> Rename(SharedTableRenameDto input) => tables.RenameAsync(input);

    [HttpPost]
    public Task<ResponseMessageDto> Delete(SharedTableKeyDto input) => tables.DeleteAsync(input.Key);

    // 在其他分頁切換網站後，這個畫布的表格不能存到另一個網站。
    [NonAction]
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (long.TryParse(Request.Headers["X-Coker-Website-Id"], out var pageWebsiteId)
            && pageWebsiteId != await user.GetWebsiteId())
        {
            context.Result = Conflict(new ResponseMessageDto { Error = "已切換到其他網站，請重新整理頁面。" });
            return;
        }
        await next();
    }
}
