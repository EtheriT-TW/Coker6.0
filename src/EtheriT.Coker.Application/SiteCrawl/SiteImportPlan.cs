using System.Text.Json;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Entity;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

// 清除或還原時要處理的一筆資料。
internal sealed class SiteImportTarget(FullAuditedEntity entity)
{
    public FullAuditedEntity Entity { get; } = entity;
    public string Key { get; } = KeyOf(entity);
    public bool Delete { get; set; }
    // 要寫回的欄位值（會刪除的資料不用）。
    public Dictionary<string, object?> Values { get; } = new(StringComparer.Ordinal);
    // 不為 null＝要讓使用者決定，內容是顯示的原因。
    public string? AskReason { get; set; }
    // 不為 null＝不會刪，內容是顯示的原因。
    public string? KeepReason { get; set; }
    public bool Skipped { get; set; }

    public bool Deleting => Delete && !Skipped && KeepReason == null;
    public bool Undeleting => !Skipped && Values.TryGetValue(nameof(FullAuditedEntity.IsDeleted), out var value) && value is false;

    // null＝附屬資料，不列給使用者看。
    public string? Kind => Entity switch
    {
        M.WebMenu => "選單",
        M.Article => "文章",
        M.Prod => "商品",
        M.Marquee => "跑馬燈",
        M.FooterTemplate => "頁尾",
        M.TemplateSections => "版頭",
        M.Website => "網站設定",
        M.Advertise => "廣告",
        M.Html_Content => "內容區塊",
        M.TechnicalCertificate => "證照",
        M.SharedTable => "我的表格",
        M.StoreSetDetail => "商店設定",
        _ => null
    };

    public string Title => Entity switch
    {
        M.WebMenu x => x.Title ?? "",
        M.Article x => x.Title ?? "",
        M.Prod x => x.Title,
        M.Marquee x => x.title,
        M.SharedTable x => x.Title,
        M.FooterTemplate => "網站頁尾",
        M.TemplateSections => "網站版頭與輪播",
        M.Website => "樣式、Logo 與版型",
        M.StoreSetDetail => "商品販售設定",
        _ => $"編號 {Entity.Id}"
    };

    public static string KeyOf(Type type, long id) => $"{type.Name}-{id}";

    // 圖片綁定的 Id 一律是 0，要用 Guid 區分。
    public static string KeyOf(FullAuditedEntity entity) =>
        entity is M.FileBind bind ? $"{nameof(M.FileBind)}-{bind.Guid}" : KeyOf(entity.GetType(), entity.Id);
}

internal sealed class SiteImportPlan
{
    private const int QuerySize = 500;
    internal static readonly int[] ArticleFiles = [(int)FileBindTypeEnum.文章管理, (int)FileBindTypeEnum.文章檔案];
    internal static readonly int[] ProductFiles =
        [(int)FileBindTypeEnum.產品, (int)FileBindTypeEnum.產品檔案, (int)FileBindTypeEnum.產品規格圖];

    public Dictionary<string, SiteImportTarget> Targets { get; } = new(StringComparer.Ordinal);

    public SiteImportTarget Add(FullAuditedEntity entity)
    {
        var key = SiteImportTarget.KeyOf(entity);
        if (!Targets.TryGetValue(key, out var target)) Targets.Add(key, target = new SiteImportTarget(entity));
        return target;
    }

    public SiteImportTarget? Find<T>(long id) => Targets.GetValueOrDefault(SiteImportTarget.KeyOf(typeof(T), id));

    public IEnumerable<SiteImportTarget> Of<T>() => Targets.Values.Where(x => x.Entity is T);

    // selected：使用者勾選要處理的項目；null＝預覽（假設全部處理，只算出一定會保留的）。
    public async Task ResolveAsync(CokerDbContext db, long websiteId, IReadOnlySet<string>? selected, CancellationToken token)
    {
        if (selected != null)
            foreach (var target in Targets.Values.Where(x => x.AskReason != null && !selected.Contains(x.Key)))
                target.Skipped = true;
        await KeepOrderedProductsAsync(db, token);
        await KeepParentMenusAsync(db, websiteId, token);
        KeepDependents();
        await KeepUsedTagsAsync(db, token);
    }

    private async Task KeepOrderedProductsAsync(CokerDbContext db, CancellationToken token)
    {
        foreach (var ids in Of<M.Prod>().Where(x => x.Deleting).Select(x => x.Entity.Id).Chunk(QuerySize).ToList())
        {
            var ordered = await db.ShoppingCarts.AsNoTracking().IgnoreQueryFilters()
                .Where(x => x.IsOrder && (x.ProductId != null && ids.Contains(x.ProductId.Value) || ids.Contains(x.Prod_Stock.FK_Pid)))
                .Select(x => x.ProductId ?? x.Prod_Stock.FK_Pid).Distinct().ToListAsync(token);
            foreach (var id in ordered)
            {
                if (Find<M.Prod>(id) is not { Deleting: true } target) continue;
                target.KeepReason = "已有訂單，只下架不刪除";
                target.Values.Clear();
                target.Values[nameof(M.Prod.RemovedFromShelves)] = true;
            }
        }
    }

    // 底下還有會留下的子選單時，上層也要留下，否則子選單會消失。
    private async Task KeepParentMenusAsync(CokerDbContext db, long websiteId, CancellationToken token)
    {
        if (!Of<M.WebMenu>().Any(x => x.Deleting)) return;
        var parents = await db.WebMenus.AsNoTracking()
            .Where(x => x.FK_WebsiteId == websiteId && !x.IsDeleted && x.FK_TopNodeId != null)
            .ToDictionaryAsync(x => x.Id, x => x.FK_TopNodeId!.Value, token);
        // 還原會改上層的選單，以還原後的上層為準。
        foreach (var target in Of<M.WebMenu>().Where(x => !x.Skipped && !x.Delete))
        {
            if (target.Values.TryGetValue(nameof(M.WebMenu.FK_TopNodeId), out var value))
            {
                if (value is long parentId) parents[target.Entity.Id] = parentId;
                else parents.Remove(target.Entity.Id);
            }
            else if (target.Undeleting && target.Entity is M.WebMenu { FK_TopNodeId: { } topId })
                parents[target.Entity.Id] = topId;
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var (id, parentId) in parents)
            {
                if (Find<M.WebMenu>(id) is { Deleting: true } || Find<M.WebMenu>(parentId) is not { Deleting: true } parent) continue;
                parent.KeepReason = "底下還有會保留的選單";
                changed = true;
            }
        } while (changed);
    }

    // 附屬資料（標籤綁定、圖片、庫存、選單目錄）跟著主資料走。
    private void KeepDependents()
    {
        foreach (var target in Targets.Values.Where(x => x.Delete))
        {
            var owner = target.Entity switch
            {
                M.Tag_Associate { Type: TagAssociateTypeEnum.文章 } x => Find<M.Article>(x.FK_AId),
                M.Tag_Associate { Type: TagAssociateTypeEnum.商品 } x => Find<M.Prod>(x.FK_AId),
                M.FileBind x when ArticleFiles.Contains(x.type) => Find<M.Article>(x.Sid),
                M.FileBind x when ProductFiles.Contains(x.type) => Find<M.Prod>(x.Sid),
                M.FileBind { type: (int)FileBindTypeEnum.網站Logo or (int)FileBindTypeEnum.網站圖示 or (int)FileBindTypeEnum.分享圖示 } x
                    => Find<M.Website>(x.Sid),
                M.Prod_Stock x => Find<M.Prod>(x.FK_Pid),
                M.Directory { FK_Mid: { } menuId } => Find<M.WebMenu>(menuId),
                _ => null
            };
            if (owner is { Skipped: true } or { KeepReason: not null }) target.Skipped = true;
        }
    }

    // 還有留下的文章或商品在用的標籤不刪，用到這些標籤的目錄也不刪。
    private async Task KeepUsedTagsAsync(CokerDbContext db, CancellationToken token)
    {
        var directories = Of<M.Directory>().Where(x => x.Deleting).ToList();
        var links = new List<(long Id, long TagId, long DirectoryId)>();
        foreach (var ids in directories.Select(x => x.Entity.Id).Chunk(QuerySize))
            links.AddRange((await db.Tag_Associates.AsNoTracking()
                    .Where(x => !x.IsDeleted && x.Type == TagAssociateTypeEnum.目錄 && ids.Contains(x.FK_AId))
                    .Select(x => new { x.Id, x.FK_TId, x.FK_AId }).ToListAsync(token))
                .Select(x => (x.Id, x.FK_TId, x.FK_AId)));
        var directoryLinks = links.Select(x => x.Id).ToHashSet();

        var used = new HashSet<long>();
        var tagIds = Of<M.Tag>().Where(x => x.Deleting).Select(x => x.Entity.Id).Concat(links.Select(x => x.TagId)).Distinct().ToList();
        foreach (var ids in tagIds.Chunk(QuerySize))
            foreach (var usage in await db.Tag_Associates.AsNoTracking().Where(x => !x.IsDeleted && ids.Contains(x.FK_TId))
                .Select(x => new { x.Id, x.FK_TId }).ToListAsync(token))
                if (!directoryLinks.Contains(usage.Id) && Find<M.Tag_Associate>(usage.Id) is not { Deleting: true })
                    used.Add(usage.FK_TId);

        var keptDirectories = links.Where(x => used.Contains(x.TagId)).Select(x => x.DirectoryId).ToHashSet();
        foreach (var id in keptDirectories)
            if (Find<M.Directory>(id) is { } target) target.Skipped = true;
        // 留下的目錄，它的標籤與綁定也要一起留。
        foreach (var link in links.Where(x => keptDirectories.Contains(x.DirectoryId)))
        {
            used.Add(link.TagId);
            if (Find<M.Tag_Associate>(link.Id) is { } target) target.Skipped = true;
        }
        foreach (var id in used)
            if (Find<M.Tag>(id) is { Delete: true } target) target.Skipped = true;
    }

    // 以下只寫進 context，由呼叫端存檔。先刪除、存檔後再還原，避免同名標籤撞到唯一索引。
    public void ApplyDeletes(CokerDbContext db, LoginUserData user, long userId)
    {
        foreach (var target in Targets.Values.Where(x => x.Deleting && !x.Entity.IsDeleted))
        {
            target.Entity.IsDeleted = true;
            db.Entry(target.Entity).DetectChanges();
            user.setOptionParameter(target.Entity, userId);
        }
    }

    public void ApplyValues(CokerDbContext db, LoginUserData user, long userId)
    {
        foreach (var target in Targets.Values.Where(x => !x.Skipped && !x.Deleting && x.Values.Count > 0))
        {
            var entry = db.Entry(target.Entity);
            foreach (var (name, value) in target.Values) entry.Property(name).CurrentValue = value;
            if (target.Undeleting)
            {
                target.Entity.DeletionTime = null;
                target.Entity.DeleterUserId = null;
            }
            entry.DetectChanges();
            user.setOptionParameter(target.Entity, userId);
        }
    }

    // 值一律轉成 JSON 比較，和異動帳存的格式相同。
    public static string ToJson(object? value, Type type) => JsonSerializer.Serialize(value, type);
}
