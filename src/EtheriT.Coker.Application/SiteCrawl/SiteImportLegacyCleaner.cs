using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

// 異動帳上線前的匯入沒有記錄新建了什麼，用匯入對照（import-state.json）加上「建立時間落在匯入任務期間、
// 建立者就是匯入的人」推測。推測不出來的列給使用者決定。被匯入蓋掉的原內容沒有備份，無法還原。
public sealed class SiteImportLegacyCleaner(CokerDbContext db)
{
    private const int QuerySize = 500;
    private const string EditedReason = "匯入後有人修改過";
    private const string UnsureReason = "無法確認是匯入時新建的，可能是網站原有的資料";
    // 任務結束與最後一筆存檔的時間可能差一點點。
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(1);

    private sealed record Window(DateTime Start, DateTime End, long UserId);

    internal async Task AddAsync(SiteImportPlan plan, long websiteId, string stateJson, CancellationToken token)
    {
        if (SiteCrawlStateStore.Parse(stateJson) is not { } state) return;
        var windows = await ReadWindowsAsync(websiteId, token);
        ILookup<long, SiteCrawlStateItem> Items(string kind) => state.Items
            .Where(x => x.Key.StartsWith(kind + "|", StringComparison.Ordinal)).Select(x => x.Value).ToLookup(x => x.NewId);

        var menus = Items("Menu");
        foreach (var menu in await db.WebMenus.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted).ToListAsync(token))
        {
            var created = IsCreated(menu, windows);
            // 下拉上層、外部連結沒有來源頁，不在對照裡，靠建立時間找。
            if (menus.Contains(menu.Id) || created)
                AddDelete(plan, menu, created, IsEdited(menus[menu.Id], menu.Title, menu.Html, menu.Css, menu.SaveHtml, menu.SaveCss));
        }
        var articles = Items("Article");
        foreach (var ids in articles.Select(x => x.Key).Chunk(QuerySize))
            foreach (var article in await db.Article
                .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && ids.Contains(x.Id)).ToListAsync(token))
                AddDelete(plan, article, IsCreated(article, windows),
                    IsEdited(articles[article.Id], article.Title, article.Html, article.Css, article.SaveHtml, article.SaveCss));
        var products = Items("Product");
        foreach (var ids in products.Select(x => x.Key).Chunk(QuerySize))
            foreach (var product in await db.Prods
                .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && ids.Contains(x.Id)).ToListAsync(token))
                AddDelete(plan, product, IsCreated(product, windows),
                    IsEdited(products[product.Id], product.Title, product.Html, product.Css, product.SaveHtml, product.SaveCss));
        var marquees = Items("Marquee");
        var marqueeIds = marquees.Select(x => x.Key).ToList();
        foreach (var marquee in await db.Marquees
            .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && marqueeIds.Contains(x.Id)).ToListAsync(token))
            AddDelete(plan, marquee, IsCreated(marquee, windows),
                marquees[marquee.Id].All(x => x.WrittenTitle != null && x.WrittenTitle != marquee.title));

        await AddSlidersAsync(plan, websiteId, Items("Slider"), windows, token);
        await AddFootersAsync(plan, websiteId, Items("Footer"), token);
        await AddLogoAsync(plan, websiteId, windows, token);
        await AddDependentsAsync(plan, websiteId, windows, token);
    }

    // 匯入期間由匯入的人建立、還沒刪除的檔案（下載的圖片與附件）。還有人用的由資源回收桶批次移入時略過。
    internal async Task<List<long>> ImportedFileIdsAsync(long websiteId, CancellationToken token)
    {
        var windows = await ReadWindowsAsync(websiteId, token);
        if (windows.Count == 0) return [];
        var userIds = windows.Select(x => x.UserId).Distinct().ToList();
        var start = windows.Min(x => x.Start);
        return (await db.FileUploads.AsNoTracking()
                .Where(x => x.FK_WebsiteId == websiteId && userIds.Contains(x.CreatorUserId) && x.CreationTime >= start)
                .ToListAsync(token))
            .Where(x => IsCreated(x, windows)).Select(x => x.Id).ToList();
    }

    private async Task<List<Window>> ReadWindowsAsync(long websiteId, CancellationToken token) =>
        (await db.BackgroundTasks.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.FK_WebsiteId == websiteId && x.Type == BackgroundTaskTypeEnum.SiteCrawl && x.StartTime != null
                && (x.ResultJson == null || !x.ResultJson.Contains("\"mode\":\"detect\"")))
            .Select(x => new { Start = x.StartTime!.Value, End = x.CompletionTime ?? x.LastModificationTime, x.FK_UserId }).ToListAsync(token))
        .Select(x => new Window(x.Start, (x.End ?? x.Start) + Tolerance, x.FK_UserId)).ToList();

    private static bool IsCreated(FullAuditedEntity entity, List<Window> windows) =>
        windows.Any(x => entity.CreatorUserId == x.UserId && entity.CreationTime >= x.Start && entity.CreationTime <= x.End);

    private static void AddDelete(SiteImportPlan plan, FullAuditedEntity entity, bool created, bool edited)
    {
        // 異動帳上線後又更新過的，是否改過以異動帳為準（對照的指紋是更新前的）。
        var recorded = plan.Targets.ContainsKey(SiteImportTarget.KeyOf(entity.GetType(), entity.Id));
        var target = plan.Add(entity);
        target.Delete = true;
        target.Values.Clear();
        if (!recorded && edited) target.AskReason = EditedReason;
        if (!created) target.AskReason = UnsureReason;
    }

    private static bool IsEdited(IEnumerable<SiteCrawlStateItem> known, string? title, string? html, string? css,
        string? saveHtml, string? saveCss)
    {
        var empty = new SiteCrawlContentSnapshot(html, css, saveHtml, saveCss).IsEmpty;
        var items = known.ToList();
        if (items.Count == 0) return !empty;
        var hash = SiteCrawlFingerprint.ComputeWritten(html, css);
        var draft = SiteCrawlFingerprint.ComputeWritten(saveHtml, saveCss);
        // 同一筆可能對到多個舊站網址，有一個相符就算沒改過。
        return !items.Any(x => (x.WrittenTitle == null || x.WrittenTitle == title)
            && (x.WrittenHash == null ? empty : x.WrittenHash == hash)
            && (x.WrittenDraftHash == null || x.WrittenDraftHash == draft));
    }

    // 版頭可能有網站原本的輪播，只移除圖片是匯入時上傳的那幾張。
    private async Task AddSlidersAsync(SiteImportPlan plan, long websiteId, ILookup<long, SiteCrawlStateItem> sliders,
        List<Window> windows, CancellationToken token)
    {
        var ids = sliders.Select(x => x.Key).ToList();
        foreach (var section in await db.TemplateSections
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted && x.template.FK_WebsiteID == websiteId).ToListAsync(token))
        {
            var images = await ImportedFilesAsync(websiteId, sliders[section.Id].Select(x => x.DesktopImage).OfType<string>().ToList(), windows, token);
            var content = plan.Find<M.TemplateSections>(section.Id)?.Values.GetValueOrDefault(nameof(section.ContentConfig)) as string
                ?? section.ContentConfig;
            if (images.Count == 0 || string.IsNullOrWhiteSpace(content)) continue;
            var config = JObject.Parse(content);
            if (config.GetValue("Sliders", StringComparison.OrdinalIgnoreCase) is not JArray list) continue;
            var removed = list.OfType<JObject>().Where(x =>
                (string?)x.GetValue("DesktopImage", StringComparison.OrdinalIgnoreCase) is { } image && images.Contains(image)).ToList();
            if (removed.Count == 0) continue;
            foreach (var slider in removed) slider.Remove();
            plan.Add(section).Values[nameof(section.ContentConfig)] = config.ToString(Formatting.None);
        }
    }

    private async Task AddFootersAsync(SiteImportPlan plan, long websiteId, ILookup<long, SiteCrawlStateItem> footers, CancellationToken token)
    {
        var ids = footers.Select(x => x.Key).ToList();
        foreach (var footer in await db.FooterTemplates.Where(x => ids.Contains(x.Id) && !x.IsDeleted
            && x.templateSections.template.FK_WebsiteID == websiteId).ToListAsync(token))
        {
            if (new SiteCrawlContentSnapshot(footer.html, footer.css, footer.saveHtml, footer.saveCss).IsEmpty) continue;
            var recorded = plan.Find<M.FooterTemplate>(footer.Id) != null;
            var target = plan.Add(footer);
            foreach (var name in new[] { nameof(footer.html), nameof(footer.css), nameof(footer.saveHtml), nameof(footer.saveCss) })
                target.Values[name] = "";
            if (!recorded && IsEdited(footers[footer.Id].Select(x => x with { WrittenTitle = null }), null,
                footer.html, footer.css, footer.saveHtml, footer.saveCss))
                target.AskReason = EditedReason;
        }
    }

    private async Task AddLogoAsync(SiteImportPlan plan, long websiteId, List<Window> windows, CancellationToken token)
    {
        var website = await db.Websites.SingleAsync(x => x.Id == websiteId, token);
        if (string.IsNullOrEmpty(website.Logo) || (await ImportedFilesAsync(websiteId, [website.Logo], windows, token)).Count == 0) return;
        plan.Add(website).Values[nameof(website.Logo)] = null;
        foreach (var bind in await db.FileBinds
            .Where(x => x.Sid == websiteId && !x.IsDeleted && x.type == (int)FileBindTypeEnum.網站Logo).ToListAsync(token))
            if (IsCreated(bind, windows)) plan.Add(bind).Delete = true;
    }

    private async Task<HashSet<string>> ImportedFilesAsync(long websiteId, List<string> files, List<Window> windows, CancellationToken token) =>
        (await db.FileUploads.AsNoTracking().Where(x => x.FK_WebsiteId == websiteId && x.DownloadFileName != null
            && files.Contains(x.DownloadFileName)).ToListAsync(token))
        .Where(x => IsCreated(x, windows)).Select(x => x.DownloadFileName!).ToHashSet(StringComparer.OrdinalIgnoreCase);

    // 匯入期間建立的標籤、目錄、綁定，以及要刪的文章／商品底下的附屬資料。還有人用的由 SiteImportPlan 保留。
    private async Task AddDependentsAsync(SiteImportPlan plan, long websiteId, List<Window> windows, CancellationToken token)
    {
        foreach (var tag in await db.Tags.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted).ToListAsync(token))
            if (IsCreated(tag, windows)) plan.Add(tag).Delete = true;
        foreach (var directory in await db.Directory.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted).ToListAsync(token))
            if (IsCreated(directory, windows)) plan.Add(directory).Delete = true;

        var articleIds = plan.Of<M.Article>().Where(x => x.Delete).Select(x => x.Entity.Id).ToHashSet();
        var productIds = plan.Of<M.Prod>().Where(x => x.Delete).Select(x => x.Entity.Id).ToHashSet();
        foreach (var bind in await db.Tag_Associates.Where(x => !x.IsDeleted && x.Tag!.FK_WebsiteId == websiteId).ToListAsync(token))
            if (IsCreated(bind, windows)
                || bind.Type == TagAssociateTypeEnum.文章 && articleIds.Contains(bind.FK_AId)
                || bind.Type == TagAssociateTypeEnum.商品 && productIds.Contains(bind.FK_AId))
                plan.Add(bind).Delete = true;
        foreach (var ids in articleIds.Chunk(QuerySize))
            foreach (var file in await db.FileBinds.Where(x => !x.IsDeleted && ids.Contains(x.Sid)
                && (x.type == (int)FileBindTypeEnum.文章管理 || x.type == (int)FileBindTypeEnum.文章檔案)).ToListAsync(token))
                plan.Add(file).Delete = true;
        foreach (var ids in productIds.Chunk(QuerySize))
        {
            foreach (var file in await db.FileBinds.Where(x => !x.IsDeleted && ids.Contains(x.Sid)
                && (x.type == (int)FileBindTypeEnum.產品 || x.type == (int)FileBindTypeEnum.產品檔案)).ToListAsync(token))
                plan.Add(file).Delete = true;
            foreach (var stock in await db.Prod_Stocks.Where(x => !x.IsDeleted && ids.Contains(x.FK_Pid)).ToListAsync(token))
                plan.Add(stock).Delete = true;
        }
    }
}
