using EtheriT.Coker.Application.Shared.Common;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EtheriT.Coker.Web.Public.Services;

public sealed class PageTimingFilter : IAsyncActionFilter, IAsyncResultFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        using var timing = PageRequestTiming.Begin(context.HttpContext, "controller");
        await next();
    }
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        using var timing = PageRequestTiming.Begin(context.HttpContext, "razor");
        await next();
    }
}
