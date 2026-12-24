using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;

namespace EtheriT.Coker.Web.Public.Middlewares;

internal static class OldUrlHandler
{
    internal static bool Eligible(HttpRequest request) => OldUrlRedirect.Eligible(request.Method, request.Path);

    internal static bool HasQuery(HttpRequest request) => request.Query.Keys.Any(k => !OldUrlRedirect.Tracking(k));

    internal static async Task<bool> HandleAsync(HttpContext context, bool filesOnly = false)
    {
        var request = context.Request;
        if (!Eligible(request) || !request.Host.HasValue) return false;
        var config = context.RequestServices.GetRequiredService<IConfiguration>();
        var site = config.GetValue<long>("WebConfig:SiteId");
        if (site <= 0 || !Uri.TryCreate("https://" + request.Host.ToUriComponent() + request.Path.ToUriComponent()
            + request.QueryString.ToUriComponent(), UriKind.Absolute, out var url)) return false;
        var db = context.RequestServices.GetRequiredService<CokerDbContext>();
        var row = await OldUrlRedirect.FindForRequestAsync(db, site, url, context.RequestAborted);
        if (row == null)
        {
            if (filesOnly || request.Path != "/" || !OldUrlRedirect.LegacyQuery(request.Query)) return false;
        }
        else
        {
            if (filesOnly && row.Kind != OldUrlKind.File) return false;
            var path = await OldUrlRedirect.DestinationAsync(db, site, row, context.RequestAborted);
            if (path != null)
            {
                if (request.Path.Equals(PathString.FromUriComponent(path), StringComparison.OrdinalIgnoreCase)) return false;
                var tracking = QueryString.Create(request.Query.Where(x => OldUrlRedirect.Tracking(x.Key)));
                // 301 預設會被瀏覽器記住，每次重新詢問，後台改對照才會馬上生效。
                context.Response.Headers.CacheControl = "no-cache";
                context.Response.Redirect(request.PathBase.ToUriComponent() + path + tracking.ToUriComponent(),
                    permanent: true);
                return true;
            }
        }
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return true;
    }
}
