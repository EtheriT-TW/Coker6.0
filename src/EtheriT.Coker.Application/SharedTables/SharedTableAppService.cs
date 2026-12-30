using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType.Processor;
using EtheriT.Coker.Application.Shared.Dto.Processor;
using EtheriT.Coker.Application.Shared.Dto.SharedTables;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace EtheriT.Coker.Application.SharedTables;

/// <summary>我的表格：清單、草稿、發布、改名、刪除與使用位置。</summary>
public sealed class SharedTableAppService(
    CokerDbContext db,
    LoginUserData user,
    StringHandler strings,
    IFileUploadAppService files,
    IHtmlProcessor processor,
    IHtmlSanitizeService sanitizer,
    IFileReferenceWriter references)
{
    private const int MaxHtmlLength = 4_000_000;
    private sealed class SharedTableException(string message) : Exception(message);

    public async Task<List<SharedTableItemDto>> GetListAsync()
    {
        var websiteId = await user.GetWebsiteId();
        return await Tables(websiteId).AsNoTracking()
            .OrderByDescending(table => table.LastModificationTime ?? table.CreationTime).ThenByDescending(table => table.Id)
            .Select(table => new SharedTableItemDto
            {
                Key = table.Key,
                Title = table.Title,
                IsPublished = table.PublishedTime != null,
                HasDraft = table.HasDraft,
                ModifiedTime = table.LastModificationTime ?? table.CreationTime
            }).ToListAsync();
    }

    public async Task<SharedTableDto?> GetAsync(Guid key)
    {
        var websiteId = await user.GetWebsiteId();
        var table = await Tables(websiteId).AsNoTracking().FirstOrDefaultAsync(item => item.Key == key);
        return table == null ? null : new SharedTableDto
        {
            Key = table.Key,
            Title = table.Title,
            IsPublished = table.PublishedTime != null,
            HasDraft = table.HasDraft,
            ModifiedTime = table.LastModificationTime ?? table.CreationTime,
            Html = strings.HtmlDecode(table.SaveHtml),
            Css = SharedTableContent.CleanStyle(table.SaveCss)
        };
    }

    public async Task<List<SharedTableUsageDto>> GetUsageAsync(Guid key)
    {
        var websiteId = await user.GetWebsiteId();
        return await Tables(websiteId).AnyAsync(table => table.Key == key) ? await FindUsageAsync(websiteId, key) : [];
    }

    public Task<ResponseMessageDto> SaveAsync(SharedTableSaveDto input) => RunAsync(
        new { input.Key, input.Title, input.Publish }, async (websiteId, response) =>
    {
        var title = await CheckTitleAsync(websiteId, input.Title, input.Key);
        if ((input.Html?.Length ?? 0) > MaxHtmlLength) throw new SharedTableException("表格太大，請分成幾個表格。");
        var html = SharedTableContent.CleanHtml(processor, input.Html) ?? throw new SharedTableException("表格沒有內容。");
        html = (await files.NormalizeInlineImagesAsync(html, "")).Html ?? "";

        var table = input.Key is { } key ? await FindAsync(websiteId, key) : new SharedTable { FK_WebsiteId = websiteId, Key = Guid.NewGuid() };
        if (table.Id == 0) db.SharedTables.Add(table);
        table.Title = title;
        table.SaveHtml = strings.HtmlEncode(html);
        table.SaveCss = SharedTableContent.CleanStyle(input.Css);
        table.HasDraft = true;
        await user.SaveChanges(table);
        // 發布失敗時草稿已經存好，畫面要知道是哪一筆才不會重複新增。
        response.Object = new { key = table.Key };
        var userId = await user.GetUserId();
        await references.ReplaceSourceReferencesAsync(websiteId, Source(table, "Draft", ("SaveHtml", table.SaveHtml)), userId);
        if (!input.Publish) return;

        var published = processor.RemoveNode(html, ".backstageType");
        published = processor.SetAttr(published, "[target='_blank']", "rel", "noopener noreferrer");
        published = strings.ResolveFrontUploadPath(published, await user.GetWebsiteOrgName());
        var sanitized = await sanitizer.EnsurePublicContentAsync(new HtmlSanitizeInput
        {
            WebsiteId = websiteId,
            SourceType = HtmlSanitizeSourceType.我的表格,
            SourceId = table.Id,
            ContentKey = "Published",
            SanitizePolicy = "PublicHtml",
            Html = published,
            Css = "",
            Force = true
        });
        table.Html = strings.HtmlEncode(sanitized.Html);
        table.Css = table.SaveCss;
        table.PublishedTime = DateTime.Now;
        table.HasDraft = false;
        await user.SaveChanges(table);
        await references.ReplaceSourceReferencesAsync(websiteId, Source(table, "Published", ("Html", table.Html)), userId);
        await UpdatePageTextAsync(websiteId, table.Key);
    });

    public Task<ResponseMessageDto> RenameAsync(SharedTableRenameDto input) => RunAsync(input, async (websiteId, _) =>
    {
        var title = await CheckTitleAsync(websiteId, input.Title, input.Key);
        var table = await FindAsync(websiteId, input.Key);
        table.Title = title;
        await user.SaveChanges(table);
    });

    public Task<ResponseMessageDto> DeleteAsync(Guid key) => RunAsync(new { key }, async (websiteId, _) =>
    {
        var table = await FindAsync(websiteId, key);
        var usage = await FindUsageAsync(websiteId, key);
        if (usage.Count > 0) throw new SharedTableException($"還有 {usage.Count} 個地方在使用，請先從頁面移除。");
        table.IsDeleted = true;
        await user.SaveChanges(table);
        var userId = await user.GetUserId();
        foreach (var state in new[] { "Draft", "Published" })
            await references.ReplaceSourceReferencesAsync(websiteId, Source(table, state), userId);
    });

    private IQueryable<SharedTable> Tables(long websiteId) =>
        db.SharedTables.Where(table => table.FK_WebsiteId == websiteId && !table.IsDeleted);

    private async Task<SharedTable> FindAsync(long websiteId, Guid key) =>
        await Tables(websiteId).FirstOrDefaultAsync(table => table.Key == key) ?? throw new SharedTableException("找不到這個表格，可能已被刪除。");

    private async Task<string> CheckTitleAsync(long websiteId, string? value, Guid? key)
    {
        var title = (value ?? "").Trim();
        if (title.Length == 0) throw new SharedTableException("請輸入表格名稱。");
        if (title.Length > 100) throw new SharedTableException("表格名稱最多 100 個字。");
        if (await Tables(websiteId).AnyAsync(table => table.Title == title && table.Key != key))
            throw new SharedTableException("已經有同名的表格，請換一個名稱。");
        return title;
    }

    private async Task<List<SharedTableUsageDto>> FindUsageAsync(long websiteId, Guid key)
    {
        var text = key.ToString("D");
        var result = new List<SharedTableUsageDto>();
        void Add(string type, string source, IEnumerable<(long Id, string? Title, bool Published)> rows) => result.AddRange(rows
            .Select(row => new SharedTableUsageDto { Type = type, Source = source, Id = row.Id, Title = row.Title ?? "", IsPublished = row.Published }));

        Add("頁面", "WebMenu", (await db.WebMenus.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && (x.Html!.Contains(text) || x.SaveHtml!.Contains(text)))
            .Select(x => new { x.Id, x.Title, Published = x.Html != null && x.Html.Contains(text) }).ToListAsync()).Select(x => ((long)x.Id, x.Title, x.Published)));
        Add("文章", "Article", (await db.Article.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && (x.Html!.Contains(text) || x.SaveHtml!.Contains(text)))
            .Select(x => new { x.Id, x.Title, Published = x.Html != null && x.Html.Contains(text) }).ToListAsync()).Select(x => ((long)x.Id, x.Title, x.Published)));
        Add("商品", "Product", (await db.Prods.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && (x.Html!.Contains(text) || x.SaveHtml!.Contains(text)))
            .Select(x => new { x.Id, x.Title, Published = x.Html != null && x.Html.Contains(text) }).ToListAsync()).Select(x => ((long)x.Id, (string?)x.Title, x.Published)));
        Add("廣告", "Advertise", (await db.Advertise.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && (x.Html!.Contains(text) || x.SaveHtml!.Contains(text)))
            .Select(x => new { x.Id, x.Title, Published = x.Html != null && x.Html.Contains(text) }).ToListAsync()).Select(x => ((long)x.Id, x.Title, x.Published)));
        var footers = await (from footer in db.FooterTemplates.AsNoTracking()
                             join section in db.TemplateSections.AsNoTracking() on footer.FK_TemplateSectionsId equals section.Id
                             join template in db.Templates.AsNoTracking() on section.FK_TemplateID equals template.Id
                             where template.FK_WebsiteID == websiteId && !footer.IsDeleted && !section.IsDeleted && !template.IsDeleted
                                 && (footer.html!.Contains(text) || footer.saveHtml!.Contains(text))
                             select new { footer.Id, Published = footer.html != null && footer.html.Contains(text) }).ToListAsync();
        Add("頁尾", "TemplateFooter", footers.Select(x => ((long)x.Id, (string?)"網站頁尾", x.Published)));
        return result;
    }

    // 頁面沒有重新發布，但看得到的文字變了；不改頁面的修改時間。
    private async Task UpdatePageTextAsync(long websiteId, Guid key)
    {
        var text = key.ToString("D");
        async Task<string> Read(string? html) => await SharedTableContent.WithTableTextAsync(
            db, processor, websiteId, html, SharedTableContent.TextOf(processor, html));
        foreach (var row in await db.WebMenus.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && x.Html!.Contains(text)).ToListAsync())
            row.PageText = await Read(row.Html);
        foreach (var row in await db.Article.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && x.Html!.Contains(text)).ToListAsync())
            row.PageText = await Read(row.Html);
        foreach (var row in await db.Prods.Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && x.Html!.Contains(text)).ToListAsync())
            row.PageText = await Read(row.Html);
        await db.SaveChangesAsync();
    }

    private static FileReferenceSource Source(SharedTable table, string state, params (string Name, string? Value)[] fields) =>
        new("SharedTable", table.Id, state, fields.ToDictionary(field => field.Name, field => field.Value));

    private async Task<ResponseMessageDto> RunAsync(object log, Func<long, ResponseMessageDto, Task> action)
    {
        var response = new ResponseMessageDto();
        try
        {
            var websiteId = await user.GetWebsiteId();
            if (websiteId <= 0) throw new SharedTableException("請重新登入。");
            await action(websiteId, response);
            response.Success = true;
        }
        catch (Exception ex)
        {
            response.Error = ex.Message;
        }
        finally
        {
            await user.SetLogs(JsonConvert.SerializeObject(log), JsonConvert.SerializeObject(response));
        }
        return response;
    }
}
