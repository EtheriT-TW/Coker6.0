using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Core.Models;
using HtmlAgilityPack;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task MenuInlineImages(BackofficeSandbox box)
    {
        // Uses only this sandbox's InMemory database and temporary upload root.
        box.Services.GetRequiredService<IOptions<VirtualDirectory>>().Value.FileAllow.Ext =
            new() { "image/png", "image/jpeg", "image/gif", "image/webp", "image/bmp", "image/svg+xml" };
        var service = box.Services.GetRequiredService<IWebMenuApplication>();
        var codec = box.Services.GetRequiredService<StringHandler>();
        using var image = new MagickImage(MagickColors.Red, 2, 2);
        var data = "data:image/png;base64," + Convert.ToBase64String(image.ToByteArray(MagickFormat.Png));
        var menu = new WebMenu { FK_WebsiteId = 999000001, Title = "選單內嵌圖", RouterName = "inline-check",
            Html = "原正式內容", SaveHtml = "原草稿" };
        var foreign = new WebMenu { FK_WebsiteId = 999000002, Title = "其他站台", SaveHtml = "不可變更" };
        var deleted = new WebMenu { FK_WebsiteId = 999000001, Title = "已刪除", IsDeleted = true };
        box.Db.WebMenus.AddRange(menu, foreign, deleted);
        await box.Db.SaveChangesAsync();
        var html = $"<p>保留文字</p><img id='one' src='{data}'><img id='two' src='{data}'><img src='https://example.invalid/logo.png'>";
        var beforeFiles = await box.Db.FileUploads.CountAsync();
        Success(await service.saveConten(new() { Id = checked((int)menu.Id), SaveHtml = html, SaveCss = "#one{width:20px}" }));
        box.Db.ChangeTracker.Clear();
        var saved = await box.Db.WebMenus.AsNoTracking().SingleAsync(row => row.Id == menu.Id);
        var decoded = codec.HtmlDecode(saved.SaveHtml);
        var doc = new HtmlDocument();
        doc.LoadHtml(decoded);
        var first = doc.GetElementbyId("one").GetAttributeValue("src", "");
        Require(first.StartsWith("/upload/diagnostics/htmlConten/", StringComparison.Ordinal)
            && doc.GetElementbyId("two").GetAttributeValue("src", "") == first,
            "Menu draft must replace duplicate inline images with a site-owned upload URL.");
        Require(!decoded.Contains("data:image", StringComparison.OrdinalIgnoreCase)
            && decoded.Contains("保留文字") && decoded.Contains("https://example.invalid/logo.png")
            && saved.Html == "原正式內容" && saved.SaveCss == "#one{width:20px}",
            "Menu draft conversion changed text, remote images, CSS or published content.");
        Require(await box.Db.FileUploads.CountAsync() == beforeFiles + 1, "Menu duplicate images created multiple files.");
        var uploaded = await box.Db.FileUploads.AsNoTracking().SingleAsync(row => row.FK_WebsiteId == 999000001);
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        Require(File.Exists(paths.GetPhysicalPathFromDownloadFileName("diagnostics", uploaded.DownloadFileName!)),
            "Menu image upload has no physical file in the temporary root.");
        var read = await service.GetConten(new() { Id = checked((int)menu.Id) });
        Require(read.Success && !codec.HtmlDecode(read.Conten.SaveHtml).Contains("data:image", StringComparison.OrdinalIgnoreCase),
            "Reopened menu returned inline data.");
        Success(await service.saveConten(new() { Id = checked((int)menu.Id), SaveHtml = html, SaveCss = "#one{width:20px}" }));
        Success(await service.importConten(new() { Id = checked((int)menu.Id), SaveHtml = html, SaveCss = "#one{width:20px}" }));
        box.Db.ChangeTracker.Clear();
        saved = await box.Db.WebMenus.AsNoTracking().SingleAsync(row => row.Id == menu.Id);
        Require(!codec.HtmlDecode(saved.Html).Contains("data:image", StringComparison.OrdinalIgnoreCase)
            && codec.HtmlDecode(saved.Html).Contains("/upload/htmlConten/")
            && !codec.HtmlDecode(saved.Html).Contains("/upload/diagnostics/"),
            "Menu publication must use the converted draft and public upload path.");
        Require(await box.Db.FileUploads.CountAsync() == beforeFiles + 1, "Repeated menu save or publish duplicated files.");
        foreach (var state in new[] { "Draft", "Published" })
            Require(await box.Db.FileReferences.AnyAsync(row => row.FK_WebsiteId == 999000001
                && row.SourceType == "WebMenu" && row.SourceId == menu.Id && row.SourceState == state
                && row.FK_FileUploadId == uploaded.Id), "Converted menu image is missing a file reference.");
        var draft = saved.SaveHtml;
        var published = saved.Html;
        using var freshImage = new MagickImage(MagickColors.Blue, 2, 2);
        var freshHtml = "<img src='data:image/png;base64," + Convert.ToBase64String(freshImage.ToByteArray(MagickFormat.Png)) + "'>";
        foreach (var invalid in new[] { "<img src='data:image/png;base64,%%%'>", "<img src='blob:https://example.invalid/image'>" })
        {
            Require(!(await service.saveConten(new() { Id = checked((int)menu.Id), SaveHtml = freshHtml + invalid })).Success,
                "Invalid menu image draft was accepted.");
            Require(!(await service.importConten(new() { Id = checked((int)menu.Id), SaveHtml = freshHtml + invalid })).Success,
                "Menu publication continued after a failed draft save.");
            box.Db.ChangeTracker.Clear();
            saved = await box.Db.WebMenus.AsNoTracking().SingleAsync(row => row.Id == menu.Id);
            Require(saved.SaveHtml == draft && saved.Html == published, "Rejected menu input changed saved content.");
        }
        foreach (var id in new[] { foreign.Id, deleted.Id, (long)int.MaxValue })
        {
            Require(!(await service.saveConten(new() { Id = checked((int)id), SaveHtml = freshHtml })).Success,
                "Foreign, deleted or missing menu accepted a draft.");
            Require(!(await service.importConten(new() { Id = checked((int)id), SaveHtml = freshHtml })).Success,
                "Foreign, deleted or missing menu accepted publication.");
        }
        Require(await box.Db.FileUploads.CountAsync() == beforeFiles + 1, "Rejected menu input created uploads.");
        Require((await box.Db.WebMenus.AsNoTracking().SingleAsync(row => row.Id == foreign.Id)).SaveHtml == "不可變更",
            "Cross-site menu content changed.");
    }

    private static async Task ArticleInlineImages(BackofficeSandbox box)
    {
        // Only this isolated fixture enables raster uploads, under its temporary root.
        box.Services.GetRequiredService<IOptions<VirtualDirectory>>().Value.FileAllow.Ext =
            new() { "image/png", "image/jpeg", "image/gif", "image/webp", "image/bmp", "image/svg+xml" };
        var service = box.Services.GetRequiredService<IArticleAppService>();
        var files = box.Services.GetRequiredService<IFileUploadAppService>();
        var codec = box.Services.GetRequiredService<StringHandler>();
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        using var image = new MagickImage(MagickColors.Red, 2, 2);
        var bytes = image.ToByteArray(MagickFormat.Png);
        var data = "data:image/png;base64," + Convert.ToBase64String(bytes);
        var percent = "data:image/png," + string.Concat(bytes.Select(value => "%" + value.ToString("X2")));
        var article = new Article { FK_WebsiteId = 999000001, Title = "內嵌圖片轉存", Html = "原正式內容", SaveHtml = "原草稿" };
        var foreign = new Article { FK_WebsiteId = 999000002, Title = "其他站台", SaveHtml = "不可變更" };
        box.Db.Article.AddRange(article, foreign);
        await box.Db.SaveChangesAsync();
        var html = $"<p>保留文字</p><img id='one' src='{data}'><img id='two' src='{percent}'><img src='https://example.invalid/logo.png'>";
        var beforeFiles = await box.Db.FileUploads.CountAsync();
        Success(await service.SaveConten(new() { Id = checked((int)article.Id), SaveHtml = html, SaveCss = "#one{width:20px}" }));
        box.Db.ChangeTracker.Clear();
        var saved = await box.Db.Article.AsNoTracking().SingleAsync(row => row.Id == article.Id);
        var decoded = codec.HtmlDecode(saved.SaveHtml);
        var doc = new HtmlDocument(); doc.LoadHtml(decoded);
        var first = doc.GetElementbyId("one").GetAttributeValue("src", "");
        Require(first.StartsWith("/upload/diagnostics/htmlConten/", StringComparison.Ordinal), "Draft image is not owned by the fixture site.");
        Require(doc.GetElementbyId("two").GetAttributeValue("src", "") == first, "Duplicate Base64 and percent-encoded images were not deduplicated.");
        Require(decoded.Contains("保留文字") && decoded.Contains("https://example.invalid/logo.png")
            && !decoded.Contains("data:image", StringComparison.OrdinalIgnoreCase), "Text, remote URLs or inline image replacement changed unexpectedly.");
        Require(saved.Html == "原正式內容" && saved.SaveCss == "#one{width:20px}", "Saving a draft changed published content or lost CSS.");
        Require(await box.Db.FileUploads.CountAsync() == beforeFiles + 1, "Duplicate images created multiple uploads.");
        var uploaded = await box.Db.FileUploads.AsNoTracking().SingleAsync(row => row.FK_WebsiteId == 999000001);
        Require(File.Exists(paths.GetPhysicalPathFromDownloadFileName("diagnostics", uploaded.DownloadFileName!)), "Normalized image has no physical file.");
        Require(await box.Db.FileReferences.AnyAsync(row => row.FK_WebsiteId == 999000001 && row.SourceType == "Article"
            && row.SourceId == article.Id && row.SourceState == "Draft" && row.FK_FileUploadId == uploaded.Id), "Converted draft image is missing its file reference.");
        var read = await service.GetConten(new() { Id = checked((int)article.Id) });
        Require(read.Success && !codec.HtmlDecode(read.Conten.SaveHtml).Contains("data:image", StringComparison.OrdinalIgnoreCase), "Editor reload returned inline image data.");

        // Saving the original input again and publishing must reuse the same file.
        Success(await service.SaveConten(new() { Id = checked((int)article.Id), SaveHtml = html, SaveCss = "#one{width:20px}" }));
        Success(await service.ImportConten(new() { Id = checked((int)article.Id), SaveHtml = html, SaveCss = "#one{width:20px}" }));
        box.Db.ChangeTracker.Clear();
        saved = await box.Db.Article.AsNoTracking().SingleAsync(row => row.Id == article.Id);
        Require(!codec.HtmlDecode(saved.Html).Contains("data:image", StringComparison.OrdinalIgnoreCase)
            && codec.HtmlDecode(saved.Html).Contains("/upload/htmlConten/"), "Publishing used the original inline data or retained the editor-only site path.");
        Require(await box.Db.FileUploads.CountAsync() == beforeFiles + 1, "Repeated save or publish duplicated files.");
        using var otherImage = new MagickImage(MagickColors.Blue, 2, 2);
        var freshData = "data:image/png;base64," + Convert.ToBase64String(otherImage.ToByteArray(MagickFormat.Png));
        var baselineDraft = saved.SaveHtml;
        var baselinePublished = saved.Html;
        Require(await box.Db.FileReferences.AnyAsync(row => row.FK_WebsiteId == 999000001 && row.SourceType == "Article"
            && row.SourceId == article.Id && row.SourceState == "Published" && row.FK_FileUploadId == uploaded.Id), "Published image is missing its file reference.");
        foreach (var invalid in new[]
        {
            "<img src='data:image/png;base64,%%%'>",
            "<img src='data:image/png;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("not a PNG")) + "'>",
            "<img src='data:image/svg+xml,%3Csvg%3E'>",
            "<img alt='合照' src='data:image/tiff;base64,SUkqAA=='>",
            "<img src='blob:https://example.invalid/image'>",
            "<source srcset='blob:https://example.invalid/image 1x'>",
            string.Concat(Enumerable.Repeat("<img src='" + data + "'>", 51)),
            "<img src='data:image/png;base64," + new string('A', 14 * 1024 * 1024) + "'>"
        })
        {
            // Put a valid image first: later invalid inputs must be validated before any file creation.
            var result = await service.ImportConten(new() { Id = checked((int)article.Id), SaveHtml = "<img src='" + freshData + "'>" + invalid });
            Require(!result.Success && !string.IsNullOrWhiteSpace(result.Error), "Invalid image input was accepted or had no actionable error.");
            box.Db.ChangeTracker.Clear();
            saved = await box.Db.Article.AsNoTracking().SingleAsync(row => row.Id == article.Id);
            Require(saved.SaveHtml == baselineDraft && saved.Html == baselinePublished, "Rejected import changed draft or published content.");
            Require(await box.Db.FileUploads.CountAsync() == beforeFiles + 1, "Rejected input created an upload.");
        }
        Require(!(await service.SaveConten(new() { Id = checked((int)foreign.Id), SaveHtml = html })).Success, "A cross-site save was accepted.");
        Require((await box.Db.Article.AsNoTracking().SingleAsync(row => row.Id == foreign.Id)).SaveHtml == "不可變更", "Other site content was modified.");
        var plain = "<p>不需轉存</p><img src='/upload/diagnostics/logo.png'>";
        var untouched = await files.NormalizeInlineImagesAsync(plain, "p{color:red}");
        Require(untouched.Html == plain && untouched.Css == "p{color:red}", "Content without inline images must remain unchanged.");

        // 空圖片：GrapesJS 佔位圖改用共用檔案，不另存。
        var placeholder = "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" viewBox=\"0 0 24 24\"><path d=\"M8.5 13.5l2.5 3 3.5-4.5 4.5 6H5m16 1V5a2 2 0 0 0-2-2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2z\"></path></svg>"));
        var empty = await files.NormalizeInlineImagesAsync($"<dialog><img alt='' src='{placeholder}'></dialog>", "");
        Require(empty.Html.Contains("src='/images/set_image.svg'") && await box.Db.FileUploads.CountAsync() == beforeFiles + 1,
            "Empty editor images must share the fixed placeholder without creating a file.");

        // CSS、行內樣式與 srcset 的 SVG 都要另存，並移除程式碼與外部連結。
        const string svg = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 9 9' onload='alert(1)'%3E%3Cscript%3Ealert(1)%3C/script%3E%3Cimage href='https://example.invalid/a.png'/%3E%3Cpath d='M0 0h9v9z' fill='%23CFE4C4'/%3E%3C/svg%3E";
        var converted = await files.NormalizeInlineImagesAsync(
            $"<div style=\"background:url(&quot;{svg}&quot;) center\"></div><source srcset=\"{data} 1x, /upload/b.png 2x\">",
            $".wave::after{{background:url(\"{svg}\") center/100% 100% no-repeat}}");
        Require(!(converted.Html + converted.Css).Contains("data:", StringComparison.OrdinalIgnoreCase)
            && converted.Css.Contains(".svg\") center/100% 100% no-repeat}") && converted.Html.Contains(" 1x, /upload/b.png 2x"),
            "Inline images in CSS, style attributes or srcset were not converted.");
        var savedSvg = await box.Db.FileUploads.AsNoTracking().SingleAsync(row => row.FK_WebsiteId == 999000001 && row.ContentType == "image/svg+xml");
        var svgText = await File.ReadAllTextAsync(paths.GetPhysicalPathFromDownloadFileName("diagnostics", savedSvg.DownloadFileName!));
        Require(svgText.Contains("#CFE4C4") && !svgText.Contains("alert") && !svgText.Contains("example.invalid"),
            "Saved SVG lost its drawing or kept unsafe content.");

        // 訊息要指出是哪一張、什麼格式。
        var message = "";
        try { await files.NormalizeInlineImagesAsync("", ".hero h2::before{background:url(data:image/x-icon;base64,AAAB)}"); }
        catch (InvalidOperationException ex) { message = ex.Message; }
        Require(message.Contains(".hero h2::before") && message.Contains("ICO") && message.Contains("PNG"),
            "Unsupported image message does not say where the image is, its format and the fix.");
    }

    private static async Task CanvasInlineImages(BackofficeSandbox box)
    {
        // 文章與選單以外，其他使用畫布的內容也不可留下內嵌圖片。
        box.Services.GetRequiredService<IOptions<VirtualDirectory>>().Value.FileAllow.Ext = new() { "image/png", "image/svg+xml" };
        var codec = box.Services.GetRequiredService<StringHandler>();
        using var image = new MagickImage(MagickColors.Green, 2, 2);
        var html = "<p>保留文字</p><img src='data:image/png;base64," + Convert.ToBase64String(image.ToByteArray(MagickFormat.Png)) + "'>";
        const string css = ".a{background:url(\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg'%3E%3Cpath d='M0 0h9v9z'/%3E%3C/svg%3E\")}";
        var product = new Prod { FK_WebsiteId = 999000001, Title = "內嵌圖商品", Introduction = "", Description = "" };
        var advertise = new Advertise { FK_WebsiteId = 999000001, Title = "內嵌圖廣告" };
        var certificate = new TechnicalCertificate { FK_WebsiteId = 999000001, Title = "內嵌圖證書" };
        box.Db.AddRange(product, advertise, certificate);
        await box.Db.SaveChangesAsync();
        Success(await box.Services.GetRequiredService<EtheriT.Coker.Application.Shared.Product.IProductAppService>()
            .ImportConten(new() { Id = checked((int)product.Id), SaveHtml = html, SaveCss = css }));
        Success(await box.Services.GetRequiredService<EtheriT.Coker.Application.Shared.Advertise.IAdvertiseAppService>()
            .ImportConten(new() { Id = checked((int)advertise.Id), SaveHtml = html, SaveCss = css }));
        Success(await box.Services.GetRequiredService<EtheriT.Coker.Application.Shared.TechnicalCertificate.ITechnicalCertificateAppService>()
            .ImportConten(new() { Id = checked((int)certificate.Id), SaveHtml = html, SaveCss = css }));
        box.Db.ChangeTracker.Clear();
        var savedProduct = await box.Db.Prods.AsNoTracking().SingleAsync(row => row.Id == product.Id);
        var savedAdvertise = await box.Db.Advertise.AsNoTracking().SingleAsync(row => row.Id == advertise.Id);
        var savedCertificate = await box.Db.TechnicalCertificates.AsNoTracking().SingleAsync(row => row.Id == certificate.Id);
        foreach (var (name, draft, published, styles) in new[]
        {
            ("商品", savedProduct.SaveHtml, savedProduct.Html, savedProduct.SaveCss + savedProduct.Css),
            ("廣告", savedAdvertise.SaveHtml, savedAdvertise.Html, savedAdvertise.SaveCss + savedAdvertise.Css),
            ("證書", savedCertificate.SaveHtml, savedCertificate.Html, savedCertificate.SaveCss + savedCertificate.Css)
        })
        {
            var all = codec.HtmlDecode(draft) + codec.HtmlDecode(published) + styles;
            Require(!all.Contains("data:", StringComparison.OrdinalIgnoreCase) && all.Contains("保留文字")
                && codec.HtmlDecode(published).Contains("/upload/htmlConten/") && styles.Contains(".svg"),
                name + " content kept inline images or lost its content.");
        }
    }
}
