using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

internal sealed class OldUrlBatch
{
    private readonly Dictionary<string, SiteOldUrl> pending = new();
    private int menus;

    private readonly HashSet<Uri> reused = [];
    internal bool Ready => pending.Count + reused.Count >= 200;

    // 未變更的內容不會進入下載流程，從本次讀到的網址找既有檔案。
    internal void ReuseFiles(HtmlNode? node, Uri page, string? cover = null)
    {
        void Collect(string? source)
        {
            if (!string.IsNullOrWhiteSpace(source) && !source.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                && Uri.TryCreate(page, HtmlEntity.DeEntitize(source), out var url) && SiteCrawlHttp.IsAllowed(url, page.IdnHost))
                reused.Add(url);
        }
        Collect(cover);
        if (node == null) return;
        foreach (var child in node.DescendantsAndSelf())
        {
            if (child.Name == "img") Collect(SiteCrawlHtml.ImageSource(child));
            if (child.Name == "a") Collect(child.GetAttributeValue("href", ""));
        }
    }

    internal void File(Uri url, long? id)
    {
        if (id is > 0) Add(url, OldUrlKind.File, id.Value, null);
    }

    internal void Detail(Uri url, bool product, long id, long? list) =>
        Add(url, product ? OldUrlKind.Product : OldUrlKind.Article, id, list);

    private void Add(Uri url, OldUrlKind kind, long id, long? list)
    {
        if (url.Scheme is not ("http" or "https")) return;
        var key = OldUrlRedirect.Key(url);
        var hash = OldUrlRedirect.Hash(key);
        pending[hash] = new SiteOldUrl
        {
            OriginalUrl = url.AbsoluteUri, MatchKey = key, Hash = hash, Kind = kind, TargetId = id, ListMenuId = list,
            DetailHash = kind is OldUrlKind.Article or OldUrlKind.Product ? OldUrlRedirect.DetailHash(url) : null
        };
    }

    internal async Task FlushAsync(CokerDbContext db, LoginUserData user, long site, SiteLayoutResult result, bool force)
    {
        while (menus < result.ImportedMenus.Count)
        {
            var menu = result.ImportedMenus[menus++];
            if (Uri.TryCreate(menu.SourceUrl, UriKind.Absolute, out var url))
                Add(url, OldUrlKind.Menu, menu.Id, null);
        }
        if (!force && !Ready || pending.Count + reused.Count == 0) return;
        var host = new Uri(result.SourceUrl!).IdnHost;
        foreach (var urls in reused.Where(x => SiteCrawlHttp.IsAllowed(x, host)).Chunk(200))
        {
            var sources = urls.ToLookup(x => FileUploadAppService.CreateCanvasImageSourceKey(site, x.AbsoluteUri));
            var keys = sources.Select(x => x.Key).ToArray();
            var files = await db.FileUploads.Where(x => x.FK_WebsiteId == site && !x.IsDeleted && keys.Contains(x.GuidKey))
                .Select(x => new { x.GuidKey, x.Id }).ToListAsync();
            foreach (var group in files.GroupBy(x => x.GuidKey))
                foreach (var url in sources[group.Key])
                    File(url, group.Max(x => x.Id));
        }
        reused.Clear();
        var userId = await user.GetUserId();
        foreach (var batch in pending.Values.Where(x => SiteCrawlHttp.IsAllowed(new Uri(x.OriginalUrl), host)).Chunk(200))
        {
            var hashes = batch.Select(x => x.Hash).ToArray();
            var saved = await db.SiteOldUrls.IgnoreQueryFilters().Where(x => x.FK_WebsiteId == site && hashes.Contains(x.Hash) && (!x.IsDeleted || x.IsManual))
                .ToListAsync();
            var existing = saved.Where(x => !x.IsDeleted).ToDictionary(x => x.Hash);
            var valid = await OldUrlRedirect.ExistingTargetsAsync(db, site, batch.Concat(saved.Where(x => x.IsManual)), CancellationToken.None);
            // 人工新增或刪除過的以人工為準；目的地已刪除時失效，由這次匯入接手。
            var manual = saved.Where(x => x.IsManual && valid.Contains((x.Kind, x.TargetId)) && (!x.IsDeleted || !existing.ContainsKey(x.Hash)))
                .Select(x => x.Hash).ToHashSet();
            foreach (var item in batch)
            {
                if (manual.Contains(item.Hash) || !valid.Contains((item.Kind, item.TargetId))) continue;
                if (!existing.TryGetValue(item.Hash, out var row))
                {
                    row = new SiteOldUrl { FK_WebsiteId = site, Hash = item.Hash, MatchKey = item.MatchKey };
                    db.SiteOldUrls.Add(row);
                }
                if (row.MatchKey != item.MatchKey) throw new InvalidOperationException("舊網址雜湊衝突。");
                row.Kind = item.Kind;
                row.TargetId = item.TargetId;
                row.ListMenuId = item.ListMenuId;
                row.OriginalUrl = item.OriginalUrl;
                row.DetailHash = item.DetailHash;
                row.IsManual = false;
                db.Entry(row).DetectChanges();
                user.setOptionParameter(row, userId);
            }
            await db.SaveChangesAsync();
        }
        pending.Clear();
    }
}
