using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using EtheriT.Assistant.Core;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai.Assistant;

/// <summary>
/// 網站結構提案（目錄、選單頁面、選單頁搬成文章）的一筆修改。Kind：directory／page／menu／article。
/// Label、Before、After 是確認卡顯示的文字；其餘欄位是套用時需要的資料。DependsOn 指向同一份提案中必須先完成的那一筆。
/// </summary>
public sealed record SiteChange(long Id, string Kind, string Label, string Before, string After, string Reason)
{
    public long? TargetId { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public int? DirectoryType { get; init; }
    public string[]? Tags { get; init; }
    public string[]? ExcludeTags { get; init; }
    public long? PageMenuId { get; init; }
    public string? RouterName { get; init; }
    public long? ParentId { get; init; }
    public bool? Open { get; init; }
    public bool? OnShelf { get; init; }
    public long? SourceMenuId { get; init; }
    public long? DependsOn { get; init; }
    public int? Order { get; init; }
    public DateTime? Snapshot { get; init; }
}

/// <summary>選單、目錄工具共用的讀取與檢查。</summary>
internal static class SiteStructure
{
    public const int MenuTitleMax = 100;
    public const int DirectoryTitleMax = 60;
    public const int DirectoryDescriptionMax = 150;

    public sealed record MenuRow(long Id, string? Title, long? ParentId, long? RootId, string RouterName, PageTypeEnum PageType,
        bool Visible, bool RemovedFromShelves, bool ShowToMenu, bool HasContent, int SerNO, DateTime? LastModificationTime);

    public static async Task<Dictionary<long, MenuRow>> Menus(CokerDbContext db, long site, CancellationToken token) =>
        await db.WebMenus.AsNoTracking().Where(m => m.FK_WebsiteId == site && !m.IsDeleted)
            .Select(m => new MenuRow(m.Id, m.Title, m.FK_TopNodeId, m.FK_RootNodeId, m.RouterName ?? "", m.PageType, m.Visible,
                m.RemovedFromShelves, m.ShowToMenu, m.SaveHtml != null && m.SaveHtml != "", m.SerNO, m.LastModificationTime))
            .ToDictionaryAsync(m => m.Id, token);

    public static string Path(IReadOnlyDictionary<long, MenuRow> menus, long id)
    {
        var parts = new List<string>();
        var seen = new HashSet<long>();
        long? current = id;
        while (current is { } value && seen.Add(value) && menus.TryGetValue(value, out var row))
        {
            parts.Add(string.IsNullOrWhiteSpace(row.Title) ? "（未命名）" : row.Title.Trim());
            current = row.ParentId;
        }
        parts.Reverse();
        return string.Join(" > ", parts);
    }

    public static async Task<string> OrgName(CokerDbContext db, long site, CancellationToken token) =>
        await db.Websites.AsNoTracking().Where(w => w.Id == site && !w.IsDeleted).Select(w => w.OrgName).SingleOrDefaultAsync(token) ?? "";

    public static string Url(string org, string route) => "/" + PublicUrlRules.MenuPath(org, route);

    /// <summary>新頁面的路徑名稱：比照網站匯入的命名規則（英文與數字，1 到 3 個單字用 - 連接），不能和既有頁面重複。</summary>
    public static string? RouteError(string? route, IEnumerable<MenuRow> menus, IEnumerable<string>? reserved = null)
    {
        var used = new HashSet<string>(menus.Select(m => m.RouterName).Where(r => r.Length > 0), StringComparer.OrdinalIgnoreCase);
        foreach (var r in reserved ?? []) used.Add(r);
        return SiteRouteNamer.RejectReason(route, used) is { } reason ? "路徑名稱「" + route + "」不能用：" + reason + "。請改用其他英文路徑名稱。" : null;
    }

    public static long? Id(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt64(out var id) && id > 0 ? id : null;

    public static bool? Flag(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var v) ? v.ValueKind switch
        { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;

    public static string[]? Titles(JsonElement item, string name)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) return null;
        var titles = list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())
            .Where(x => x.Length > 0).Distinct().ToArray();
        foreach (var title in titles)
            if (TagSetProposalTool.CheckTitle(title, TagSetProposalTool.TagTitleMax, "標籤") is { } error) throw new AssistantToolException(error);
        return titles;
    }

    public static string TagText(IReadOnlyCollection<string> tags, IReadOnlySet<string> existing) =>
        tags.Count == 0 ? "（無）" : string.Join("、", tags.Select(t => existing.Contains(t) ? t : t + "（新標籤）"));

    public static async Task<HashSet<string>> TagTitles(CokerDbContext db, long site, CancellationToken token) =>
        (await db.Tags.AsNoTracking().Where(t => t.FK_WebsiteId == site && !t.IsDeleted).Select(t => t.Title).ToListAsync(token))
            .ToHashSet(StringComparer.Ordinal);

    public static string TypeName(int type) => Enum.IsDefined(typeof(DirectoryTypeEnum), type) ? ((DirectoryTypeEnum)type).ToString() : type.ToString();

    // 目錄卡片樣板裡的 SVG 佔位圖：選單存檔只收 PNG／JPEG／GIF／WebP／BMP，比照網站匯入清空。
    private static readonly Regex SvgPlaceholder = new("src\\s*=\\s*([\"'])data:image/svg\\+xml[^\"']*\\1", RegexOptions.IgnoreCase);
    private const string FrameStart = "<div data-shownum=\"24\" class=\"frame type_change_frame catalog_frame";

    /// <summary>文章目錄元件：沿用網站匯入的內建文章列表版面（SiteBuiltInTemplates），填入目錄編號與名稱。</summary>
    public static string ArticleDirectoryHtml(long directoryId, string title)
    {
        var html = SvgPlaceholder.Replace(SiteBuiltInTemplates.ArticleDirectoryHtml, "src=\"\"");
        if (!html.Contains(FrameStart, StringComparison.Ordinal)) throw new InvalidOperationException("內建文章目錄版面已變更，找不到目錄區塊。");
        return html.Replace(FrameStart, "<div data-shownum=\"24\" data-dirid=\"" + directoryId + "\" data-diridname=\"" +
            HttpUtility.HtmlAttributeEncode(title) + "\" class=\"frame type_change_frame catalog_frame");
    }

    public static string ArticleDirectoryCss => SiteBuiltInTemplates.ArticleDirectoryCss;

    /// <summary>
    /// 放置目錄的頁面：{"menuId":12} 放到既有頁面最下方；{"newTitle":"最新消息","routerName":"news","parentId":3} 新增頁面（先關閉）。
    /// </summary>
    public static (long? MenuId, string? NewTitle, string? Route, long? ParentId)? Placement(JsonElement item, IReadOnlyDictionary<long, MenuRow> menus,
        IEnumerable<string>? reservedRoutes = null)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("page", out var page) || page.ValueKind != JsonValueKind.Object) return null;
        if (Id(page, "menuId") is { } menuId)
        {
            if (!menus.TryGetValue(menuId, out var menu)) throw new AssistantToolException("本站找不到選單頁面 Id " + menuId + "。請先用 menus.list 取得正確的 Id。");
            if (menu.PageType != PageTypeEnum.一般頁面 && menu.PageType != PageTypeEnum.首頁)
                throw new AssistantToolException("選單「" + menu.Title + "」是 " + menu.PageType + "，不能放目錄。請選一般頁面，或新增頁面。");
            return (menuId, null, null, null);
        }
        var title = CokerAssistantToolbox.Text(page, "newTitle", MenuTitleMax) ?? CokerAssistantToolbox.Text(page, "title", MenuTitleMax);
        if (title == null) throw new AssistantToolException("page 要填 menuId（放到既有頁面），或 newTitle 與 routerName（新增頁面）。");
        var route = CokerAssistantToolbox.Text(page, "routerName", 50);
        if (RouteError(route, menus.Values, reservedRoutes) is { } error) throw new AssistantToolException(error);
        var parent = Id(page, "parentId");
        if (parent != null && !menus.ContainsKey(parent.Value))
            throw new AssistantToolException("本站找不到上層選單 Id " + parent + "。請先用 menus.list 取得正確的 Id。");
        return (null, title, route, parent);
    }

    public static string PlacementText(IReadOnlyDictionary<long, MenuRow> menus, long? menuId, string? newTitle, string? route, long? parentId, string org) =>
        menuId is { } id ? "放到頁面「" + Path(menus, id) + "」最下方"
            : "新增頁面「" + (parentId is { } p ? Path(menus, p) + " > " : "") + newTitle + "」（" + Url(org, route ?? "") + "，先關閉，確認後再開啟）";
}

public sealed class MenuListTool(CokerDbContext db, AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "列出選單頁面";
    public const int MaxRows = 80;
    public string? Feature => "CustomPage";
    public bool RequiresUpdate => false;
    public AssistantToolDefinition Definition { get; } = new("menus.list",
        "列出本站選單頁面（自訂頁面）的結構：Id、名稱、路徑（上層 > 本頁）、上層 Id、網址、類型、是否開啟、是否上架、是否顯示於主選單、有沒有內容、子頁數。" +
        "沒有篩選時只列最上兩層；keyword 篩選名稱（所有層），parentId 列出某個選單的直接子頁。只讀取。",
        "{\"keyword\":\"\",\"parentId\":null}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "CustomPage", false, token);
        var site = context.Caller.SiteId;
        var menus = await SiteStructure.Menus(db, site, token);
        var org = await SiteStructure.OrgName(db, site, token);
        var keyword = CokerAssistantToolbox.Text(args, "keyword", 50);
        var parent = SiteStructure.Id(args, "parentId");
        IEnumerable<SiteStructure.MenuRow> rows = menus.Values;
        if (keyword != null) rows = rows.Where(m => m.Title != null && m.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        // 選單可能有上百頁：沒有篩選時只列最上兩層，更深的用 parentId 展開（只列直接子頁），避免一次塞爆對話。
        if (parent != null) rows = rows.Where(m => m.ParentId == parent);
        else if (keyword == null) rows = rows.Where(m => m.ParentId == null || menus.GetValueOrDefault(m.ParentId.Value)?.ParentId == null);
        var list = rows.OrderBy(m => SiteStructure.Path(menus, m.Id)).ThenBy(m => m.SerNO).ToList();
        var result = list.Take(MaxRows).Select(m => new
        {
            m.Id, m.Title, path = SiteStructure.Path(menus, m.Id), m.ParentId,
            url = m.RouterName.Length == 0 ? null : SiteStructure.Url(org, m.RouterName), type = m.PageType.ToString(),
            open = m.Visible, onShelf = !m.RemovedFromShelves, m.ShowToMenu, m.HasContent,
            children = menus.Values.Count(c => c.ParentId == m.Id)
        }).ToArray();
        return new("read", "符合的選單頁面共 " + list.Count + " 個" + (list.Count > MaxRows ? "，只列出前 " + MaxRows + " 個" : "") +
            "。只讀取。要新增或修改頁面用 menus.propose；要把多個頁面整併成文章目錄用 menus.toArticles。", new { total = list.Count, menus = result });
    }
}

public sealed class DirectoryListTool(CokerDbContext db, AssistantEngine engine) : ICokerAssistantTool
{
    public string Title => "列出目錄";
    public const int MaxRows = 100;
    public string? Feature => "Directory";
    public bool RequiresUpdate => false;
    public AssistantToolDefinition Definition { get; } = new("directories.list",
        "列出本站目錄：Id、名稱、描述、類型（商品／文章／選單／廣告）、是否顯示、要顯示的標籤、排除的標籤。可用 keyword 篩選名稱、type 篩選類型。只讀取。",
        "{\"keyword\":\"\",\"type\":\"文章\"}", AssistantToolKind.Read);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "Directory", false, token);
        var site = context.Caller.SiteId;
        var keyword = CokerAssistantToolbox.Text(args, "keyword", 60);
        var typeText = CokerAssistantToolbox.Text(args, "type", 10);
        var query = db.Directory.AsNoTracking().Where(d => d.FK_WebsiteId == site && !d.IsDeleted);
        if (keyword != null) query = query.Where(d => d.Title != null && d.Title.Contains(keyword));
        if (typeText != null && Enum.TryParse<DirectoryTypeEnum>(typeText, out var type)) query = query.Where(d => d.Type == (int)type);
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(d => d.Id).Take(MaxRows).Select(d => new
        {
            d.Id, d.Title, d.Description, d.Type, d.Visible,
            Tags = (from a in db.Tag_Associates join t in db.Tags on a.FK_TId equals t.Id
                    where a.FK_AId == d.Id && a.Type == TagAssociateTypeEnum.目錄 && !a.IsDeleted && !t.IsDeleted select t.Title).ToList(),
            ExcludeTags = (from a in db.Tag_Associates join t in db.Tags on a.FK_TId equals t.Id
                           where a.FK_AId == d.Id && a.Type == TagAssociateTypeEnum.目錄拒絕 && !a.IsDeleted && !t.IsDeleted select t.Title).ToList()
        }).ToArrayAsync(token);
        return new("read", "符合的目錄共 " + total + " 個" + (total > MaxRows ? "，只列出前 " + MaxRows + " 個" : "") + "。只讀取。",
            new { total, directories = rows.Select(d => new { d.Id, d.Title, d.Description, type = SiteStructure.TypeName(d.Type), d.Visible, d.Tags, d.ExcludeTags }) });
    }
}

public sealed class DirectoryProposalTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "新增或修改目錄，並可放到選單頁面（需按鈕確認）";
    public const string Action = "directories.set";
    public const int MaxItems = 10;
    public string? Feature => "Directory";
    public bool RequiresUpdate => true;
    public IReadOnlyList<string> Covers => ["Directory", "CustomPage"];
    public AssistantToolDefinition Definition { get; } = new("directories.propose",
        "提出新增或修改目錄的提案。新增填 title、type（文章或商品）、tags（要顯示的標籤名稱，沒有的標籤會一起新增），可填 description、excludeTags；" +
        "修改填 directoryId（來自 directories.list）與要改的欄位，tags／excludeTags 填寫時代表修改後的完整清單。" +
        "文章目錄可以用 page 放到選單頁面：{\"menuId\":12} 放到既有頁面最下方，或 {\"newTitle\":\"最新消息\",\"routerName\":\"news\",\"parentId\":3} 新增頁面（parentId 不填就是最上層；" +
        "routerName 用 1 到 3 個英文單字，以 - 連接）。新頁面會先關閉，回覆要說明確認後要到選單頁面開啟。" +
        "放在哪個選單底下不清楚時，先用 menus.list 列出選單問使用者，確定後再提案。商品目錄目前只能建立，要放到頁面請使用者在頁面編輯器加入目錄元件。",
        "{\"items\":[{\"title\":\"產品介紹\",\"type\":\"文章\",\"tags\":[\"產品介紹\"],\"page\":{\"newTitle\":\"產品介紹\",\"routerName\":\"products\",\"parentId\":3},\"reason\":\"\"}]}",
        AssistantToolKind.Propose);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "Directory", true, token);
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array ||
            list.GetArrayLength() is < 1 or > MaxItems)
            throw new AssistantToolException("items 必須是 1 到 " + MaxItems + " 筆的陣列。");
        var site = context.Caller.SiteId;
        var menus = await SiteStructure.Menus(db, site, token);
        var org = await SiteStructure.OrgName(db, site, token);
        var tagTitles = await SiteStructure.TagTitles(db, site, token);
        var changes = new List<SiteChange>();
        var routes = new List<string>();
        foreach (var item in list.EnumerateArray())
        {
            var reason = CokerAssistantToolbox.Text(item, "reason", 200) ?? "";
            var title = CokerAssistantToolbox.Text(item, "title", 200);
            if (title != null && title.Length > SiteStructure.DirectoryTitleMax) throw new AssistantToolException("目錄名稱「" + title + "」超過 60 字。");
            var description = CokerAssistantToolbox.Text(item, "description", 500);
            if (description != null && description.Length > SiteStructure.DirectoryDescriptionMax) throw new AssistantToolException("目錄描述超過 150 字。");
            var tags = SiteStructure.Titles(item, "tags");
            var exclude = SiteStructure.Titles(item, "excludeTags");
            var placement = SiteStructure.Placement(item, menus, routes);
            if (placement?.Route is { } route) routes.Add(route);
            var directoryId = SiteStructure.Id(item, "directoryId");
            long changeId = changes.Count + 1;
            int type;
            string dirTitle;
            if (directoryId == null)
            {
                if (title == null) throw new AssistantToolException("新增目錄要填 title。");
                var typeText = CokerAssistantToolbox.Text(item, "type", 10);
                if (typeText is not ("文章" or "商品")) throw new AssistantToolException("新增目錄的 type 要填「文章」或「商品」。");
                if (tags == null || tags.Length == 0) throw new AssistantToolException("新增目錄要填 tags：內容貼了這些標籤才會出現在目錄。");
                type = (int)Enum.Parse<DirectoryTypeEnum>(typeText);
                dirTitle = title;
                changes.Add(new(changeId, "directory", "新增" + typeText + "目錄「" + title + "」", "（新目錄）",
                    "顯示標籤：" + SiteStructure.TagText(tags, tagTitles) + (exclude is { Length: > 0 } ? "；排除：" + SiteStructure.TagText(exclude, tagTitles) : "") +
                    (description == null ? "" : "；描述：" + description), reason)
                { Title = title, Description = description, DirectoryType = type, Tags = tags, ExcludeTags = exclude ?? [] });
            }
            else
            {
                var current = await db.Directory.AsNoTracking().Where(d => d.Id == directoryId && d.FK_WebsiteId == site && !d.IsDeleted)
                    .Select(d => new
                    {
                        d.Id, d.Title, d.Description, d.Type, d.LastModificationTime,
                        Tags = (from a in db.Tag_Associates join t in db.Tags on a.FK_TId equals t.Id
                                where a.FK_AId == d.Id && a.Type == TagAssociateTypeEnum.目錄 && !a.IsDeleted && !t.IsDeleted select t.Title).ToList(),
                        Exclude = (from a in db.Tag_Associates join t in db.Tags on a.FK_TId equals t.Id
                                   where a.FK_AId == d.Id && a.Type == TagAssociateTypeEnum.目錄拒絕 && !a.IsDeleted && !t.IsDeleted select t.Title).ToList()
                    }).SingleOrDefaultAsync(token)
                    ?? throw new AssistantToolException("本站找不到目錄 Id " + directoryId + "。請先用 directories.list 取得正確的 Id。");
                type = current.Type;
                dirTitle = title ?? current.Title ?? "";
                var before = new List<string>();
                var after = new List<string>();
                if (title != null && title != current.Title) { before.Add("名稱：" + current.Title); after.Add("名稱：" + title); }
                if (description != null && description != current.Description) { before.Add("描述：" + (current.Description ?? "（空白）")); after.Add("描述：" + description); }
                if (tags != null && !tags.ToHashSet().SetEquals(current.Tags)) { before.Add("顯示標籤：" + SiteStructure.TagText(current.Tags, tagTitles)); after.Add("顯示標籤：" + SiteStructure.TagText(tags, tagTitles)); }
                if (exclude != null && !exclude.ToHashSet().SetEquals(current.Exclude)) { before.Add("排除：" + SiteStructure.TagText(current.Exclude, tagTitles)); after.Add("排除：" + SiteStructure.TagText(exclude, tagTitles)); }
                if (before.Count > 0)
                    changes.Add(new(changeId, "directory", "目錄「" + current.Title + "」", string.Join("；", before), string.Join("；", after), reason)
                    {
                        TargetId = current.Id, Title = title, Description = description, DirectoryType = type,
                        Tags = tags, ExcludeTags = exclude, Snapshot = current.LastModificationTime
                    });
                else if (placement == null) continue;
            }
            if (placement is { } p)
            {
                if (type != (int)DirectoryTypeEnum.文章)
                    throw new AssistantToolException("目前只能把文章目錄放到頁面；商品目錄請使用者在頁面編輯器加入目錄元件。");
                var created = changes.LastOrDefault()?.Id == changeId && directoryId == null;
                changes.Add(new(changes.Count + 1, "page", "目錄「" + dirTitle + "」放到頁面", p.MenuId is { } m ? SiteStructure.Path(menus, m) : "（新頁面）",
                    SiteStructure.PlacementText(menus, p.MenuId, p.NewTitle, p.Route, p.ParentId, org), reason)
                {
                    TargetId = created ? null : directoryId, DependsOn = created ? changeId : null, Title = p.NewTitle ?? dirTitle,
                    PageMenuId = p.MenuId, RouterName = p.Route, ParentId = p.ParentId
                });
            }
        }
        if (changes.Count == 0) return new("no-change", "這些目錄目前的設定已經和要求相同，不需要修改。");
        var proposal = await proposals.Create(context, Action, "Directory", "目錄設定（" + changes.Count + " 筆）", changes, token);
        var newPage = changes.Any(c => c.Kind == "page" && c.PageMenuId == null);
        return new("proposed", "已產生 " + changes.Count + " 筆目錄修改提案，尚未寫入。請使用者在下方確認卡核對、勾選後按確認。" +
            (newPage ? "新增的頁面確認後會先關閉，回覆要說明已建立但尚未開啟，使用者確認內容後再到選單頁面開啟。" : ""),
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.Label, c.Before, c.After }) },
            [new AssistantUiAction("Directory", "核對並確認目錄修改", "proposal", proposal.Id, proposal.Revision)]);
    }
}

public sealed class MenuProposalTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "新增或修改選單頁面（需按鈕確認）";
    public const string Action = "menus.set";
    public const int MaxItems = 30;
    public string? Feature => "CustomPage";
    public bool RequiresUpdate => true;
    public AssistantToolDefinition Definition { get; } = new("menus.propose",
        "提出新增或修改選單頁面的提案（只處理頁面設定，不改頁面內容）。新增填 title、routerName（1 到 3 個英文單字，以 - 連接），parentId 不填就是最上層；新頁面會先關閉。" +
        "修改填 menuId（來自 menus.list）與要改的欄位：title、routerName、open（是否開啟）、onShelf（是否上架，false 就是下架）。" +
        "使用者明確要求才開啟或下架頁面。下架後原本的網址會找不到頁面；用 menus.toArticles 搬成文章的頁面，舊網址會自動轉到新文章。",
        "{\"items\":[{\"title\":\"最新消息\",\"routerName\":\"news\",\"parentId\":3,\"reason\":\"\"},{\"menuId\":12,\"onShelf\":false,\"reason\":\"\"}]}",
        AssistantToolKind.Propose);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        await CokerAssistantToolbox.Require(engine, "CustomPage", true, token);
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array ||
            list.GetArrayLength() is < 1 or > MaxItems)
            throw new AssistantToolException("items 必須是 1 到 " + MaxItems + " 筆的陣列。");
        var site = context.Caller.SiteId;
        var menus = await SiteStructure.Menus(db, site, token);
        var org = await SiteStructure.OrgName(db, site, token);
        var redirected = await db.SiteOldUrls.AsNoTracking().Where(o => o.FK_WebsiteId == site && !o.IsDeleted && o.Kind == EtheriT.Coker.Core.Models.OldUrlKind.Article)
            .Select(o => o.OriginalUrl).ToListAsync(token);
        var changes = new List<SiteChange>();
        var routes = new List<string>();
        foreach (var item in list.EnumerateArray())
        {
            var reason = CokerAssistantToolbox.Text(item, "reason", 200) ?? "";
            var title = CokerAssistantToolbox.Text(item, "title", SiteStructure.MenuTitleMax + 1);
            if (title != null && title.Length > SiteStructure.MenuTitleMax) throw new AssistantToolException("頁面名稱「" + title + "」太長。");
            var route = CokerAssistantToolbox.Text(item, "routerName", 60);
            var menuId = SiteStructure.Id(item, "menuId");
            if (menuId == null)
            {
                if (title == null) throw new AssistantToolException("新增頁面要填 title。");
                if (SiteStructure.RouteError(route, menus.Values, routes) is { } error) throw new AssistantToolException(error);
                routes.Add(route!);
                var parent = SiteStructure.Id(item, "parentId");
                if (parent != null && !menus.ContainsKey(parent.Value))
                    throw new AssistantToolException("本站找不到上層選單 Id " + parent + "。請先用 menus.list 取得正確的 Id。");
                changes.Add(new(changes.Count + 1, "menu", "新增頁面「" + title + "」", "（新頁面）",
                    (parent is { } p ? "位置：" + SiteStructure.Path(menus, p) + " > " + title : "位置：最上層") + "；網址：" + SiteStructure.Url(org, route!) + "；先關閉", reason)
                { Title = title, RouterName = route, ParentId = parent });
                continue;
            }
            if (!menus.TryGetValue(menuId.Value, out var menu))
                throw new AssistantToolException("本站找不到選單頁面 Id " + menuId + "。請先用 menus.list 取得正確的 Id。");
            var open = SiteStructure.Flag(item, "open");
            var onShelf = SiteStructure.Flag(item, "onShelf");
            if (route != null && !route.Equals(menu.RouterName, StringComparison.OrdinalIgnoreCase)
                && SiteStructure.RouteError(route, menus.Values.Where(m => m.Id != menu.Id), routes) is { } routeError)
                throw new AssistantToolException(routeError);
            var before = new List<string>();
            var after = new List<string>();
            if (title != null && title != menu.Title) { before.Add("名稱：" + menu.Title); after.Add("名稱：" + title); }
            if (route != null && route != menu.RouterName)
            {
                routes.Add(route);
                before.Add("網址：" + SiteStructure.Url(org, menu.RouterName)); after.Add("網址：" + SiteStructure.Url(org, route) + "（舊網址會找不到頁面）");
            }
            if (open != null && open != menu.Visible) { before.Add(menu.Visible ? "開啟" : "關閉"); after.Add(open.Value ? "開啟" : "關閉"); }
            if (onShelf != null && onShelf == menu.RemovedFromShelves)
            {
                before.Add(menu.RemovedFromShelves ? "已下架" : "上架中");
                var path = SiteStructure.Url(org, menu.RouterName);
                var hasRedirect = redirected.Any(u => Uri.TryCreate(u, UriKind.Absolute, out var x) && x.AbsolutePath.TrimEnd('/').Equals(path, StringComparison.OrdinalIgnoreCase));
                after.Add(onShelf.Value ? "上架" : "下架" + (hasRedirect ? "（舊網址會轉到搬過去的文章）" : "（原本的網址會找不到頁面）"));
            }
            if (before.Count == 0) continue;
            changes.Add(new(changes.Count + 1, "menu", "頁面「" + SiteStructure.Path(menus, menu.Id) + "」", string.Join("；", before), string.Join("；", after), reason)
            { TargetId = menu.Id, Title = title, RouterName = route, Open = open, OnShelf = onShelf, Snapshot = menu.LastModificationTime });
        }
        if (changes.Count == 0) return new("no-change", "這些頁面目前的設定已經和要求相同，不需要修改。");
        var proposal = await proposals.Create(context, Action, "CustomPage", "選單頁面（" + changes.Count + " 筆）", changes, token);
        var created = changes.Any(c => c.TargetId == null);
        return new("proposed", "已產生 " + changes.Count + " 筆選單頁面提案，尚未寫入。請使用者在下方確認卡核對、勾選後按確認。" +
            (created ? "新增的頁面確認後會先關閉，回覆要說明已建立但尚未開啟。" : ""),
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.Label, c.Before, c.After }) },
            [new AssistantUiAction("CustomPage", "核對並確認選單頁面修改", "proposal", proposal.Id, proposal.Revision)]);
    }
}

public sealed class MenuToArticlesTool(CokerDbContext db, AssistantEngine engine, AssistantProposalService proposals) : ICokerAssistantTool
{
    public string Title => "把多個選單頁面整併成文章目錄（需按鈕確認）";
    public const string Action = "menus.toArticles";
    public const int MaxPages = 30;
    public string? Feature => "Article";
    public bool RequiresUpdate => true;
    public IReadOnlyList<string> Covers => ["Article", "Directory", "CustomPage"];
    public AssistantToolDefinition Definition { get; } = new("menus.toArticles",
        "把多個選單頁面複製成文章，並建立文章目錄放到頁面上，一張確認卡完成。menuIds：要搬的頁面 Id（來自 menus.list）；" +
        "tag：目錄用的標籤名稱（每篇文章都會貼上，沒有會新增）；directoryTitle：目錄名稱；" +
        "page：目錄要放的頁面，{\"menuId\":12} 放到既有頁面最下方，或 {\"newTitle\":\"產品介紹\",\"routerName\":\"products\",\"parentId\":3} 新增頁面（先關閉）；" +
        "articleTags：可選，依每頁內容建議的其他標籤 [{\"menuId\":21,\"tags\":[\"機油\"]}]，優先用 tags.list 裡已有的標籤。" +
        "takeDownSources：使用者說原本的頁面不要了、選單下面不要再有子選單時填 true，文章複製成功後下架原頁面（舊網址會轉到新文章）；沒說就不填，原頁面保留。" +
        "頁面內容、圖片由系統直接複製，文章標題沿用原頁面名稱，不需要也不要問使用者頁面內容或標題。" +
        "menuIds 用 menus.list（parentId 可列出某選單底下的頁面）自己找；只有放在哪個頁面完全無法判斷時才問使用者，問一次，其他細節自己決定後直接提案，使用者可以在確認卡取消勾選。" +
        "回覆要說明新頁面先關閉，使用者看過後再開啟；沒有下架原頁面時，說明要不要下架可以之後再說。",
        "{\"menuIds\":[21,22,23],\"tag\":\"產品介紹\",\"directoryTitle\":\"產品介紹\",\"page\":{\"menuId\":20},\"articleTags\":[{\"menuId\":21,\"tags\":[\"機油\"]}],\"takeDownSources\":false,\"reason\":\"\"}",
        AssistantToolKind.Propose);

    private static readonly Regex FormTag = new("<form[\\s>]|&lt;form[\\s&]", RegexOptions.IgnoreCase);

    public async Task<AssistantToolOutcome> InvokeAsync(JsonElement args, AssistantToolContext context, CancellationToken token)
    {
        foreach (var feature in new[] { "Article", "Directory", "CustomPage" })
            await CokerAssistantToolbox.Require(engine, feature, true, token);
        if (args.ValueKind != JsonValueKind.Object) throw new AssistantToolException("參數必須是物件。");
        var ids = args.TryGetProperty("menuIds", out var idList) && idList.ValueKind == JsonValueKind.Array
            ? idList.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt64(out _)).Select(x => x.GetInt64()).Distinct().ToArray() : [];
        if (ids.Length is < 1 or > MaxPages) throw new AssistantToolException("menuIds 必須是 1 到 " + MaxPages + " 個頁面 Id。");
        var tag = CokerAssistantToolbox.Text(args, "tag", 60);
        if (TagSetProposalTool.CheckTitle(tag, TagSetProposalTool.TagTitleMax, "標籤") is { } tagError) throw new AssistantToolException("tag：" + tagError);
        var directoryTitle = CokerAssistantToolbox.Text(args, "directoryTitle", 200) ?? tag!;
        if (directoryTitle.Length > SiteStructure.DirectoryTitleMax) throw new AssistantToolException("目錄名稱超過 60 字。");
        var reason = CokerAssistantToolbox.Text(args, "reason", 200) ?? "";
        var takeDown = SiteStructure.Flag(args, "takeDownSources") == true;

        var site = context.Caller.SiteId;
        var menus = await SiteStructure.Menus(db, site, token);
        var org = await SiteStructure.OrgName(db, site, token);
        var tagTitles = await SiteStructure.TagTitles(db, site, token);
        var placement = SiteStructure.Placement(args, menus)
            ?? throw new AssistantToolException("要填 page：目錄放在哪個頁面。不確定放在哪個選單底下時，先用 menus.list 列出選單和使用者確認。");
        if (placement.MenuId is { } target && ids.Contains(target)) throw new AssistantToolException("目錄不能放在要搬走的頁面上。");
        var missing = ids.Where(id => !menus.ContainsKey(id)).ToArray();
        if (missing.Length > 0) throw new AssistantToolException("本站找不到這些選單頁面 Id：" + string.Join("、", missing) + "。請先用 menus.list 取得正確的 Id。");

        var extra = new Dictionary<long, string[]>();
        if (args.TryGetProperty("articleTags", out var extraList) && extraList.ValueKind == JsonValueKind.Array)
            foreach (var item in extraList.EnumerateArray())
                if (SiteStructure.Id(item, "menuId") is { } id && ids.Contains(id))
                    extra[id] = (SiteStructure.Titles(item, "tags") ?? []).Where(t => t != tag).ToArray();

        var contents = await db.WebMenus.AsNoTracking().Where(m => ids.Contains(m.Id))
            .Select(m => new { m.Id, m.SaveHtml }).ToDictionaryAsync(m => m.Id, m => m.SaveHtml ?? "", token);
        var changes = new List<SiteChange>
        {
            new(1, "directory", "新增文章目錄「" + directoryTitle + "」", "（新目錄）", "顯示標籤：" + SiteStructure.TagText([tag!], tagTitles), reason)
            { Title = directoryTitle, DirectoryType = (int)DirectoryTypeEnum.文章, Tags = [tag!], ExcludeTags = [] },
            new(2, "page", "目錄放到頁面", placement.MenuId is { } m ? SiteStructure.Path(menus, m) : "（新頁面）",
                SiteStructure.PlacementText(menus, placement.MenuId, placement.NewTitle, placement.Route, placement.ParentId, org), "")
            { DependsOn = 1, Title = placement.NewTitle ?? directoryTitle, PageMenuId = placement.MenuId, RouterName = placement.Route, ParentId = placement.ParentId }
        };
        var notes = new List<string>();
        var order = 0;
        foreach (var menu in ids.Select(id => menus[id]).OrderBy(m => SiteStructure.Path(menus, m.ParentId ?? m.Id)).ThenBy(m => m.SerNO))
        {
            var html = contents.GetValueOrDefault(menu.Id) ?? "";
            if (html.Length == 0) { notes.Add("「" + menu.Title + "」沒有內容，略過"); continue; }
            var tags = new[] { tag! }.Concat(extra.GetValueOrDefault(menu.Id) ?? []).ToArray();
            var url = menu.RouterName.Length == 0 ? null : SiteStructure.Url(org, menu.RouterName);
            var warning = FormTag.IsMatch(html) ? "；注意：頁面裡有表單，搬到文章後可能無法送出" : "";
            changes.Add(new(changes.Count + 1, "article", "文章「" + menu.Title + "」", "選單頁「" + SiteStructure.Path(menus, menu.Id) + "」" + (url == null ? "" : "（" + url + "）"),
                "複製標題、描述與內容；標籤：" + SiteStructure.TagText(tags, tagTitles) + (url == null ? "" : "；舊網址在頁面下架後轉到這篇") + warning,
                "")
            { SourceMenuId = menu.Id, Title = menu.Title, Tags = tags, DependsOn = 2, Order = order++ });
            // 原頁面下架排在對應文章之後：文章複製成功才下架。
            if (takeDown && !menu.RemovedFromShelves)
                changes.Add(new(changes.Count + 1, "menu", "下架原頁面「" + SiteStructure.Path(menus, menu.Id) + "」", "上架中",
                    "下架" + (url == null ? "" : "，舊網址 " + url + " 轉到新文章") + "（文章複製成功才會下架）", "")
                { TargetId = menu.Id, OnShelf = false, DependsOn = changes.Count, Snapshot = menu.LastModificationTime });
        }
        if (order == 0) throw new AssistantToolException("這些頁面都沒有內容，不需要搬移。" + string.Join("；", notes));
        var proposal = await proposals.Create(context, Action, "Article", "選單頁搬成文章（" + order + " 篇）", changes, token);
        return new("proposed", "已產生提案：建立目錄「" + directoryTitle + "」、放到頁面、複製 " + order + " 篇文章，尚未寫入" +
            (notes.Count == 0 ? "" : "（" + string.Join("；", notes) + "）") + "。請使用者在下方確認卡核對、勾選後按確認。" +
            (placement.MenuId == null ? "新頁面確認後會先關閉，回覆要說明使用者看過後再到選單頁面開啟；" : "") +
            (takeDown ? "文章複製成功後會下架原頁面，舊網址會轉到新文章。" : "原本的頁面不會被修改，要不要下架之後再確認。"),
            new { proposalId = proposal.Id, items = changes.Select(c => new { c.Label, c.Before, c.After }) },
            [new AssistantUiAction("Article", "核對並確認搬成文章", "proposal", proposal.Id, proposal.Revision)]);
    }
}
