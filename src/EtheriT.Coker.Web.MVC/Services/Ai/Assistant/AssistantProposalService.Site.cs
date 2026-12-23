using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Directory;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.Tag;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>
/// 網站結構提案（目錄、選單頁面、選單頁搬成文章）的套用。盡量沿用後台各頁的儲存服務
/// （目錄修改、選單頁面、文章、頁面內容發布）；新增目錄與舊網址比照網站匯入直接寫入。
/// 順序：目錄 → 放目錄的頁面 → 選單頁面設定 → 文章，後面的項目可以用到前面剛建立的目錄與頁面。
/// </summary>
public sealed partial class AssistantProposalService
{
    private static readonly Regex UploadImage = new("<img[^>]+src\\s*=\\s*[\"'](/upload/[^\"'?#]+)", RegexOptions.IgnoreCase);

    private static readonly Dictionary<string, string> SiteFeatures = new()
    {
        ["directory"] = "Directory", ["page"] = "CustomPage", ["menu"] = "CustomPage", ["article"] = "Article"
    };

    private static readonly Dictionary<string, string> FeatureNames = new()
    {
        ["Directory"] = "目錄管理", ["CustomPage"] = "自訂頁面", ["Article"] = "文章管理"
    };

    private async Task<object> ApplySite(AssistantProposal row, long site, long person, HashSet<long> selected,
        Dictionary<long, string> results, CancellationToken token)
    {
        var changes = JsonSerializer.Deserialize<SiteChange[]>(row.ItemsJson, Json) ?? [];
        if (selected.Any(id => changes.All(c => c.Id != id))) throw new AssistantHistoryException(400, "勾選的項目不在這份提案中。");
        // 組合提案會寫到多個功能，每一個都要有修改權。
        var available = await engine.Available(token);
        foreach (var feature in changes.Where(c => selected.Contains(c.Id)).Select(c => SiteFeatures.GetValueOrDefault(c.Kind, "CustomPage")).Distinct())
            if (available.SingleOrDefault(j => j.PageName == feature) is not { CanUpdate: true })
                throw new AssistantHistoryException(403, "目前帳號沒有「" + FeatureNames.GetValueOrDefault(feature, feature) + "」的修改權，未套用任何修改。");

        var org = await SiteStructure.OrgName(db, site, token);
        var directories = new Dictionary<long, (long Id, string Title)>();
        var pages = new Dictionary<long, long>();
        var audit = new List<object>();
        // 依附在文章之後的頁面修改（搬成文章後下架原頁面）排最後。
        static int Rank(SiteChange c) => c.Kind switch { "directory" => 0, "page" => 1, "menu" when c.DependsOn == null => 2, "article" => 3, _ => 4 };
        foreach (var change in changes.OrderBy(Rank).ThenBy(c => c.Id))
        {
            string status;
            if (!selected.Contains(change.Id)) status = "未勾選";
            else if (change.Kind == "menu" && change.DependsOn is { } article && !(results.GetValueOrDefault(article)?.StartsWith("已套用") ?? false))
                status = "對應的文章沒有複製成功，原頁面未下架";
            else
            {
                try
                {
                    status = change.Kind switch
                    {
                        "directory" => await ApplyDirectory(change, site, person, directories, token),
                        "page" => await ApplyPage(change, site, directories, pages, token),
                        "menu" => await ApplyMenu(change, site, token),
                        "article" => await ApplyArticle(change, site, person, org, pages, token),
                        _ => "這種項目目前不支援套用"
                    };
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Assistant site change failed. Proposal={Proposal} Change={Change} Kind={Kind}", row.Id, change.Id, change.Kind);
                    status = "失敗：" + Limit(ex.Message, 200);
                }
            }
            results[change.Id] = status;
            audit.Add(new { change.Id, change.Kind, change.Label, change.Before, change.After, change.TargetId, change.SourceMenuId, change.Reason, status });
        }
        return audit;
    }

    /// <summary>依名稱取得標籤 Id，沒有的比照標籤設定頁新增。</summary>
    private async Task<List<long>> EnsureTags(long site, long person, IEnumerable<string> titles, CancellationToken token)
    {
        var wanted = titles.Where(t => t.Length > 0).Distinct().ToArray();
        var existing = await db.Tags.Where(t => t.FK_WebsiteId == site && !t.IsDeleted && wanted.Contains(t.Title)).ToListAsync(token);
        var ids = new List<long>();
        foreach (var title in wanted)
        {
            var tag = existing.FirstOrDefault(t => t.Title == title);
            if (tag == null)
            {
                tag = new EtheriT.Coker.Core.Models.Tag { FK_WebsiteId = site, Title = title, CreatorUserId = person };
                db.Tags.Add(tag);
                await db.SaveChangesAsync(token);
                existing.Add(tag);
            }
            ids.Add(tag.Id);
        }
        return ids;
    }

    private async Task<string> ApplyDirectory(SiteChange change, long site, long person, Dictionary<long, (long Id, string Title)> created,
        CancellationToken token)
    {
        var include = change.Tags == null ? null : await EnsureTags(site, person, change.Tags, token);
        var exclude = change.ExcludeTags == null ? null : await EnsureTags(site, person, change.ExcludeTags, token);
        if (change.TargetId == null)
        {
            var type = change.DirectoryType ?? (int)DirectoryTypeEnum.文章;
            if (await db.Directory.AnyAsync(d => d.FK_WebsiteId == site && !d.IsDeleted && d.Type == type && d.Title == change.Title, token))
                return "已有同名的" + SiteStructure.TypeName(type) + "目錄，未新增";
            // 比照網站匯入（SiteArticleImporter.EnsureDirectoriesAsync）直接新增，才能取得新目錄的 Id 放到頁面上。
            var directory = new EtheriT.Coker.Core.Models.Directory
            {
                FK_WebsiteId = site, Title = change.Title, Description = change.Description, Type = type, Visible = true, CreatorUserId = person
            };
            db.Directory.Add(directory);
            await db.SaveChangesAsync(token);
            foreach (var id in include ?? [])
                db.Tag_Associates.Add(new Tag_Associate { FK_TId = id, FK_AId = directory.Id, Type = TagAssociateTypeEnum.目錄, CreatorUserId = person });
            foreach (var id in exclude ?? [])
                db.Tag_Associates.Add(new Tag_Associate { FK_TId = id, FK_AId = directory.Id, Type = TagAssociateTypeEnum.目錄拒絕, CreatorUserId = person });
            await db.SaveChangesAsync(token);
            created[change.Id] = (directory.Id, directory.Title ?? "");
            return "已套用";
        }

        var current = await db.Directory.AsNoTracking().SingleOrDefaultAsync(d => d.Id == change.TargetId && d.FK_WebsiteId == site && !d.IsDeleted, token);
        if (current == null) return "目錄已刪除，未修改";
        if (current.LastModificationTime != change.Snapshot) return "提案後已被修改，未覆蓋";
        var links = await db.Tag_Associates.AsNoTracking()
            .Where(a => a.FK_AId == current.Id && !a.IsDeleted && (a.Type == TagAssociateTypeEnum.目錄 || a.Type == TagAssociateTypeEnum.目錄拒絕))
            .Select(a => new { a.FK_TId, a.Type }).ToListAsync(token);
        List<TagSelectedDto> Diff(List<long>? wanted, TagAssociateTypeEnum type)
        {
            if (wanted == null) return [];
            var now = links.Where(l => l.Type == type).Select(l => l.FK_TId).ToHashSet();
            return wanted.Where(id => !now.Contains(id)).Select(id => new TagSelectedDto { FK_TId = id })
                .Concat(now.Where(id => !wanted.Contains(id)).Select(id => new TagSelectedDto { FK_TId = id, IsDeleted = true })).ToList();
        }
        // 修改沿用目錄管理頁的儲存服務（標籤增刪、廣告同步、快取清除），沒改的欄位帶回原值。
        var saved = await services.GetRequiredService<IDirectoryAppService>().AddUp(new DirectoryAddUpDto
        {
            Id = current.Id, Title = change.Title ?? current.Title, Description = change.Description ?? current.Description, Type = current.Type,
            FK_Mid = current.FK_Mid, SortBy = current.SortBy, Visible = current.Visible, ArticleTemplateKey = current.ArticleTemplateKey,
            TagSelected = Diff(include, TagAssociateTypeEnum.目錄), ReverseTagSelected = Diff(exclude, TagAssociateTypeEnum.目錄拒絕)
        });
        if (saved.Success) created[change.Id] = (current.Id, change.Title ?? current.Title ?? "");
        return saved.Success ? "已套用" : "儲存失敗：" + Limit(saved.Error ?? saved.Message, 200);
    }

    private static MenuItemDto NewMenu(string title, string route, SiteStructure.MenuRow? parent) => new()
    {
        Id = 0, Title = title, RouterName = route, PageType = PageTypeEnum.一般頁面, icon = "empty",
        // 新頁面先關閉（不顯示），使用者看過內容再自己開啟；上架才能用網址預覽。
        Visible = false, IsFromShelves = true, ShowToMenu = true, VisibleHeader = true, VisibleFooter = true, VisibleTitle = true,
        PopularVisible = true, SerNO = 500, FK_TopNodeId = parent?.Id, FK_RootNodeId = parent == null ? null : parent.RootId ?? parent.Id
    };

    /// <summary>把文章目錄元件放到頁面：既有頁面加在最下方，或新增一個先關閉的頁面。內容以頁面編輯器的「發布」寫入。</summary>
    private async Task<string> ApplyPage(SiteChange change, long site, Dictionary<long, (long Id, string Title)> directories,
        Dictionary<long, long> pages, CancellationToken token)
    {
        (long Id, string Title) directory;
        if (change.DependsOn is { } dependsOn)
        {
            if (!directories.TryGetValue(dependsOn, out directory)) return "目錄沒有建立，未放到頁面";
        }
        else
        {
            var found = await db.Directory.AsNoTracking().Where(d => d.Id == change.TargetId && d.FK_WebsiteId == site && !d.IsDeleted)
                .Select(d => new { d.Id, d.Title }).SingleOrDefaultAsync(token);
            if (found == null) return "目錄已刪除，未放到頁面";
            directory = (found.Id, found.Title ?? "");
        }
        var component = SiteStructure.ArticleDirectoryHtml(directory.Id, directory.Title);
        var menuApp = services.GetRequiredService<IWebMenuApplication>();
        long menuId;
        string html, css;
        if (change.PageMenuId is { } existing)
        {
            var menu = await db.WebMenus.AsNoTracking().Where(m => m.Id == existing && m.FK_WebsiteId == site && !m.IsDeleted)
                .Select(m => new { m.Id, m.SaveHtml, m.SaveCss }).SingleOrDefaultAsync(token);
            if (menu == null) return "頁面已刪除，未放置";
            menuId = menu.Id;
            html = HttpUtility.HtmlDecode(menu.SaveHtml ?? "") + component;
            css = menu.SaveCss ?? "";
        }
        else
        {
            var menus = await SiteStructure.Menus(db, site, token);
            if (SiteStructure.RouteError(change.RouterName, menus.Values) is { } error) return "未新增頁面：" + error;
            SiteStructure.MenuRow? parent = null;
            if (change.ParentId is { } parentId && !menus.TryGetValue(parentId, out parent)) return "上層選單已刪除，未新增頁面";
            var created = await menuApp.CreateOrEdit(NewMenu(change.Title ?? directory.Title, change.RouterName!, parent));
            if (!created.Success || !long.TryParse(created.Message, out menuId))
                return "新增頁面失敗：" + Limit(created.Error ?? created.Message, 200);
            html = component;
            css = "";
        }
        pages[change.Id] = menuId;
        var directoryCss = SiteStructure.ArticleDirectoryCss.Trim();
        if (!css.Contains(directoryCss, StringComparison.Ordinal)) css = (css.Length == 0 ? "" : css + "\n") + directoryCss;
        var saved = await menuApp.importConten(new MenuSaveContenDto { Id = checked((int)menuId), SaveHtml = html, SaveCss = css });
        if (!saved.Success) return "頁面" + (change.PageMenuId == null ? "已建立" : "") + "，但放置目錄失敗：" + Limit(saved.Error ?? saved.Message, 200);
        return change.PageMenuId == null ? "已套用（新頁面先關閉）" : "已套用";
    }

    private async Task<string> ApplyMenu(SiteChange change, long site, CancellationToken token)
    {
        var menuApp = services.GetRequiredService<IWebMenuApplication>();
        var menus = await SiteStructure.Menus(db, site, token);
        if (change.TargetId == null)
        {
            if (SiteStructure.RouteError(change.RouterName, menus.Values) is { } error) return "未新增：" + error;
            SiteStructure.MenuRow? parent = null;
            if (change.ParentId is { } parentId && !menus.TryGetValue(parentId, out parent)) return "上層選單已刪除，未新增";
            var created = await menuApp.CreateOrEdit(NewMenu(change.Title!, change.RouterName!, parent));
            return created.Success ? "已套用（先關閉）" : "新增失敗：" + Limit(created.Error ?? created.Message, 200);
        }
        var entity = await db.WebMenus.AsNoTracking().SingleOrDefaultAsync(m => m.Id == change.TargetId && m.FK_WebsiteId == site && !m.IsDeleted, token);
        if (entity == null) return "頁面已刪除，未修改";
        if (entity.LastModificationTime != change.Snapshot) return "提案後已被修改，未覆蓋";
        if (change.RouterName != null && !change.RouterName.Equals(entity.RouterName, StringComparison.OrdinalIgnoreCase)
            && SiteStructure.RouteError(change.RouterName, menus.Values.Where(m => m.Id != entity.Id)) is { } routeError)
            return "未修改：" + routeError;
        // 比照網站匯入：由資料表取回完整設定，只改提案中的欄位，再交給選單頁面的儲存服務。
        var dto = services.GetRequiredService<AutoMapper.IMapper>().Map<MenuItemDto>(entity);
        if (change.Title != null) dto.Title = change.Title;
        if (change.RouterName != null) dto.RouterName = change.RouterName;
        if (change.Open is { } open) dto.Visible = open;
        if (change.OnShelf is { } onShelf) dto.IsFromShelves = onShelf;
        var saved = await menuApp.CreateOrEdit(dto);
        return saved.Success ? "已套用" : "儲存失敗：" + Limit(saved.Error ?? saved.Message, 200);
    }

    /// <summary>選單頁複製成文章：沿用文章管理的新增與「匯入內容」（等同在編輯器發布），再綁封面圖、設定舊網址轉址。原頁面不修改。</summary>
    private async Task<string> ApplyArticle(SiteChange change, long site, long person, string org, Dictionary<long, long> pages, CancellationToken token)
    {
        var menu = await db.WebMenus.AsNoTracking().Where(m => m.Id == change.SourceMenuId && m.FK_WebsiteId == site && !m.IsDeleted)
            .Select(m => new { m.Id, m.Title, m.SubTitle, m.Description, m.RouterName, m.SaveHtml, m.SaveCss }).SingleOrDefaultAsync(token);
        if (menu == null) return "原頁面已刪除，未複製";
        if (string.IsNullOrEmpty(menu.SaveHtml)) return "原頁面沒有內容，未複製";
        var tagIds = await EnsureTags(site, person, change.Tags ?? [], token);
        var articles = services.GetRequiredService<IArticleAppService>();
        var saved = await articles.AddUp(new ArticleDto
        {
            Id = 0, Title = menu.Title, Subtitle = menu.SubTitle, Description = menu.Description, Visible = true, permanent = true,
            // 文章管理的「上架」欄位：ArticleAppService 存檔時會反轉成 RemovedFromShelves，所以 true 代表上架。
            RemovedFromShelves = true, PopularVisible = true, SerNO = 500 + (change.Order ?? 0),
            TagSelected = tagIds.Select(id => new TagSelectedDto { FK_TId = id }).ToList()
        });
        if (!saved.Success || !long.TryParse(saved.Message, out var articleId))
            return "建立文章失敗：" + Limit(saved.Error ?? saved.Message, 200);
        var notes = new List<string>();
        var content = await articles.ImportConten(new ArticleSaveContenDto { Id = checked((int)articleId), SaveHtml = menu.SaveHtml, SaveCss = menu.SaveCss ?? "" });
        if (!content.Success) notes.Add("內容複製失敗：" + Limit(content.Error ?? content.Message, 150));
        if (!await BindCover(site, person, menu.Id, HttpUtility.HtmlDecode(menu.SaveHtml), articleId, org, token))
            notes.Add("沒有找到封面圖，目錄會顯示預設圖，可到文章管理補上");
        if (!string.IsNullOrEmpty(menu.RouterName))
        {
            var listMenu = change.DependsOn is { } dependsOn && pages.TryGetValue(dependsOn, out var page) ? page : (long?)null;
            if (await RegisterOldUrls(site, person, org, menu.Id, menu.RouterName, articleId, listMenu, token) == 0)
                notes.Add("舊網址已被其他資料使用，沒有設定轉址");
        }
        var note = notes.Count == 0 ? "" : "（" + string.Join("；", notes) + "）";
        return (content.Success ? "已套用" : "文章已建立，但") + note;
    }

    /// <summary>
    /// 文章封面：原頁面的選單圖優先，沒有就用內容裡第一張本站上傳的圖片（比照網站匯入用內文第一張照片當封面）。
    /// 綁定方式同 FileUploadAppService.BindCrawlImageAsync。
    /// </summary>
    private async Task<bool> BindCover(long site, long person, long menuId, string html, long articleId, string org, CancellationToken token)
    {
        var menuImage = (int)EtheriT.Coker.Application.Dto.FileBindTypeEnum.選單圖;
        var fileId = await db.FileBinds.AsNoTracking().Where(b => b.Sid == menuId && b.type == menuImage && !b.IsDeleted && b.FK_FileUploadId != null)
            .OrderBy(b => b.SerNo).Select(b => b.FK_FileUploadId).FirstOrDefaultAsync(token);
        if (fileId == null)
        {
            var prefix = "/upload/" + org + "/";
            foreach (Match match in UploadImage.Matches(html))
            {
                var path = Uri.UnescapeDataString(match.Groups[1].Value);
                var bare = path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? "/upload/" + path[prefix.Length..] : path;
                var withOrg = prefix + bare["/upload/".Length..];
                fileId = await db.FileUploads.AsNoTracking()
                    .Where(f => f.FK_WebsiteId == site && !f.IsDeleted && !f.IsEncryption && f.DownloadFileName != null &&
                        (f.DownloadFileName == bare || f.DownloadFileName == withOrg ||
                         f.DownloadFileName.StartsWith(bare + ":") || f.DownloadFileName.StartsWith(withOrg + ":")))
                    .OrderBy(f => f.Id).Select(f => (long?)f.Id).FirstOrDefaultAsync(token);
                if (fileId != null) break;
            }
        }
        if (fileId == null) return false;
        var file = await db.FileUploads.AsNoTracking().Where(f => f.Id == fileId && f.FK_WebsiteId == site && !f.IsDeleted)
            .Select(f => new { f.Id, f.OriginalFileName }).SingleOrDefaultAsync(token);
        if (file == null) return false;
        var bindType = (int)EtheriT.Coker.Application.Dto.FileBindTypeEnum.文章管理;
        if (await db.FileBinds.AnyAsync(b => !b.IsDeleted && b.Sid == articleId && b.type == bindType && b.FK_FileUploadId == file.Id, token)) return true;
        var bind = new FileBind
        {
            Guid = Guid.NewGuid(), Name = file.OriginalFileName, Sid = articleId, type = bindType, num = 1,
            SerNo = (await db.FileBinds.Where(b => !b.IsDeleted && b.Sid == articleId && b.type == bindType).MaxAsync(b => (int?)b.SerNo, token) ?? -1) + 1,
            MediaLink = "", FK_FileUploadId = file.Id, IsVisible = true, AreaKey = ""
        };
        db.FileBinds.Add(bind);
        user.setOptionParameter(bind, person);
        await db.SaveChangesAsync(token);
        return true;
    }

    /// <summary>
    /// 舊網址轉址（SiteOldUrls）：前台找不到頁面時才查這張表，所以原頁面還在時不受影響，下架後就自動轉到新文章。
    /// 登記本站每個網域下原頁面的網址；原本指向這個選單頁的舊網址（例如網站匯入時記下的舊站網址）也改指向文章。
    /// </summary>
    private async Task<int> RegisterOldUrls(long site, long person, string org, long menuId, string route, long articleId, long? listMenu,
        CancellationToken token)
    {
        var defaultUrl = await db.Websites.AsNoTracking().Where(w => w.Id == site).Select(w => w.DefaultUrl).SingleOrDefaultAsync(token);
        var alternates = await db.WebsiteAlternateUrls.AsNoTracking().Where(u => u.FK_WebsiteId == site && !u.IsDeleted)
            .Select(u => u.Url).ToListAsync(token);
        var rows = db.SiteOldUrls.Where(o => o.FK_WebsiteId == site && !o.IsDeleted);
        var count = 0;
        foreach (var old in await rows.Where(o => o.Kind == OldUrlKind.Menu && o.TargetId == menuId).ToListAsync(token))
        {
            old.Kind = OldUrlKind.Article; old.TargetId = articleId; old.ListMenuId = listMenu; old.IsManual = true;
            user.setOptionParameter(old, person);
            count++;
        }
        var path = SiteStructure.Url(org, route);
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in alternates.Append(defaultUrl ?? ""))
        {
            if (!Uri.TryCreate(root?.Trim(), UriKind.Absolute, out var origin) || origin.Scheme is not ("http" or "https")) continue;
            var url = new Uri(new Uri(origin.GetLeftPart(UriPartial.Authority)), path);
            var key = OldUrlRedirect.Key(url);
            var hash = OldUrlRedirect.Hash(key);
            if (!done.Add(hash)) continue;
            var row = await rows.SingleOrDefaultAsync(o => o.Hash == hash, token);
            if (row == null)
            {
                row = new SiteOldUrl { FK_WebsiteId = site, Hash = hash, MatchKey = key };
                db.SiteOldUrls.Add(row);
            }
            // 已經屬於別的頁面、文章、商品或檔案的舊網址不搶過來。
            else if (!(row.Kind == OldUrlKind.Menu && row.TargetId == menuId) && !(row.Kind == OldUrlKind.Article && row.TargetId == articleId)) continue;
            row.OriginalUrl = url.AbsoluteUri; row.Kind = OldUrlKind.Article; row.TargetId = articleId; row.ListMenuId = listMenu;
            row.DetailHash = null; row.IsManual = true;
            user.setOptionParameter(row, person);
            count++;
        }
        await db.SaveChangesAsync(token);
        return count;
    }
}
