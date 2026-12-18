using System.Security.Cryptography;
using System.Text;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.SiteCrawl;

public static class OldUrlRedirect
{
    public static bool Eligible(string method, Microsoft.AspNetCore.Http.PathString path) =>
        (Microsoft.AspNetCore.Http.HttpMethods.IsGet(method) || Microsoft.AspNetCore.Http.HttpMethods.IsHead(method))
        && !Excluded.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] Excluded = ["/api", "/embed", "/.well-known", "/robots.txt", "/sitemap",
        "/sitemap.xml", "/Error", "/css", "/js", "/lib", "/Shared"];

    public static bool Permanent(string? status) => status == "301";

    public static bool LegacyQuery(Microsoft.AspNetCore.Http.IQueryCollection query) =>
        query.ContainsKey("id") || query.ContainsKey("sub_id") || query.ContainsKey("au_id") || query.ContainsKey("prod_id")
        || query["page"].Any(value => !string.IsNullOrEmpty(value) && !value.All(char.IsAsciiDigit));

    public static bool Tracking(string name) => name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)
        || name.ToLowerInvariant() is "fbclid" or "gclid" or "msclkid";

    internal static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    private static string PathKey(Uri url) => SiteCrawlStateStore.NormalizeHost(url.IdnHost)
        + SiteCrawlHtml.LinkPath(url)
            .Replace("%", "%25").Replace("?", "%3F");

    internal static string Key(Uri url, bool dropPage = false)
    {
        var parts = new List<string>();
        foreach (var pair in url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var tokens = pair.Split('=', 2);
            var name = Uri.UnescapeDataString(tokens[0]).ToLowerInvariant();
            if (Tracking(name)) continue;
            if (dropPage && name == "page" && tokens.Length == 2 && tokens[1].Length > 0 && tokens[1].All(char.IsAsciiDigit)) continue;
            parts.Add(Uri.EscapeDataString(name) + (tokens.Length == 2 ? "=" + tokens[1] : ""));
        }
        parts.Sort(StringComparer.Ordinal);
        return PathKey(url) + "?" + string.Join("&", parts);
    }

    internal static string? DetailHash(Uri url) => SiteArticleDetector.ArticleKey(url) is { } key
        ? Hash(PathKey(url) + "?" + key) : null;

    public static async Task<SiteOldUrl?> FindAsync(CokerDbContext db, long site, Uri url, CancellationToken token)
    {
        var rows = db.SiteOldUrls.AsNoTracking().Where(x => x.FK_WebsiteId == site && !x.IsDeleted);
        async Task<SiteOldUrl?> Exact(string key)
        {
            var hash = Hash(key);
            var row = await rows.SingleOrDefaultAsync(x => x.Hash == hash, token);
            return row?.MatchKey == key ? row : null;
        }
        var key = Key(url);
        if (await Exact(key) is { } exact) return exact;
        var first = Key(url, true);
        if (first != key && await Exact(first) is { Kind: OldUrlKind.Menu } menu) return menu;
        if (DetailHash(url) is not { } detail) return null;
        var targets = await rows.Where(x => x.DetailHash == detail)
            .Select(x => new { x.Kind, x.TargetId, x.ListMenuId }).Distinct().Take(2).ToListAsync(token);
        return targets.Count == 1 ? new SiteOldUrl { FK_WebsiteId = site, Kind = targets[0].Kind,
            TargetId = targets[0].TargetId, ListMenuId = targets[0].ListMenuId } : null;
    }

    public static async Task<string?> DestinationAsync(CokerDbContext db, long site, SiteOldUrl row, CancellationToken token)
    {
        if (row.FK_WebsiteId != site || row.IsDeleted) return null;
        var id = row.TargetId;
        if (row.Kind == OldUrlKind.File)
        {
            var path = await db.FileUploads.Where(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted && !x.IsEncryption)
                .Select(x => x.DownloadFileName).SingleOrDefaultAsync(token);
            path = FileUploadAppService.NormalizeStoredUploadPath(path).Replace('\\', '/');
            if (!path.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase)) return null;
            var segments = path[8..].Split('/');
            if (segments.Any(x => !Safe(x) || x.StartsWith('_'))) return null;
            return "/upload/" + string.Join("/", segments.Select(Uri.EscapeDataString));
        }
        var org = await db.Websites.Where(x => x.Id == site && !x.IsDeleted).Select(x => x.OrgName).SingleOrDefaultAsync(token);
        if (!Safe(org)) return null;
        var root = "/" + Uri.EscapeDataString(org!);
        var menu = row.Kind == OldUrlKind.Menu ? id : row.ListMenuId;
        if (menu != null)
        {
            var route = await db.WebMenus.Where(x => x.FK_WebsiteId == site && x.Id == menu && !x.IsDeleted && !x.RemovedFromShelves)
                .Select(x => x.RouterName).SingleOrDefaultAsync(token);
            if (!Safe(route)) return null;
            root += "/" + Uri.EscapeDataString(route!);
        }
        var now = DateTime.Now;
        return row.Kind switch
        {
            OldUrlKind.Menu => root,
            OldUrlKind.Article when await db.Article.AnyAsync(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted
                && !x.RemovedFromShelves && (x.permanent || x.StartTime <= now && x.EndTime > now), token) => $"{root}/article/{id}",
            OldUrlKind.Product when await db.Prods.AnyAsync(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted
                && !x.RemovedFromShelves && (x.permanent || x.StartTime <= now && x.EndTime > now), token)
                => menu == null ? $"{root}/search/product/{id}" : $"{root}/product/{id}",
            _ => null
        };
    }

    private static bool Safe(string? part) => !string.IsNullOrWhiteSpace(part) && part is not ("." or "..")
        && part.IndexOfAny(['/', '\\', '?', '#', '%']) < 0 && !part.Any(char.IsControl);
}
