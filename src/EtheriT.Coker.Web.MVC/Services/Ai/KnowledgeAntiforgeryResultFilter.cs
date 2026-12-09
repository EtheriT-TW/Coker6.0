using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

// Authorization filters short-circuit before actions and ordinary result filters.
// Preserve the rejection, but give these AJAX clients a safe, identifiable response.
public sealed class KnowledgeAntiforgeryResultFilter(ILogger<KnowledgeAntiforgeryResultFilter> logger) : IAlwaysRunResultFilter
{
    internal static IActionResult Normalize(IActionResult result) => result is IAntiforgeryValidationFailedResult
        ? new JsonResult(new { code = "antiforgery_failed", message = "安全驗證未通過，尚未執行儲存。請保留輸入內容，重新登入或重新載入此頁後再試。" }) { StatusCode = 400 }
        : result;

    public void OnResultExecuting(ResultExecutingContext context)
    {
        var result = Normalize(context.Result);
        if (!ReferenceEquals(result, context.Result))
            logger.LogWarning("Knowledge form antiforgery validation failed for action {Action}.", context.ActionDescriptor.DisplayName);
        context.Result = result;
    }
    public void OnResultExecuted(ResultExecutedContext context) { }
}
