using EtheriT.Coker.Application.Shared.Dto.SharedTables;
using EtheriT.Coker.Application.SharedTables;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task SharedTables(BackofficeSandbox box)
    {
        const long site = 999000001, otherSite = 999000002;
        var service = box.Services.GetRequiredService<SharedTableAppService>();
        var reader = ActivatorUtilities.CreateInstance<SharedTableReader>(box.Services);
        static string Table(string value) =>
            "<div class=\"coker-table coker-table--line\"><table class=\"table\"><thead><tr><th scope=\"col\">項目</th></tr></thead>"
            + $"<tbody><tr><td>{value}</td></tr></tbody></table><div class=\"backstageType\">後台資料</div></div>";

        Require(!(await service.SaveAsync(new() { Title = "錯誤", Html = "<p>不是表格</p>" })).Success, "Content without a table was accepted.");
        Success(await service.SaveAsync(new() { Title = "價目表", Html = Table("甲"), Css = "--ct-hb:#fff;color:red;--ct-x:url(x)" }));
        var table = await box.Db.SharedTables.AsNoTracking().SingleAsync();
        Require(table.FK_WebsiteId == site && table.HasDraft && table.PublishedTime == null && table.SaveCss == "--ct-hb:#fff;",
            "Shared table draft has the wrong site, state or unvalidated styles.");
        Require(!(await service.SaveAsync(new() { Title = "價目表", Html = Table("乙") })).Success, "A duplicate shared table name was accepted.");

        var shell = WebUtility.HtmlEncode($"<p>頁首</p><div data-coker-block=\"table\" data-coker-table=\"{table.Key}\"></div>");
        var page = new WebMenu { FK_WebsiteId = site, Title = "引用頁", RouterName = "shared-table", Html = shell, SaveHtml = shell, PageText = "頁首" };
        var foreign = new WebMenu { FK_WebsiteId = otherSite, Title = "其他站台", RouterName = "shared-table", Html = shell, PageText = "不變" };
        box.Db.WebMenus.AddRange(page, foreign);
        await box.Db.SaveChangesAsync();
        Guid[] keys = [table.Key];
        Require((await reader.GetPublishedAsync(site, keys)).Count == 0, "An unpublished table reached the storefront.");

        Success(await service.SaveAsync(new() { Key = table.Key, Title = "價目表", Html = Table("乙"), Publish = true }));
        Success(await service.SaveAsync(new() { Key = table.Key, Title = "價目表", Html = Table("丙") }));
        var markup = (await reader.GetPublishedAsync(site, keys))[table.Key];
        Require(markup.Contains("乙") && !markup.Contains("丙") && !markup.Contains("後台資料"),
            "The storefront must show the published table without the draft or backstage data.");
        Require((await reader.GetPublishedAsync(otherSite, keys)).Count == 0, "A table was served to another website.");
        box.Db.ChangeTracker.Clear();
        Require((await box.Db.WebMenus.AsNoTracking().SingleAsync(row => row.Id == page.Id)).PageText!.Contains("乙")
            && (await box.Db.WebMenus.AsNoTracking().SingleAsync(row => row.Id == foreign.Id)).PageText == "不變",
            "Publishing must refresh the search text of the pages of this website only.");

        var usage = await service.GetUsageAsync(table.Key);
        Require(usage.Count == 1 && usage[0].Source == "WebMenu" && usage[0].Id == page.Id, "Shared table usage is incorrect.");
        Require(!(await service.DeleteAsync(table.Key)).Success, "A table in use was deleted.");
        box.Db.WebMenus.Remove(await box.Db.WebMenus.SingleAsync(row => row.Id == page.Id));
        await box.Db.SaveChangesAsync();
        Success(await service.DeleteAsync(table.Key));
        Require((await service.GetListAsync()).Count == 0, "The deleted table is still listed.");
    }
}
