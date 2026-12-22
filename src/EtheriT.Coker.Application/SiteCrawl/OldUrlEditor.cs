using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.SiteCrawl;

// NewUrl 為 null＝目的地下架或不在上架期間，前台會回 404。
public sealed record OldUrlItem(string Id, string OldUrl, string? NewUrl);
// Warning：已經新增，但前台會先走其他設定，不一定會跳轉。
public sealed record OldUrlSaveResult(string? Error, string? Warning = null);

// 編輯畫面底下的舊網址對照：列出、新增、刪除單一頁面、文章、商品或檔案的舊網址。
public sealed class OldUrlEditor(CokerDbContext db, LoginUserData user, SiteCrawlStateStore states, BackgroundTaskService tasks)
{
    public const int MaxUrlLength = 2048;
    private const string Importing = "網站匯入任務處理中，請等任務完成後再試。";
    private const string Missing = "這個舊網址已經不在這裡，請重新整理後確認。";

    // null＝這個站台沒有匯入過，或資料不存在，不顯示這個區塊。
    public async Task<IReadOnlyList<OldUrlItem>?> ListAsync(long site, OldUrlKind kind, long targetId, CancellationToken token)
    {
        if (await SourceAsync(site, token) == null || !await ExistsAsync(site, kind, targetId, token)) return null;
        var rows = await Active(site).AsNoTracking().Where(x => x.Kind == kind && x.TargetId == targetId).OrderBy(x => x.Id).ToListAsync(token);
        // 同一筆資料的新網址只會因列表不同而不同。
        var destinations = new Dictionary<long, string?>();
        foreach (var row in rows.DistinctBy(x => x.ListMenuId))
            destinations[row.ListMenuId ?? 0] = await OldUrlRedirect.DestinationAsync(db, site, row, token);
        return rows.Select(x => new OldUrlItem(x.Id.ToString(), x.OriginalUrl, destinations[x.ListMenuId ?? 0])).ToList();
    }

    // replaceId 有值＝編輯：改成新的舊網址，原本那筆視為人工刪除。
    public async Task<OldUrlSaveResult> SaveAsync(long site, OldUrlKind kind, long targetId, string? input, long? replaceId,
        CancellationToken token)
    {
        if (await SourceAsync(site, token) is not { } source || !await ExistsAsync(site, kind, targetId, token))
            return new("找不到要設定的資料，請重新整理後再試。");
        if (await tasks.HasActiveSiteCrawlAsync(site, token)) return new(Importing);
        if (Parse(input, source, out var url) is { } invalid) return new(invalid);

        SiteOldUrl? replaced = null;
        if (replaceId is { } id)
        {
            replaced = await Active(site).SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind && x.TargetId == targetId, token);
            if (replaced == null) return new(Missing);
        }
        var key = OldUrlRedirect.Key(url);
        var hash = OldUrlRedirect.Hash(key);
        var row = await Active(site).SingleOrDefaultAsync(x => x.Hash == hash, token);
        if (row != null && row == replaced)
            // 只改了大小寫或追蹤參數，仍是同一筆。
            replaced = null;
        else if (row != null)
        {
            if (row.Kind == kind && row.TargetId == targetId) return new("這裡已經有這個舊網址。");
            // 原本的目的地已刪除，沒有編輯畫面可以移除，直接改到這裡。
            if (await OwnerAsync(site, row, token) is { } owner)
                return new($"這個舊網址目前屬於{owner}，請先到那裡刪除，再新增到這裡。");
        }
        else
        {
            row = new SiteOldUrl { FK_WebsiteId = site, Hash = hash, MatchKey = key };
            db.SiteOldUrls.Add(row);
        }
        row.OriginalUrl = url.AbsoluteUri;
        row.Kind = kind;
        row.TargetId = targetId;
        row.ListMenuId = await Active(site).Where(x => x.Kind == kind && x.TargetId == targetId && x.ListMenuId != null)
            .OrderByDescending(x => x.Id).Select(x => x.ListMenuId).FirstOrDefaultAsync(token);
        // 只做完全比對，避免和匯入的寬鬆比對互相衝突。
        row.DetailHash = null;
        row.IsManual = true;
        var warning = await WarningAsync(site, url, token);
        try
        {
            if (replaced == null) await SaveRowsAsync(row);
            else
            {
                MarkDeleted(replaced);
                await SaveRowsAsync(row, replaced);
            }
        }
        // 同一時間有人新增了相同的舊網址（同站唯一索引）。
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await Active(site).AnyAsync(x => x.Hash == hash, token)) return new("這個舊網址剛剛已被新增，請重新整理後確認。");
            throw;
        }
        return new(null, warning);
    }

    public async Task<OldUrlSaveResult> DeleteAsync(long site, OldUrlKind kind, long targetId, long id, CancellationToken token)
    {
        if (await tasks.HasActiveSiteCrawlAsync(site, token)) return new(Importing);
        var row = await Active(site).SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind && x.TargetId == targetId, token);
        if (row == null) return new(Missing);
        MarkDeleted(row);
        await SaveRowsAsync(row);
        return new((string?)null);
    }

    private IQueryable<SiteOldUrl> Active(long site) => db.SiteOldUrls.Where(x => x.FK_WebsiteId == site && !x.IsDeleted);

    // 留下人工刪除的紀錄，重新匯入才不會又加回來。
    private static void MarkDeleted(SiteOldUrl row)
    {
        row.IsDeleted = true;
        row.IsManual = true;
    }

    private async Task SaveRowsAsync(params SiteOldUrl[] rows)
    {
        var userId = await user.GetUserId();
        foreach (var row in rows)
        {
            db.Entry(row).DetectChanges();
            user.setOptionParameter(row, userId);
        }
        await db.SaveChangesAsync();
    }

    // 清除匯入資料後沒有匯入紀錄，但人工新增的對照還在，改用現有對照的網域。
    private async Task<Uri?> SourceAsync(long site, CancellationToken token)
    {
        var org = await user.GetWebsiteOrgName(site);
        if (string.IsNullOrWhiteSpace(org)) return null;
        var url = await states.FindSourceUrlAsync(org, token)
            ?? await Active(site).OrderByDescending(x => x.Id).Select(x => x.OriginalUrl).FirstOrDefaultAsync(token);
        return Uri.TryCreate(url, UriKind.Absolute, out var source) ? source : null;
    }

    private async Task<bool> ExistsAsync(long site, OldUrlKind kind, long id, CancellationToken token) =>
        (await OldUrlRedirect.ExistingTargetsAsync(db, site, [new SiteOldUrl { Kind = kind, TargetId = id }], token)).Count > 0;

    private static string? Parse(string? input, Uri source, out Uri url)
    {
        url = source;
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text)) return "請輸入舊網址。";
        if (text.Length > MaxUrlLength) return "舊網址太長。";
        var isPath = text.StartsWith('/') && !text.StartsWith("//");
        if (!(isPath ? Uri.TryCreate(source, text, out var parsed) : Uri.TryCreate(text, UriKind.Absolute, out parsed))
            || parsed.Scheme is not ("http" or "https"))
            return "請輸入完整網址，或以 / 開頭的路徑，例如 /about.asp?id=3。";
        if (!SiteCrawlHttp.IsAllowed(parsed, source.IdnHost)) return $"只能輸入舊站 {source.IdnHost} 的網址。";
        url = new Uri(parsed.GetLeftPart(UriPartial.Query));
        if (!OldUrlRedirect.Eligible(HttpMethods.Get, PathString.FromUriComponent(url)))
            return "這個路徑由系統使用，不會跳轉。";
        return null;
    }

    private async Task<string?> OwnerAsync(long site, SiteOldUrl row, CancellationToken token)
    {
        var id = row.TargetId;
        var (label, titles) = row.Kind switch
        {
            OldUrlKind.Menu => ("頁面", db.WebMenus.Where(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted).Select(x => x.Title)),
            OldUrlKind.Article => ("文章", db.Article.Where(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted).Select(x => x.Title)),
            OldUrlKind.Product => ("商品", db.Prods.Where(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted).Select(x => x.Title)),
            _ => ("檔案", db.FileUploads.Where(x => x.FK_WebsiteId == site && x.Id == id && !x.IsDeleted).Select(x => x.OriginalFileName))
        };
        var found = await titles.ToListAsync(token);
        return found.Count == 0 ? null : $"{label}「{found[0]}」";
    }

    // 前台的順序是：跳頁選單 → 新站現有頁面（網址沒帶參數時）→ 舊網址對照。
    private async Task<string?> WarningAsync(long site, Uri url, CancellationToken token)
    {
        var key = OldUrlRedirect.Key(url);
        var pathOnly = OldUrlRedirect.Key(new Uri(url.GetLeftPart(UriPartial.Path)));
        var menus = await db.WebMenus.AsNoTracking().Where(x => x.FK_WebsiteId == site && !x.IsDeleted && !x.RemovedFromShelves
            && x.RouterName != null && x.RouterName != "").Select(x => new { x.RouterName, x.LinkUrl, x.PageType }).ToListAsync(token);
        var jumps = menus.Any(x => x.PageType == PageTypeEnum.跳頁 && !string.IsNullOrEmpty(x.LinkUrl) && x.RouterName.StartsWith('/')
            && Uri.TryCreate(url, x.RouterName, out var rule) && OldUrlRedirect.Key(rule) == (rule.Query.Length > 1 ? key : pathOnly));
        if (jumps) return "已儲存。但同一個路徑已設定「跳頁」選單，前台會先照跳頁設定走。";
        if (key != pathOnly) return null;

        var org = await user.GetWebsiteOrgName(site);
        var segments = Uri.UnescapeDataString(url.AbsolutePath).Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > 0 && string.Equals(segments[0], org, StringComparison.OrdinalIgnoreCase)) segments = segments[1..];
        var isPage = segments.Length == 0 || segments.Length == 1
            && menus.Any(x => string.Equals(x.RouterName, segments[0], StringComparison.OrdinalIgnoreCase));
        return isPage ? "已儲存。但新站已經有相同網址的頁面，訪客會直接看到那一頁，不會跳轉。" : null;
    }
}
