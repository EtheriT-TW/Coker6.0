using EtheriT.Coker.Application.AuditLog;
using EtheriT.Coker.Application.Dto.AuditLog;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EtheriT.Coker.Web.MVC.Common;

/// <summary>
/// 加在畫布的儲存與發布：這一頁還沒有還原歷程時，先留下修改前的內容，第一次儲存也能還原。
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class KeepCanvasOriginalAttribute(CanvasAuditLogSource source) : ActionFilterAttribute
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var input = context.ActionArguments.Values.FirstOrDefault(value => value != null);
        if (input?.GetType().GetProperty("Id")?.GetValue(input) is { } id)
        {
            var logs = context.HttpContext.RequestServices.GetRequiredService<IAuditLogAppService>();
            await logs.KeepOriginalCanvasAsync(source, Convert.ToInt64(id));
        }
        await next();
    }
}
