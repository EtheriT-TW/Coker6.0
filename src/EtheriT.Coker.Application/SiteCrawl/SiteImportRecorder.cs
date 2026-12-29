using System.Text.Json;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using M = EtheriT.Coker.Core.Models;

namespace EtheriT.Coker.Application.SiteCrawl;

// 網站匯入的異動帳：匯入、清除、還原期間，把改過的資料記到 SiteImportChanges。
// 每個 DI scope 一個，沒有 Start 時不做任何事，所以一般後台操作不受影響。
public sealed class SiteImportRecorder : SaveChangesInterceptor
{
    internal static readonly IReadOnlySet<Type> Recorded = new HashSet<Type>
    {
        typeof(M.SiteOldUrl), typeof(M.WebMenu), typeof(M.Article), typeof(M.Prod), typeof(M.Prod_Stock), typeof(M.Marquee), typeof(M.Tag),
        typeof(M.Tag_Associate), typeof(M.Directory), typeof(M.Website), typeof(M.Template), typeof(M.TemplateSections),
        typeof(M.FooterTemplate), typeof(M.FileBind), typeof(M.Advertise), typeof(M.Html_Content), typeof(M.TechnicalCertificate),
        typeof(M.SharedTable),
        // 商店設定：匯入可能改商品販售設定（舊站商品沒標價時），清除／還原要改回來。
        typeof(M.StoreSetDetail),
        // 檔案不走一般的還原，由 SiteImportRestoreService 移入／移出資源回收桶。
        typeof(M.FileUpload)
    };

    // 稽核欄位與系統自動更新的計數不記，還原時也不動。
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        "Id", "CreationTime", "CreatorUserId", "LastModificationTime", "LastModifierUserId", "DeletionTime", "DeleterUserId",
        "Popular", "Clicks", "ProductIdfWeight", "ProductIdfUpdatedAtUtc"
    };

    private readonly List<EntityEntry> added = [];
    private readonly List<SiteImportChange> rows = [];
    private (long VersionId, long WebsiteId)? current;
    private bool writing;

    internal void Start(long versionId, long websiteId) => current = (versionId, websiteId);

    internal void Stop()
    {
        current = null;
        added.Clear();
        rows.Clear();
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (!AddCreatedRows(eventData.Context)) return result;
        try { eventData.Context!.SaveChanges(); }
        finally { writing = false; }
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        if (!AddCreatedRows(eventData.Context)) return result;
        // 資料已經寫入，帳一定要補上，不受取消影響。
        try { await eventData.Context!.SaveChangesAsync(CancellationToken.None); }
        finally { writing = false; }
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    private void Capture(DbContext? context)
    {
        if (context == null || writing || current is not { } version) return;
        added.Clear();
        rows.Clear();
        foreach (var entry in context.ChangeTracker.Entries().Where(x => Recorded.Contains(x.Metadata.ClrType)).ToList())
        {
            if (entry.State == EntityState.Added)
            {
                // 新增的 Id 要等存檔後才有。
                added.Add(entry);
                continue;
            }
            if (entry.State != EntityState.Modified) continue;
            var changed = entry.Properties.Where(x => x.IsModified && !Ignored.Contains(x.Metadata.Name)
                && !Equals(x.OriginalValue, x.CurrentValue)).ToList();
            if (changed.Count == 0) continue;
            rows.Add(NewRow(entry, version, false,
                JsonSerializer.Serialize(changed.ToDictionary(x => x.Metadata.Name, x => x.OriginalValue)),
                JsonSerializer.Serialize(changed.ToDictionary(x => x.Metadata.Name, x => x.CurrentValue))));
        }
        // 和資料同一次存檔，兩邊一起成功或失敗。
        if (rows.Count > 0) context.AddRange(rows);
    }

    private bool AddCreatedRows(DbContext? context)
    {
        if (context == null || writing) return false;
        rows.Clear();
        if (added.Count == 0 || current is not { } version) return false;
        foreach (var entry in added)
            context.Add(NewRow(entry, version, true, null, JsonSerializer.Serialize(
                entry.Properties.Where(x => !Ignored.Contains(x.Metadata.Name)).ToDictionary(x => x.Metadata.Name, x => x.CurrentValue))));
        added.Clear();
        writing = true;
        return true;
    }

    private void Discard(DbContext? context)
    {
        if (context == null || writing) return;
        // 存檔失敗時匯入會接著處理下一筆，沒寫成的帳不能留在 context 裡。
        foreach (var row in rows) context.Entry(row).State = EntityState.Detached;
        rows.Clear();
        added.Clear();
    }

    private static SiteImportChange NewRow(EntityEntry entry, (long VersionId, long WebsiteId) version, bool created,
        string? before, string after) => new()
    {
        FK_VersionId = version.VersionId,
        FK_WebsiteId = version.WebsiteId,
        EntityName = entry.Metadata.ClrType.Name,
        EntityId = Convert.ToInt64(entry.Property("Id").CurrentValue),
        EntityGuid = entry.Entity is M.FileBind bind ? bind.Guid : null,
        IsCreated = created,
        BeforeJson = before,
        AfterJson = after
    };
}
