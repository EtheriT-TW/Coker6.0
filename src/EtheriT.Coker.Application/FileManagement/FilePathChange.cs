using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.FileManagement;

// 放在 namespace 內，Article 等名稱才會優先當成資料表，而不是同名的 namespace。
using EtheriT.Coker.Core.Models;

/// <summary>
/// 檔案或資料夾搬移、改名時，找出站內使用處，並把檔案紀錄與所有使用中的路徑換成新位置。
/// 讀取的內容欄位要與 <see cref="FileReferenceScanner"/> 相同。
/// </summary>
internal sealed class FilePathChange
{
    // 前台直接以這個位置提供網站圖示。
    private const string FixedIcon = "favicon.ico";
    // 一次搬多個檔案會同時送出多個要求，可能修改同一篇內容，必須依序處理才不會互相覆蓋。
    private static readonly ConcurrentDictionary<long, SemaphoreSlim> Gates = new();

    private readonly CokerDbContext db;
    private readonly long websiteId;
    private readonly string orgName;
    private readonly IReadOnlyList<FilePathRule> rules;
    // 只讀取可能提到這個檔案的內容。檔名中的英數字不受編碼影響，可以直接在資料庫比對。
    private readonly string token;
    private FilePathRewriter rewriter = null!;

    internal FilePathChange(CokerDbContext db, long websiteId, string orgName, IReadOnlyList<FilePathRule> rules)
    {
        this.db = db;
        this.websiteId = websiteId;
        this.orgName = orgName;
        this.rules = rules;
        var word = rules.Count == 1
            ? Regex.Matches(rules[0].OldPath.Split('/')[^1], "[A-Za-z0-9]+").Select(item => item.Value).MaxBy(item => item.Length)
            : null;
        token = word?.Length >= 4 ? word : "upload";
    }

    internal static string Normalize(string path) => path.Replace('\\', '/').Trim('/');

    /// <summary>找出使用處，不修改資料。</summary>
    internal async Task<(List<FileReferenceDetailDto> Usages, string? Blocked)> InspectAsync()
    {
        var files = await FindFilesAsync(track: false);
        await PrepareAsync();
        if (await FindFixedFileAsync() is { } fixedPath) return ([], FixedMessage(fixedPath));

        var usages = new List<FileReferenceDetailDto>();
        foreach (var edit in await FindTextsAsync(track: false))
        {
            if (TooLong(edit) is { } message) return ([], message);
            usages.Add(new() { SourceType = edit.SourceType, SourceId = edit.Entity.Id, SourceField = edit.Property.Name, OccurrenceCount = edit.Count });
        }
        foreach (var (file, path) in files)
            if (TooLong(file, nameof(FileUpload.DownloadFileName), "/upload/" + path) is { } message) return ([], message);

        var bindings = (await FindPathBindingsAsync(track: false))
            .Where(item => rewriter.Rewrite(item.MediaLink).Count + rewriter.Rewrite(item.AreaKey).Count > 0).ToList();
        foreach (var batch in files.Select(item => item.File.Id).Chunk(500))
        {
            bindings.AddRange(await db.FileBinds.AsNoTracking()
                .Where(item => item.FK_FileUploadId.HasValue && batch.Contains(item.FK_FileUploadId.Value)).ToListAsync());
            // 中圖、小圖沒有自己的使用紀錄，跟著原圖或原本的關聯使用。
            var parents = await db.FileBindMores.AsNoTracking()
                .Where(item => item.FK_FileUploadId.HasValue && batch.Contains(item.FK_FileUploadId.Value))
                .Select(item => item.FK_FileBindGuid).Distinct().ToListAsync();
            foreach (var keys in parents.Chunk(500))
            {
                bindings.AddRange(await db.FileBinds.AsNoTracking().Where(item => keys.Contains(item.Guid)).ToListAsync());
                bindings.AddRange(await (from upload in db.FileUploads.AsNoTracking()
                                         join binding in db.FileBinds.AsNoTracking() on (long?)upload.Id equals binding.FK_FileUploadId
                                         where upload.FK_WebsiteId == websiteId && keys.Contains(upload.GuidKey)
                                         select binding).ToListAsync());
            }
        }
        usages.AddRange(bindings.DistinctBy(item => item.Id).Select(item => new FileReferenceDetailDto
        {
            SourceType = FileManagementAppService.GetFileBindSourceType(item.type), SourceId = item.Sid,
            SourceState = "Binding", OccurrenceCount = 1
        }));
        return (usages, null);
    }

    /// <summary>更新所有路徑並執行搬移；資料儲存失敗時把檔案放回原位。</summary>
    /// <returns>站內更新了幾處路徑。</returns>
    internal async Task<int> ApplyAsync(long userId, Action move, Action undo)
    {
        var gate = Gates.GetOrAdd(websiteId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var now = DateTime.Now;
            var count = 0;
            void Stamp(AuditedEntity entity)
            {
                entity.LastModificationTime = now;
                entity.LastModifierUserId = userId;
            }

            var files = await FindFilesAsync(track: true);
            await PrepareAsync();
            if (await FindFixedFileAsync() is { } fixedPath) throw new InvalidOperationException(FixedMessage(fixedPath));

            foreach (var (file, path) in files)
            {
                var value = "/upload/" + path;
                if (TooLong(file, nameof(FileUpload.DownloadFileName), value) is { } message) throw new InvalidOperationException(message);
                file.DownloadFileName = value;
                Stamp(file);
            }
            foreach (var edit in await FindTextsAsync(track: true))
            {
                if (TooLong(edit) is { } message) throw new InvalidOperationException(message);
                edit.Property.SetValue(edit.Entity, edit.Text);
                count += edit.Count;
                // 使用中的版型以最後修改時間決定，只換路徑不能改變順序。
                if (edit.Entity is not Template) Stamp(edit.Entity);
            }
            foreach (var binding in await FindPathBindingsAsync(track: true))
            {
                var link = rewriter.Rewrite(binding.MediaLink);
                var area = rewriter.Rewrite(binding.AreaKey);
                if (link.Count + area.Count == 0) continue;
                if (link.Count > 0) binding.MediaLink = link.Text;
                if (area.Count > 0) binding.AreaKey = area.Text;
                Stamp(binding);
                count += link.Count + area.Count;
            }
            foreach (var reference in await db.FileReferences
                .Where(item => item.FK_WebsiteId == websiteId && item.NormalizedPath.Contains(token)).ToListAsync())
                if (NewPathOf(reference.NormalizedPath) is { } path) reference.NormalizedPath = "/upload/" + path;

            var moved = false;
            try
            {
                move();
                moved = true;
                await db.SaveChangesAsync();
            }
            catch
            {
                db.ChangeTracker.Clear();
                if (moved) undo();
                throw;
            }
            return count;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task PrepareAsync()
    {
        var urls = await db.WebsiteAlternateUrls.AsNoTracking().Where(item => item.FK_WebsiteId == websiteId)
            .Select(item => (string?)item.Url).ToListAsync();
        urls.Add(await db.Websites.AsNoTracking().Where(item => item.Id == websiteId).Select(item => item.DefaultUrl).FirstOrDefaultAsync());
        var hosts = urls.Where(url => !string.IsNullOrWhiteSpace(url))
            .Select(url => Uri.TryCreate(url!.Contains("//") ? url : "https://" + url, UriKind.Absolute, out var uri) ? uri.Host : "")
            .Where(host => host.Length > 0);
        var paths = (await db.FileUploads.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && item.DownloadFileName != null && item.DownloadFileName.Contains(token))
                .Select(item => item.DownloadFileName!).ToListAsync())
            .Select(RelativePath).OfType<string>();
        rewriter = new FilePathRewriter(orgName, hosts, rules, paths);
    }

    private string? RelativePath(string? path)
    {
        var value = path?.Replace('\\', '/').Trim() ?? "";
        if (!value.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase)) return null;
        value = value["/upload/".Length..];
        return value.StartsWith(orgName + "/", StringComparison.OrdinalIgnoreCase) ? value[(orgName.Length + 1)..] : value;
    }

    private string? NewPathOf(string? storedPath) =>
        RelativePath(storedPath) is { } path && rules.FirstOrDefault(rule => rule.Matches(path)) is { } rule ? rule.Apply(path) : null;

    private async Task<List<(FileUpload File, string NewPath)>> FindFilesAsync(bool track)
    {
        // 已在資源回收桶的檔案不受影響，還原時回到原本的位置。
        var query = db.FileUploads.Where(item => item.FK_WebsiteId == websiteId);
        if (!track) query = query.AsNoTracking();
        var files = (await query.Where(item => item.DownloadFileName != null && item.DownloadFileName.Contains(token)).ToListAsync())
            .Select(file => (File: file, NewPath: NewPathOf(file.DownloadFileName)))
            .Where(item => item.NewPath != null).Select(item => (item.File, item.NewPath!)).ToList();
        // 舊資料的紀錄可能停留在更早的位置，編碼檔名仍可對應到同一個檔案。
        if (files.Count == 0 && rules is [{ IsDirectory: false } rule]
            && Guid.TryParse(Path.GetFileNameWithoutExtension(rule.OldPath), out var fileGuid))
            files.AddRange((await query.Where(item => item.FileGuid == fileGuid).ToListAsync()).Select(file => (file, rule.NewPath)));
        return files;
    }

    // FileBind 沒有網站欄位，要透過檔案確認屬於本站。
    private Task<List<FileBind>> FindPathBindingsAsync(bool track)
    {
        var query = from binding in db.FileBinds
                    join upload in db.FileUploads on binding.FK_FileUploadId equals (long?)upload.Id
                    where upload.FK_WebsiteId == websiteId
                        && (binding.MediaLink != null && binding.MediaLink.Contains(token) || binding.AreaKey != null && binding.AreaKey.Contains(token))
                    select binding;
        return (track ? query : query.AsNoTracking()).ToListAsync();
    }

    // 版型以固定檔名讀取的檔案，換了位置就找不到，也沒有路徑可以更新。
    private async Task<string?> FindFixedFileAsync()
    {
        var paths = await db.FileReferences.AsNoTracking()
            .Where(item => item.FK_WebsiteId == websiteId && item.SourceState == "LegacyFileConvention")
            .Select(item => item.NormalizedPath).ToListAsync();
        return paths.Append("/upload/" + FixedIcon).FirstOrDefault(path => NewPathOf(path) != null);
    }

    private static string FixedMessage(string path) =>
        $"「{path["/upload/".Length..]}」由網站以固定的位置與檔名讀取，變更後網站會找不到這個檔案，因此不能搬移或改名。";

    private string? TooLong(TextEdit edit) => TooLong(edit.Entity, edit.Property.Name, edit.Text);

    private string? TooLong(object entity, string property, string value) =>
        db.Model.FindEntityType(entity.GetType())?.FindProperty(property)?.GetMaxLength() is > 0 and var limit && value.Length > limit
            ? "新的路徑太長，請縮短資料夾或檔案名稱。" : null;

    private sealed record TextEdit(string SourceType, AuditedEntity Entity, PropertyInfo Property, string Text, int Count);

    private async Task<List<TextEdit>> FindTextsAsync(bool track)
    {
        var edits = new List<TextEdit>();
        async Task Read<T>(string sourceType, IQueryable<T> rows, params string[] fields) where T : AuditedEntity
        {
            Expression<Func<string>> word = () => token;
            var row = Expression.Parameter(typeof(T), "row");
            var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
            var filter = fields.Select(field => (Expression)Expression.Property(row, field))
                .Select(value => (Expression)Expression.AndAlso(
                    Expression.NotEqual(value, Expression.Constant(null, typeof(string))), Expression.Call(value, contains, word.Body)))
                .Aggregate(Expression.OrElse);
            var query = rows.Where(Expression.Lambda<Func<T, bool>>(filter, row));
            var properties = fields.Select(field => typeof(T).GetProperty(field)!).ToArray();
            foreach (var entity in await (track ? query : query.AsNoTracking()).ToListAsync())
                foreach (var property in properties)
                {
                    var (text, count) = rewriter.Rewrite((string?)property.GetValue(entity));
                    if (count > 0) edits.Add(new(sourceType, entity, property, text, count));
                }
        }

        await Read("Website", db.Websites.Where(item => item.Id == websiteId),
            nameof(Website.DefaultUrl), nameof(Website.Icon), nameof(Website.Logo), nameof(Website.Css), nameof(Website.Description), nameof(Website.Statement));
        await Read("Article", db.Article.Where(item => item.FK_WebsiteId == websiteId),
            nameof(Article.SaveHtml), nameof(Article.SaveCss), nameof(Article.Html), nameof(Article.Css), nameof(Article.NewsletterHtml),
            nameof(Article.NewsletterCss), nameof(Article.DataJson), nameof(Article.Description), nameof(Article.Subtitle),
            nameof(Article.LinkUrl), nameof(Article.FieldDataJson));
        await Read("WebMenu", db.WebMenus.Where(item => item.FK_WebsiteId == websiteId),
            nameof(WebMenu.SaveHtml), nameof(WebMenu.SaveCss), nameof(WebMenu.Html), nameof(WebMenu.Css), nameof(WebMenu.icon),
            nameof(WebMenu.LinkUrl), nameof(WebMenu.Description));
        await Read("Product", db.Prods.Where(item => item.FK_WebsiteId == websiteId),
            nameof(Prod.SaveHtml), nameof(Prod.SaveCss), nameof(Prod.Html), nameof(Prod.Css), nameof(Prod.Introduction), nameof(Prod.Description));
        await Read("Advertise", db.Advertise.Where(item => item.FK_WebsiteId == websiteId),
            nameof(Advertise.SaveHtml), nameof(Advertise.SaveCss), nameof(Advertise.Html), nameof(Advertise.Css), nameof(Advertise.Img),
            nameof(Advertise.Link), nameof(Advertise.Describe));
        await Read("HtmlContent", db.Html_Contents.Where(item => item.FK_WebsiteId == websiteId),
            nameof(Html_Content.Html), nameof(Html_Content.Css), nameof(Html_Content.Img), nameof(Html_Content.Icon), nameof(Html_Content.Link));
        await Read("TechnicalCertificate", db.TechnicalCertificates.Where(item => item.FK_WebsiteId == websiteId),
            nameof(TechnicalCertificate.SaveHtml), nameof(TechnicalCertificate.SaveCss), nameof(TechnicalCertificate.Html),
            nameof(TechnicalCertificate.Css), nameof(TechnicalCertificate.Img), nameof(TechnicalCertificate.Description));
        await Read("SharedTable", db.SharedTables.Where(item => item.FK_WebsiteId == websiteId), nameof(SharedTable.SaveHtml), nameof(SharedTable.Html));
        await Read("Contact", from contact in db.Contacts join menu in db.WebMenus on contact.FK_WebMenuId equals menu.Id
                              where menu.FK_WebsiteId == websiteId select contact, nameof(Contact.Html));
        await Read("JsonObject", db.JsonObjects.Where(item => item.FK_WebsiteId == websiteId), nameof(JsonObject.Json));
        await Read("StoreSetting", db.StoreSetDetail.Where(item => item.FK_WebsiteId == websiteId), nameof(StoreSetDetail.value));
        await Read("Marquee", db.Marquees.Where(item => item.FK_WebsiteId == websiteId), nameof(Marquee.link));
        await Read("Campaign", db.MarketingCampaigns.Where(item => item.FK_WebsiteId == websiteId), nameof(MarketingCampaign.Description));
        await Read("ProductSpec", from stock in db.Prod_Stocks join product in db.Prods on stock.FK_Pid equals product.Id
                                  where product.FK_WebsiteId == websiteId select stock, nameof(Prod_Stock.SpecDescription));
        var templates = db.Templates.Where(item => item.FK_WebsiteID == websiteId);
        var sections = from section in db.TemplateSections join template in templates on section.FK_TemplateID equals template.Id select section;
        await Read("Template", templates, nameof(Template.LayoutConfig), nameof(Template.Css));
        await Read("Header", sections.Where(item => (int)item.sectionType == 1), nameof(TemplateSections.ContentConfig));
        await Read("TemplateSection", sections.Where(item => (int)item.sectionType != 1), nameof(TemplateSections.ContentConfig));
        await Read("Footer", from footer in db.FooterTemplates join section in sections on footer.FK_TemplateSectionsId equals section.Id select footer,
            nameof(FooterTemplate.html), nameof(FooterTemplate.css), nameof(FooterTemplate.saveHtml), nameof(FooterTemplate.saveCss));
        return edits;
    }
}
