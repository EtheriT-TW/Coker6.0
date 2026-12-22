using EtheriT.Coker.Application;
using EtheriT.Coker.Application.ArticleImports;
using EtheriT.Coker.Application.ArticleTemplates;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Directory;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task DirectoryBatchTemplate(BackofficeSandbox box)
    {
        const long websiteId = 999000001;
        const long foreignWebsiteId = 999000002;
        var first = NewDirectory(websiteId, "文章目錄一", DirectoryTypeEnum.文章, "vendor-profile");
        var second = NewDirectory(websiteId, "文章目錄二", DirectoryTypeEnum.文章, null);
        var product = NewDirectory(websiteId, "商品目錄", DirectoryTypeEnum.商品, null);
        var foreign = NewDirectory(foreignWebsiteId, "其他站台目錄", DirectoryTypeEnum.文章, "vendor-profile");
        box.Db.AddRange(first, second, product, foreign);
        await box.Db.SaveChangesAsync();
        box.Db.ChangeTracker.Clear();

        var service = box.Services.GetRequiredService<ArticleTemplateAppService>();
        var listed = await service.GetDirectoriesAsync();
        Require(listed.Select(d => d.Id).ToHashSet().SetEquals([first.Id, second.Id]),
            "Only article directories of the current site may be listed.");
        Require(listed.Single(d => d.Id == first.Id).TemplateKey == "vendor-profile"
            && listed.Single(d => d.Id == second.Id).TemplateKey == null, "The list must show each current template.");

        await service.SetTemplateAsync(first.Id, "job-detail");
        await service.SetTemplateAsync(second.Id, "job-detail");
        await Rejected(product.Id, "job-detail");
        await Rejected(foreign.Id, "job-detail");
        await Rejected(first.Id, "missing-template");

        var saved = await box.Db.Directory.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(d => d.Id);
        Require(saved[first.Id].ArticleTemplateKey == "job-detail" && saved[second.Id].ArticleTemplateKey == "job-detail",
            "Every selected directory must use the chosen template.");
        Require(saved[first.Id].Title == "文章目錄一" && saved[first.Id].LastModifierUserId == websiteId,
            "Only the template may change, and the editor must be recorded.");
        Require(saved[product.Id].ArticleTemplateKey == null && saved[foreign.Id].ArticleTemplateKey == "vendor-profile",
            "Rejected directories must stay unchanged.");

        const string originalHtml = "<img src=\"/upload/diagnostics/htmlConten/job.png\"><strong>職缺介紹</strong><br><div>清潔員</div>"
            + "<div><strong>職務說明</strong></div><div>時薪205元.需輪班</div><div>高鐵左營站</div>"
            + "<div><strong>工作時間</strong></div><div>面議</div><div><strong>福利制度</strong></div><div>享勞健保</div>"
            + "<div><strong>聯絡資訊</strong></div><div>檢測公司</div><div>意者請洽</div><div>07-6116116#101洪小姐</div>"
            + "<div><a href=\"tel:076116116\">按我打電話</a></div><div>上班地點:高雄市橋頭區復興西路810號</div>";
        var tag = new Tag { FK_WebsiteId = websiteId, Title = "職缺" };
        var job = new Article { FK_WebsiteId = websiteId, Title = "清潔員～檢測公司", SaveHtml = System.Web.HttpUtility.HtmlEncode(originalHtml) };
        var manual = new Article { FK_WebsiteId = websiteId, Title = "手動文章", SaveHtml = "手動內容" };
        box.Db.AddRange(tag, job, manual);
        await box.Db.SaveChangesAsync();
        box.Db.AddRange(
            new Tag_Associate { FK_AId = first.Id, FK_TId = tag.Id, Type = TagAssociateTypeEnum.目錄 },
            new Tag_Associate { FK_AId = job.Id, FK_TId = tag.Id, Type = TagAssociateTypeEnum.文章 },
            new Tag_Associate { FK_AId = manual.Id, FK_TId = tag.Id, Type = TagAssociateTypeEnum.文章 });
        await box.Db.SaveChangesAsync();
        box.Db.ChangeTracker.Clear();
        var applied = await service.ApplyToDirectoryAsync(first.Id);
        Require(applied.AppliedCount == 1 && applied.NoDataCount == 1 && applied.Failures.Count == 0,
            "Only the recognized legacy job article may be converted.");
        var converted = await box.Db.Article.AsNoTracking().SingleAsync(a => a.Id == job.Id);
        var values = ArticleFieldValues.Parse(converted.FieldDataJson);
        Require(values["hero.pay"][0] == "時薪205元" && values["contact.company"][0] == "檢測公司"
            && values["contact.phones"][0] == "07-6116116#101洪小姐"
            && values["contact.address"][0] == "高雄市橋頭區復興西路810號" && values["hero.area"][0] == "橋頭區",
            "Legacy job sections must map to the template fields.");
        var convertedHtml = System.Web.HttpUtility.HtmlDecode(converted.SaveHtml)!;
        Require(convertedHtml.Contains("job-detail") && convertedHtml.Contains("tel:+88676116116"),
            "The converted article must use the template and keep the phone link.");
        Require(await box.Db.AuditLogs.AnyAsync(log => log.ServiceName == "Article" && log.MethodName == "ImportConten"
            && log.BrowserInfo == "套用文章樣板前的內容" && log.Parameters!.Contains("按我打電話")),
            "The original content must be restorable.");
        Require((await box.Db.Article.AsNoTracking().SingleAsync(a => a.Id == manual.Id)).SaveHtml == "手動內容",
            "Unrecognized articles must stay unchanged.");

        async Task Rejected(long id, string templateKey)
        {
            try { await service.SetTemplateAsync(id, templateKey); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("An invalid directory or template was accepted.");
        }
        static global::EtheriT.Coker.Core.Models.Directory NewDirectory(long site, string title, DirectoryTypeEnum type, string? key)
            => new() { FK_WebsiteId = site, Title = title, Type = (int)type, ArticleTemplateKey = key };
    }

    private static async Task ArticleImportCover(BackofficeSandbox box)
    {
        const long websiteId = 999000001;
        const string coverKey = ArticleImportFieldRules.CoverKey;
        const string bannerKey = "hero.banner";
        var template = ArticleTemplateCatalog.Get("vendor-profile");
        var directory = new global::EtheriT.Coker.Core.Models.Directory
        {
            FK_WebsiteId = websiteId, Title = "匯入封面", Type = (int)DirectoryTypeEnum.文章, ArticleTemplateKey = template.Key
        };
        var tag = new Tag { FK_WebsiteId = websiteId, Title = "匯入封面" };
        var scan = new BackgroundTaskRecord
        {
            FK_WebsiteId = websiteId, FK_UserId = websiteId, Status = BackgroundTaskStatusEnum.AwaitingConfirmation
        };
        var banner = NewFile("banner.png");
        var cover = NewFile("cover.png");
        box.Db.AddRange(directory, tag, scan, banner, cover);
        await box.Db.SaveChangesAsync();
        var batch = new ArticleImportBatch
        {
            FK_WebsiteId = websiteId, FK_DirectoryId = directory.Id, TemplateKey = template.Key, FK_BackgroundTaskId = scan.Id
        };
        box.Db.AddRange(batch, new Tag_Associate { FK_AId = directory.Id, FK_TId = tag.Id, Type = TagAssociateTypeEnum.目錄 });
        await box.Db.SaveChangesAsync();

        var bannerImage = NewImage("image:1", "官網橫幅", banner);
        var coverImage = NewImage("image:2", "文章封面", cover);
        ArticleImportImageRecord[] records = [bannerImage, coverImage];
        var aiImages = records.Select(i => new ArticleImportAiImage(i.Token, i.Column, i.FileName, i.Path!)).ToList();
        Dictionary<string, List<string>> ReadAiFields(IReadOnlyList<ArticleImportAiImage> images, string? coverToken, string? bannerToken = null)
        {
            var aiRow = new ArticleImportAiRow(2, new Dictionary<string, string>(), images);
            var fields = new Dictionary<string, List<string>> { [template.PageTitleKey] = ["匯入文章"] };
            if (coverToken != null) fields[coverKey] = [coverToken];
            if (bannerToken != null) fields[bannerKey] = [bannerToken];
            var response = JsonConvert.SerializeObject(new { rows = new[] { new { row = 2, fields } } });
            return ArticleImportAiFiller.ParseResponse(response, template, [aiRow]).Single().Fields
                ?? throw new InvalidOperationException("Import fixture could not parse the AI result.");
        }

        var selected = ReadAiFields([aiImages[0]], "image:1", "image:1");
        var explicitChoice = ReadAiFields(aiImages, "image:1", "image:1");
        var fallback = ReadAiFields(aiImages, "image:99");
        Require(selected[coverKey][0] == bannerImage.Path && selected[bannerKey][0] == bannerImage.Path
            && explicitChoice[coverKey][0] == bannerImage.Path && fallback[coverKey][0] == coverImage.Path,
            "The cover must honor the AI choice, accept the same image as the banner, and fall back to a row image.");
        Require(!ReadAiFields([], null).ContainsKey(coverKey), "An image-free row must have no cover.");

        var first = NewRow(2, selected, records);
        fallback.Remove(coverKey);
        fallback[template.PageTitleKey] = ["第二篇文章"];
        var second = NewRow(3, fallback, records);
        box.Db.AddRange(first, second);
        await box.Db.SaveChangesAsync();

        var app = box.Services.GetRequiredService<ArticleImportAppService>();
        var preview = await app.GetBatchAsync(batch.Id);
        Require(preview.Fields.Where(f => f.Type == ArticleFieldTypes.Image).Take(2).Select(f => f.Key)
            .SequenceEqual([coverKey, bannerKey]) && preview.Rows[1].Fields[coverKey][0] == coverImage.Path,
            "The preview must place the cover before the banner and provide a default for older pending rows.");
        selected[coverKey] = [coverImage.Path!];
        var edited = await app.UpdateRowAsync(new() { RowId = first.Id, Fields = selected });
        Require(edited.Row.Fields[coverKey][0] == coverImage.Path && edited.Row.Fields[bannerKey][0] == bannerImage.Path
            && !await box.Db.FileBinds.AnyAsync(), "Changing the preview cover must preserve the banner and defer article writes.");

        var writer = box.Services.GetRequiredService<ArticleImportWriter>();
        var result = await writer.WriteAsync(batch.Id, (_, _) => Task.CompletedTask);
        Require(result.CreatedCount == 2 && result.Failures.Count == 0,
            $"Cover import failed: {string.Join(", ", result.Failures.Select(f => f.Error))}");
        var articles = await box.Db.Article.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
        Require(articles.All(a => a.HasPendingImportReview), "Imported articles must show the import marker.");
        var files = box.Services.GetRequiredService<IFileUploadAppService>();
        var ids = articles.Select(a => a.Id).ToList();
        var images = await files.getImgsFiles(new() { Sid = ids, Type = (int)FileBindTypeEnum.文章管理, Size = 3 });
        Require(images.Select(i => i.Sid).SequenceEqual(ids) && images.All(i => i.Id == cover.Id),
            "Each article must resolve its own cover even when both refer to the same file.");
        Require(articles.All(a => !ArticleFieldValues.Parse(a.FieldDataJson).ContainsKey(coverKey)),
            "The cover must be saved as an article image separately from the template fields.");

        var service = box.Services.GetRequiredService<IArticleAppService>();
        var firstArticle = articles[0];
        var draft = new ArticleSaveContenDto
        {
            Id = checked((int)firstArticle.Id), SaveHtml = firstArticle.SaveHtml, SaveCss = firstArticle.SaveCss
        };
        Success(await service.SaveConten(draft));
        Require(await box.Db.Article.AsNoTracking().AnyAsync(a => a.Id == firstArticle.Id && a.HasPendingImportReview),
            "An identical draft save must retain the marker.");
        draft.SaveHtml += "<p>手動修改</p>";
        Success(await service.SaveConten(draft));
        Require(!await box.Db.Article.AsNoTracking().AnyAsync(a => a.Id == firstArticle.Id && a.HasPendingImportReview),
            "A successful manual draft edit must clear the marker.");

        var update = NewRow(4, ReadAiFields(aiImages, "image:1"), records);
        var withoutImage = ReadAiFields([], null);
        withoutImage[template.PageTitleKey] = ["第二篇文章"];
        box.Db.AddRange(update, NewRow(5, withoutImage, []));
        await box.Db.SaveChangesAsync();
        var updated = await writer.WriteAsync(batch.Id, (_, _) => Task.CompletedTask);
        images = await files.getImgsFiles(new() { Sid = ids, Type = (int)FileBindTypeEnum.文章管理, Size = 3 });
        Require(updated.UpdatedCount == 2 && images.Select(i => i.Id).SequenceEqual([banner.Id, cover.Id])
            && !await box.Db.FileUploads.AnyAsync(f => f.IsDeleted),
            "Replacing a cover must preserve the shared file; an image-free update must preserve the article's cover.");
        Require(await box.Db.Article.AsNoTracking().CountAsync(a => a.HasPendingImportReview) == 2,
            "Importing over an edited article must restore the marker.");
        var directoryService = box.Services.GetRequiredService<IDirectoryAppService>();
        var directoryList = await directoryService.GetDirectoryArticlesList(directory.Id, new());
        var directoryRows = Newtonsoft.Json.Linq.JObject.FromObject(directoryList.Value!)["data"]!;
        Require(directoryRows.Count() == 2 && directoryRows.All(row => (bool?)row["HasPendingImportReview"] == true),
            "The directory article list must return both markers.");

        draft.SaveHtml = "<p>背景更新</p>";
        Success(await service.ImportConten(draft, manualEdit: false));
        Require(await box.Db.Article.AsNoTracking().AnyAsync(a => a.Id == firstArticle.Id && a.HasPendingImportReview),
            "Automated publication must retain the marker.");
        draft.SaveHtml = "<p>手動發布</p>";
        Success(await service.ImportConten(draft));
        Require(!await box.Db.Article.AsNoTracking().AnyAsync(a => a.Id == firstArticle.Id && a.HasPendingImportReview),
            "A successful manual publication must clear the marker.");

        FileUpload NewFile(string name) => new()
        {
            FK_WebsiteId = websiteId, GuidKey = Guid.NewGuid(), ContentType = "image/png",
            OriginalFileName = name, DownloadFileName = "/upload/htmlConten/" + name
        };
        static ArticleImportImageRecord NewImage(string token, string column, FileUpload file)
            => new(token, column, file.OriginalFileName, file.Id, "/upload/diagnostics/htmlConten/" + file.OriginalFileName, false, null);
        ArticleImportRow NewRow(int number, Dictionary<string, List<string>> fields, IReadOnlyList<ArticleImportImageRecord> images)
            => new()
            {
                FK_ArticleImportBatchId = batch.Id, RowNumber = number, Status = ArticleImportRowStatusEnum.Ready,
                FieldDataJson = ArticleFieldValues.Serialize(fields), DownloadedFilesJson = ArticleImportRowImages.Serialize(images)
            };
    }
}
