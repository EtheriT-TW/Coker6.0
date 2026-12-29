using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.Templates;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace EtheriT.Coker.Application.SiteCrawl;

// 確認畫面改了既有選單的路徑名稱後，把整個站台內容裡指向舊網址的連結換成新名稱
// （使用者 2026-12-01 決定：全站都換，匯入後被手動改過的頁面也換）。
// 前台網址是 /{OrgName}/{RouterName}，文章／商品詳細頁是 /{OrgName}/{列表選單}/article|product/{id}，
// 所以只換「/站台/舊名稱」後面接著分隔字元的部分，不會誤換 /站台/舊名稱-2。
// 換完後，寫入指紋原本和匯入時一致（沒被手動改過）的項目把指紋一起更新，否則下次重新匯入會被誤判成人工修改。
public sealed class SiteRouteRenamer(CokerDbContext db, LoginUserData user, IWebsiteCacheStateAppService cache,
    ILogger<SiteRouteRenamer> logger)
{
    internal async Task RewriteAsync(long websiteId, SiteLayoutResult result, CancellationToken token)
    {
        if (result.RenamedRoutes.Count == 0) return;
        var links = new RouteLinks(result.OrgName?.Trim('/'), result.RenamedRoutes);
        try
        {
            var changed = await MenusAsync(websiteId, links, result, token)
                + await ArticlesAsync(websiteId, links, result, token)
                + await ProductsAsync(websiteId, links, result, token)
                + await FootersAsync(websiteId, links, result, token)
                + await HeadersAsync(websiteId, links, result, token)
                + await OthersAsync(websiteId, links, token);
            result.LinksRenamed = changed;
            if (changed == 0) return;
            await cache.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.Menu);
            await cache.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.DirectoryMenu);
            await cache.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.DirectoryContent);
            await result.SaveImportStateAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or RegexMatchTimeoutException)
        {
            logger.LogError(ex, "Site crawl route rename failed for website {WebsiteId}", websiteId);
            result.AddError("改了路徑名稱的選單，站內連到舊網址的連結沒能全部換掉，請查看匯入紀錄。", ex);
        }
    }

    private async Task<int> MenusAsync(long websiteId, RouteLinks links, SiteLayoutResult result, CancellationToken token)
    {
        var ids = await links.IdsAsync(name => db.WebMenus.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && (x.Html!.Contains(name) || x.SaveHtml!.Contains(name) || x.LinkUrl!.Contains(name))).Select(x => x.Id), token);
        if (ids.Count == 0) return 0;
        var changed = new List<object>();
        foreach (var row in await db.WebMenus.Where(x => ids.Contains(x.Id)).ToListAsync(token))
        {
            var before = Snapshot(row.Html, row.Css, row.SaveHtml, row.SaveCss);
            var (html, save, link) = (links.Apply(row.Html), links.Apply(row.SaveHtml), links.Apply(row.LinkUrl));
            if (html == row.Html && save == row.SaveHtml && link == row.LinkUrl) continue;
            (row.Html, row.SaveHtml, row.LinkUrl) = (html, save, link);
            Rebase(result, "Menu|", row.Id, before, Snapshot(row.Html, row.Css, row.SaveHtml, row.SaveCss));
            changed.Add(row);
        }
        return await SaveAsync(changed);
    }

    private async Task<int> ArticlesAsync(long websiteId, RouteLinks links, SiteLayoutResult result, CancellationToken token)
    {
        var ids = await links.IdsAsync(name => db.Article.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && (x.Html!.Contains(name) || x.SaveHtml!.Contains(name))).Select(x => x.Id), token);
        if (ids.Count == 0) return 0;
        var changed = new List<object>();
        foreach (var row in await db.Article.Where(x => ids.Contains(x.Id)).ToListAsync(token))
        {
            var before = Snapshot(row.Html, row.Css, row.SaveHtml, row.SaveCss);
            var (html, save) = (links.Apply(row.Html), links.Apply(row.SaveHtml));
            if (html == row.Html && save == row.SaveHtml) continue;
            (row.Html, row.SaveHtml) = (html, save);
            Rebase(result, "Article|", row.Id, before, Snapshot(row.Html, row.Css, row.SaveHtml, row.SaveCss));
            changed.Add(row);
        }
        return await SaveAsync(changed);
    }

    private async Task<int> ProductsAsync(long websiteId, RouteLinks links, SiteLayoutResult result, CancellationToken token)
    {
        var ids = await links.IdsAsync(name => db.Prods.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && (x.Html!.Contains(name) || x.SaveHtml!.Contains(name))).Select(x => x.Id), token);
        if (ids.Count == 0) return 0;
        var changed = new List<object>();
        foreach (var row in await db.Prods.Where(x => ids.Contains(x.Id)).ToListAsync(token))
        {
            var before = Snapshot(row.Html, row.Css, row.SaveHtml, row.SaveCss);
            var (html, save) = (links.Apply(row.Html), links.Apply(row.SaveHtml));
            if (html == row.Html && save == row.SaveHtml) continue;
            (row.Html, row.SaveHtml) = (html, save);
            Rebase(result, "Product|", row.Id, before, Snapshot(row.Html, row.Css, row.SaveHtml, row.SaveCss));
            changed.Add(row);
        }
        return await SaveAsync(changed);
    }

    private async Task<int> FootersAsync(long websiteId, RouteLinks links, SiteLayoutResult result, CancellationToken token)
    {
        var ids = await links.IdsAsync(name => db.FooterTemplates.Where(x => !x.IsDeleted
            && x.templateSections.template.FK_WebsiteID == websiteId
            && (x.html!.Contains(name) || x.saveHtml!.Contains(name))).Select(x => x.Id), token);
        if (ids.Count == 0) return 0;
        var changed = new List<object>();
        foreach (var row in await db.FooterTemplates.Where(x => ids.Contains(x.Id)).ToListAsync(token))
        {
            var before = Snapshot(row.html, row.css, row.saveHtml, row.saveCss);
            var (html, save) = (links.Apply(row.html), links.Apply(row.saveHtml));
            if (html == row.html && save == row.saveHtml) continue;
            (row.html, row.saveHtml) = (html, save);
            Rebase(result, "Footer|", row.Id, before, Snapshot(row.html, row.css, row.saveHtml, row.saveCss));
            changed.Add(row);
        }
        return await SaveAsync(changed);
    }

    // 版頭設定（輪播連結、按鈕連結）存在 TemplateSections.ContentConfig 的 JSON；輪播的寫入指紋是連結本身。
    private async Task<int> HeadersAsync(long websiteId, RouteLinks links, SiteLayoutResult result, CancellationToken token)
    {
        var ids = await links.IdsAsync(name => db.TemplateSections.Where(x => !x.IsDeleted
            && x.template.FK_WebsiteID == websiteId && x.ContentConfig.Contains(name)).Select(x => x.Id), token);
        if (ids.Count == 0) return 0;
        var changed = new List<object>();
        foreach (var row in await db.TemplateSections.Where(x => ids.Contains(x.Id)).ToListAsync(token))
        {
            var config = links.Apply(row.ContentConfig) ?? "";
            if (config == row.ContentConfig) continue;
            RebaseSliders(result, row.Id, row.ContentConfig, config);
            row.ContentConfig = config;
            changed.Add(row);
        }
        return await SaveAsync(changed);
    }

    // 沒有匯入指紋的內容：跑馬燈、廣告、HTML 區塊、技術證書。
    private async Task<int> OthersAsync(long websiteId, RouteLinks links, CancellationToken token)
    {
        var changed = new List<object>();
        var marquees = await links.IdsAsync(name => db.Marquees.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && x.link.Contains(name)).Select(x => x.Id), token);
        foreach (var row in await db.Marquees.Where(x => marquees.Contains(x.Id)).ToListAsync(token))
            if (links.Apply(row.link) is { } link && link != row.link) { row.link = link; changed.Add(row); }

        var ads = await links.IdsAsync(name => db.Advertise.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && (x.Html!.Contains(name) || x.SaveHtml!.Contains(name) || x.Link!.Contains(name))).Select(x => x.Id), token);
        foreach (var row in await db.Advertise.Where(x => ads.Contains(x.Id)).ToListAsync(token))
        {
            var (html, save, link) = (links.Apply(row.Html), links.Apply(row.SaveHtml), links.Apply(row.Link));
            if (html == row.Html && save == row.SaveHtml && link == row.Link) continue;
            (row.Html, row.SaveHtml, row.Link) = (html, save, link);
            changed.Add(row);
        }

        var blocks = await links.IdsAsync(name => db.Html_Contents.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted
            && (x.Html!.Contains(name) || x.Link!.Contains(name))).Select(x => x.Id), token);
        foreach (var row in await db.Html_Contents.Where(x => blocks.Contains(x.Id)).ToListAsync(token))
        {
            var (html, link) = (links.Apply(row.Html), links.Apply(row.Link));
            if (html == row.Html && link == row.Link) continue;
            (row.Html, row.Link) = (html, link);
            changed.Add(row);
        }

        var certificates = await links.IdsAsync(name => db.TechnicalCertificates.Where(x => x.FK_WebsiteId == websiteId
            && !x.IsDeleted && (x.Html.Contains(name) || x.SaveHtml!.Contains(name))).Select(x => x.Id), token);
        foreach (var row in await db.TechnicalCertificates.Where(x => certificates.Contains(x.Id)).ToListAsync(token))
        {
            var (html, save) = (links.Apply(row.Html) ?? "", links.Apply(row.SaveHtml));
            if (html == row.Html && save == row.SaveHtml) continue;
            (row.Html, row.SaveHtml) = (html, save);
            changed.Add(row);
        }

        var sharedTables = await links.IdsAsync(name => db.SharedTables.Where(x => x.FK_WebsiteId == websiteId
            && !x.IsDeleted && (x.Html!.Contains(name) || x.SaveHtml!.Contains(name))).Select(x => x.Id), token);
        foreach (var row in await db.SharedTables.Where(x => sharedTables.Contains(x.Id)).ToListAsync(token))
        {
            var (html, save) = (links.Apply(row.Html), links.Apply(row.SaveHtml));
            if (html == row.Html && save == row.SaveHtml) continue;
            (row.Html, row.SaveHtml) = (html, save);
            changed.Add(row);
        }
        return await SaveAsync(changed);
    }

    private async Task<int> SaveAsync(List<object> changed)
    {
        if (changed.Count > 0) await user.SaveChanges(changed);
        return changed.Count;
    }

    private static (string Hash, string Draft) Snapshot(string? html, string? css, string? saveHtml, string? saveCss) =>
        (SiteCrawlFingerprint.ComputeWritten(html, css), SiteCrawlFingerprint.ComputeWritten(saveHtml, saveCss));

    private static void Rebase(SiteLayoutResult result, string prefix, long id, (string Hash, string Draft) before,
        (string Hash, string Draft) after) =>
        result.ImportState?.RebaseWritten(prefix, id, before.Hash, after.Hash, before.Draft, after.Draft);

    private static void RebaseSliders(SiteLayoutResult result, long headerId, string before, string after)
    {
        if (result.ImportState is not { } state) return;
        var old = ReadSliders(before);
        var now = ReadSliders(after);
        if (old == null || now == null || old.Count != now.Count) return;
        for (var index = 0; index < old.Count; index++)
        {
            if (old[index].Link == now[index].Link || string.IsNullOrEmpty(old[index].DesktopImage)) continue;
            state.RebaseWritten("Slider|", headerId, SiteCrawlFingerprint.ComputeWritten(old[index].Link, null),
                SiteCrawlFingerprint.ComputeWritten(now[index].Link, null), desktopImage: old[index].DesktopImage);
        }
    }

    private static List<SliderDto>? ReadSliders(string config)
    {
        try
        {
            return string.IsNullOrWhiteSpace(config) ? null : JsonConvert.DeserializeObject<HeaderContentConfigDto>(config)?.Sliders;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // 舊名稱 → 新名稱的網址改寫；全部改名一次比對完，避免 A→B、B→C 時 A 被連換兩次。
    // 中文等名稱在 HTML 裡可能是百分比編碼，兩種寫法都比對，換成同樣寫法的新名稱。
    private sealed class RouteLinks
    {
        private readonly Regex pattern;
        private readonly Dictionary<string, string> replacements = new(StringComparer.OrdinalIgnoreCase);
        internal IReadOnlyList<string> Needles { get; }

        internal RouteLinks(string? orgName, IReadOnlyList<(string Old, string New)> renames)
        {
            foreach (var (oldName, newName) in renames)
            {
                replacements.TryAdd(oldName, newName);
                // 選單改成文章時新網址有多段（列表/article/編號），斜線不能編碼。
                replacements.TryAdd(Uri.EscapeDataString(oldName), string.Join('/', newName.Split('/').Select(Uri.EscapeDataString)));
            }
            Needles = [.. replacements.Keys];
            var names = string.Join("|", replacements.Keys.OrderByDescending(name => name.Length).Select(Regex.Escape));
            // 前面必須是 /站台/（沒有站台名稱時是引號、括號、等號後面的 /），後面必須是網址分隔字元或結尾。
            var prefix = string.IsNullOrEmpty(orgName)
                ? @"(?<=(?:[""'(=\s]|\\"")/)"
                : $"(?<=/{Regex.Escape(orgName)}/)";
            pattern = new Regex($@"{prefix}(?:{names})(?=[/""'?#<>\s)&\\]|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        }

        internal string? Apply(string? value) =>
            string.IsNullOrEmpty(value) ? value : pattern.Replace(value, match => replacements[match.Value]);

        internal async Task<HashSet<long>> IdsAsync(Func<string, IQueryable<long>> query, CancellationToken token)
        {
            var ids = new HashSet<long>();
            foreach (var needle in Needles) ids.UnionWith(await query(needle).ToListAsync(token));
            return ids;
        }
    }
}
