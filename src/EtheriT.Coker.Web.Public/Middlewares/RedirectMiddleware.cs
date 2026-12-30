using EtheriT.Coker.Web.Public.Services;

namespace EtheriT.Coker.Web.Public.Middlewares
{
    public class RedirectMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IWebHostEnvironment _env;
        public RedirectMiddleware(RequestDelegate next, IWebHostEnvironment env)
        {
            _next = next;
            _env = env;
        }
        public async Task InvokeAsync(HttpContext context, JumpRedirectCache cache)
        {
            var req = context.Request;
            // ------------------------------
            // 1) 主網域強制301
            // ------------------------------
            if (_env.IsProduction() && req.IsHttps) {
                await cache.EnsureDomainLoadedAsync();

                if (cache.ShouldRedirectToMainDomain(req.Host.Host))
                {
                    var main = cache.GetMainDomain();
                    var url = $"{req.Scheme}://{main}{req.Path}{req.QueryString}";

                    context.Response.Redirect(url, permanent: true);
                    return;
                }
            }

            // ------------------------------
            // 2) Route 跳頁：站內 301、外站 302；不快取，後台改目標立即生效
            // ------------------------------
            var routeName = context.GetRouteData()?.Values["key"]?.ToString();
            await cache.EnsureRouteRulesLoadedAsync();
            var routeUrl = cache.EvaluatePathRedirect(req) ?? cache.EvaluateRouteRedirect(routeName);
            if (routeUrl != null)
            {
                context.Response.Headers.CacheControl = "no-cache";
                context.Response.Redirect(routeUrl,
                    permanent: EtheriT.Coker.Application.Shared.Common.JumpRedirectRules.IsPermanent(routeUrl, req.Host.Host));
                return;
            }

            if ((OldUrlHandler.HasQuery(req) || context.GetEndpoint() == null)
                && await OldUrlHandler.HandleAsync(context)) return;
            await _next(context);
        }
    }
}
