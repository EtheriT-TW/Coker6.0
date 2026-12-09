using System.Data;
using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared.Currency;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Product;
using EtheriT.Coker.Application.Shared.Dto.enumType.Product;
using EtheriT.Coker.Application.Shared.Dto.Specification;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.Shared.Product;
using EtheriT.Coker.Application.Shared.Specification;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AssistantProductSettings(bool PriceOptional, int DecimalDigits, string Currency, string Hash);
public sealed class AssistantProductCreator(IServiceScopeFactory scopes, LoginUserData user, AssistantEngine engine, IStoreSetAppService store, ILogger<AssistantProductCreator> logger)
{
    public async Task Authorize(long site, long person, CancellationToken token)
    {
        if (site != await user.GetWebsiteId() || person != await user.GetUserId()) throw new AssistantHistoryException(409, "站台或帳號已切換，未執行商品操作。");
        var target = (await engine.Available(token)).SingleOrDefault(x => x.PageName == "ProductList");
        if (target == null || !AssistantEngine.CanOpenCreate(target)) throw new AssistantHistoryException(403, "目前沒有本站新增商品權限，未執行商品操作。");
    }
    public async Task<AssistantProductSettings> Settings(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var buy = await store.getValues(new StoreSetGetValueInput { key = "storeBuyState" });
        var currency = await store.getValues(new StoreSetGetValueInput { key = "priceCurrency" });
        var definition = CurrencyCatalog.Resolve(currency.detailItem?.value?.FirstOrDefault());
        var optional = buy.Success && buy.detailItem?.value?.Contains("noPayNoShow") == true;
        return new(optional, definition.DecimalDigits, definition.Code, AssistantCapabilityCatalog.Hash(optional + "|" + definition.Code + "|" + definition.DecimalDigits));
    }
    public async Task<object> SpecificationOptions(long site, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var types = await db.Prod_Spec_Types.AsNoTracking().Where(x => x.FK_WebsiteId == site && !x.IsDeleted).OrderBy(x => x.Id).Take(100).Select(x => new { x.Id, x.Type }).ToArrayAsync(token);
        var ids = types.Select(x => x.Id).ToArray();
        var values = await db.Prod_Specs.AsNoTracking().Where(x => ids.Contains(x.FK_Tid) && !x.IsDeleted).Take(1000).Select(x => new { x.FK_Tid, x.Title }).ToArrayAsync(token);
        return types.Select(x => new { type = x.Type, values = values.Where(v => v.FK_Tid == x.Id).Select(v => v.Title).Take(30).ToArray() }).ToArray();
    }
    internal static IEnumerable<(string Type, string Value)> Pairs(AssistantProductData data) => data.Variants
        .SelectMany(x => new[] { (x.Spec1Type.Trim(), x.Spec1Value.Trim()), (x.Spec2Type.Trim(), x.Spec2Value.Trim()) }).Where(x => x.Item1.Length > 0).Distinct();
    public async Task<string[]> SpecificationProblems(AssistantProductData data, long site, CancellationToken token)
    {
        var canCreate = (await engine.Available(token)).Any(x => x.PageName == "SpecSetting" && x.CanCreate);
        await using var scope = scopes.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
        var problems = new List<string>();
        foreach (var pair in Pairs(data))
        {
            var types = await db.Prod_Spec_Types.AsNoTracking().Where(x => x.FK_WebsiteId == site && !x.IsDeleted && x.Type == pair.Type).Select(x => x.Id).Take(2).ToArrayAsync(token);
            if (types.Length > 1) { problems.Add("規格類型「" + pair.Type + "」有重複名稱，請先在規格設定整理。"); continue; }
            var found = types.Length == 1 && await db.Prod_Specs.AsNoTracking().AnyAsync(x => x.FK_Tid == types[0] && !x.IsDeleted && x.Title == pair.Value, token);
            if (!found && !canCreate) problems.Add("規格「" + pair.Type + "／" + pair.Value + "」尚未存在且你沒有建立規格權限，請改用既有選項或由有權限者建立。");
        }
        return problems.ToArray();
    }
    private async Task<long?> ResolveSpec(CokerDbContext db, IServiceProvider services, long site, string type, string value, CancellationToken token)
    {
        if (type.Length == 0) return null;
        var types = await db.Prod_Spec_Types.Where(x => x.FK_WebsiteId == site && !x.IsDeleted && x.Type == type).Take(2).ToArrayAsync(token);
        if (types.Length > 1) throw new InvalidOperationException("規格類型名稱重複。");
        var app = services.GetRequiredService<ISpecificationAppService>();
        if (types.Length == 0)
        {
            if (!(await engine.Available(token)).Any(x => x.PageName == "SpecSetting" && x.CanCreate)) throw new AssistantHistoryException(403, "建立新規格的權限已變更。");
            var added = await app.TypeAddUp(new DevExpressDto { Values = JsonSerializer.Serialize(new { Type = type }) });
            if (!added.Success) throw new InvalidOperationException("規格類型儲存失敗。");
            types = await db.Prod_Spec_Types.Where(x => x.FK_WebsiteId == site && !x.IsDeleted && x.Type == type).ToArrayAsync(token);
            if (types.Length != 1) throw new InvalidOperationException("無法確認新規格類型。");
        }
        var tid = types[0].Id;
        var values = await db.Prod_Specs.Where(x => x.FK_Tid == tid && !x.IsDeleted && x.Title == value).Select(x => x.Id).Take(2).ToArrayAsync(token);
        if (values.Length > 1) throw new InvalidOperationException("規格選項名稱重複。");
        if (values.Length == 1) return values[0];
        if (!(await engine.Available(token)).Any(x => x.PageName == "SpecSetting" && x.CanCreate)) throw new AssistantHistoryException(403, "建立新規格的權限已變更。");
        var result = await app.SpecAddUp(new SpecSpecListDto { FK_Tid = tid, Title = value });
        if (!result.Success || !long.TryParse(result.Message, out var id)) throw new InvalidOperationException("規格選項儲存失敗。");
        return id;
    }
    private async Task Stage(Guid id, Guid approved, long site, long person, Guid conversation, Guid request, string stage,
        Func<CokerDbContext, IServiceProvider, AssistantProductOperation, AssistantProductData, Task> action, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope(); var services = scope.ServiceProvider;
        var db = services.GetRequiredService<CokerDbContext>();
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var row = await db.AssistantProductOperations.SingleOrDefaultAsync(x => x.Id == id && x.WebsiteId == site && x.UserId == person && x.ConversationId == conversation, token)
                ?? throw new AssistantHistoryException(404, "商品工作不存在。");
            if (row.ApprovedRevision != approved || row.PreviewRevision != approved) throw new AssistantHistoryException(409, "商品草稿已變更，請重新預覽確認。");
            await Authorize(site, person, token);
            if (!await db.AssistantChatConversations.AnyAsync(x => x.Id == conversation && x.WebsiteId == site && x.UserId == person && x.ActiveRequestId == request && x.ExpiresAtUtc > DateTime.UtcNow, token))
                throw new AssistantHistoryException(409, "來源對話已刪除、到期或請求已更新，停止後續操作。");
            if (row.ProductId.HasValue && !await db.Prods.AnyAsync(x => x.Id == row.ProductId && x.FK_WebsiteId == site && !x.IsDeleted, token)) throw new AssistantHistoryException(409, "已建立商品已被移除，不會另建重複商品。");
            if (row.ProductId.HasValue && (await Settings(token)).Hash != row.SettingsHash)
                throw new AssistantHistoryException(409, "本站價格或貨幣設定已變更，請到商品列表核對已建立商品，再完成後續設定。");
            var data = AssistantProductWorkflow.Data(row);
            await action(db, services, row, data);
            row.Revision = Guid.NewGuid(); row.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(token); await transaction.CommitAsync(token);
        });
    }
    public async Task<AssistantProductOperation> Create(Guid id, Guid approved, long site, long person, Guid conversation, Guid request, CancellationToken token)
    {
        string stage = "商品與規格";
        try
        {
            await Stage(id, approved, site, person, conversation, request, stage, async (db, services, row, data) =>
            {
                if (row.ProductId.HasValue) return;
                var settings = await Settings(token);
                var photos = AssistantProductWorkflow.Photos(row);
                if (settings.Hash != row.SettingsHash || AssistantProductDraft.Missing(data, photos.Length, settings.PriceOptional, settings.DecimalDigits).Length > 0)
                    throw new AssistantHistoryException(409, "商品資料或本站設定已變更，尚未建立商品，請重新提供資料並預覽。");
                var stocks = new List<ProductStockDto>();
                foreach (var v in data.Variants)
                {
                    var first = await ResolveSpec(db, services, site, v.Spec1Type.Trim(), v.Spec1Value.Trim(), token);
                    var second = await ResolveSpec(db, services, site, v.Spec2Type.Trim(), v.Spec2Value.Trim(), token);
                    stocks.Add(new() { FK_S1id = first, FK_S2id = second, Price = v.Price ?? 0, Stock = data.NoStockManagement == true ? null : v.Stock,
                        OldStock = 0, PackingPoint = 1, Ser_No = stocks.Count, SpecDescription = v.Description,
                        Prices = v.Price.HasValue ? [new() { FK_RId = 1, Price = v.Price.Value }] : [], Visible = true });
                }
                var result = await services.GetRequiredService<IProductAppService>().ProductAddUp(new() {
                    Title = data.Title, Introduction = data.Introduction, Description = data.Description, ItemNo = data.ItemNo,
                    Visible = false, RemovedFromShelves = true, Permanent = true, Ser_No = 500, status = ProdStatusEnum.一般,
                    NoStockManagement = data.NoStockManagement == true, Stocks = stocks, TagSelected = [], TechCertSelected = [] });
                if (!result.Success || !long.TryParse(result.Message, out var pid) || pid <= 0 || pid > int.MaxValue) throw new InvalidOperationException("商品基本資料儲存未完成。");
                if (!await db.Prods.AnyAsync(x => x.Id == pid && x.FK_WebsiteId == site && !x.IsDeleted, token))
                    throw new AssistantHistoryException(409, "站台已變更，停止並回滾商品建立。");
                row.ProductId = pid; // Same SQL transaction as the product: retries cannot create another product.
            }, token);
            int[] imageIndexes;
            await using (var read = scopes.CreateAsyncScope())
            {
                var operation = await read.ServiceProvider.GetRequiredService<CokerDbContext>().AssistantProductOperations.AsNoTracking()
                    .SingleAsync(x => x.Id == id && x.WebsiteId == site && x.UserId == person, token);
                imageIndexes = AssistantProductWorkflow.Data(operation).ImageIndexes;
            }
            foreach (var index in imageIndexes)
            {
                stage = "商品圖片 " + (Array.IndexOf(imageIndexes, index) + 1);
                await Stage(id, approved, site, person, conversation, request, stage, async (db, services, row, data) =>
                {
                    var uploaded = JsonSerializer.Deserialize<List<AssistantProductUpload>>(row.UploadedJson, AssistantProductDraft.Json) ?? [];
                    var reference = AssistantProductWorkflow.Photos(row)[index];
                    if (uploaded.Any(x => x.Hash == reference.Hash)) return;
                    var chat = await db.AssistantChatConversations.AsNoTracking().SingleAsync(x => x.Id == conversation && x.WebsiteId == site && x.UserId == person, token);
                    var image = AssistantProductWorkflow.ResolvePhotos(row, chat.TranscriptJson)[index];
                    var bytes = Convert.FromBase64String(image.Base64Data); using var stream = new MemoryStream(bytes);
                    var extension = image.MediaType == "image/png" ? ".png" : image.MediaType == "image/webp" ? ".webp" : ".jpg";
                    var file = new FormFile(stream, 0, stream.Length, "files", "product-" + index + extension) { Headers = new HeaderDictionary(), ContentType = image.MediaType };
                    var saved = await services.GetRequiredService<IFileUploadAppService>().uploadMediaFiles([file], 1, row.ProductId!.Value, Array.IndexOf(data.ImageIndexes, index), "Product", true);
                    if (!saved.Success || saved.Files.Count != 3 || !saved.Files[0].Id.HasValue || string.IsNullOrWhiteSpace(saved.Files[0].Path)) throw new InvalidOperationException("商品圖片三尺寸儲存未完成。");
                    uploaded.Add(new(image.Hash, saved.Files[0].Id!.Value, saved.Files[0].Path!));
                    row.UploadedJson = JsonSerializer.Serialize(uploaded, AssistantProductDraft.Json);
                }, token);
            }
            stage = "商品封面";
            await Stage(id, approved, site, person, conversation, request, stage, async (db, services, row, data) =>
            {
                if (!data.CoverIndex.HasValue) return;
                var uploaded = JsonSerializer.Deserialize<List<AssistantProductUpload>>(row.UploadedJson, AssistantProductDraft.Json) ?? [];
                var cover = uploaded.Single(x => x.Hash == AssistantProductWorkflow.Photos(row)[data.CoverIndex.Value].Hash);
                var result = await services.GetRequiredService<IProductAppService>().SetCoverImage(new() { ProductId = row.ProductId!.Value, FileUploadId = cover.FileId });
                if (!result.Success) throw new InvalidOperationException("商品封面設定未完成。");
            }, token);
            stage = "商品介紹版面";
            await Stage(id, approved, site, person, conversation, request, stage, async (db, services, row, data) =>
            {
                if (row.CanvasSaved || !data.Canvas) return;
                var photos = AssistantProductWorkflow.Photos(row); var uploads = JsonSerializer.Deserialize<List<AssistantProductUpload>>(row.UploadedJson, AssistantProductDraft.Json) ?? [];
                var html = AssistantProductDraft.Canvas(data, index => uploads.Single(x => x.Hash == photos[index].Hash).Path, row.Id.ToString("N"));
                var app = services.GetRequiredService<IProductAppService>();
                var result = await app.ImportConten(new() { Id = checked((int)row.ProductId!.Value), SaveHtml = html, SaveCss = "" });
                if (!result.Success) throw new InvalidOperationException("商品介紹版面儲存未完成。");
                row.CanvasSaved = true;
            }, token);
            stage = "商品狀態";
            await Stage(id, approved, site, person, conversation, request, stage, async (db, services, row, data) =>
            {
                if (row.State == "completed") return;
                var saved = await services.GetRequiredService<IProductAppService>().ProductAddUp(new() {
                    Id = row.ProductId!.Value, Title = data.Title, Introduction = data.Introduction, Description = data.Description, ItemNo = data.ItemNo,
                    Visible = data.Publish == true, RemovedFromShelves = data.Publish != true, Permanent = true, Ser_No = 500, status = ProdStatusEnum.一般,
                    NoStockManagement = data.NoStockManagement == true, Stocks = [], TagSelected = [], TechCertSelected = [] });
                if (!saved.Success) throw new InvalidOperationException("商品狀態儲存未完成。");
                row.State = "completed"; row.LastRequestId = request;
                row.LastReply = "商品「" + data.Title + "」已建立，商品編號：" + row.ProductId + "。\n規格與庫存已儲存；商品圖 " + data.ImageIndexes.Length + " 張（含原圖、壓縮圖與縮圖）。\n" +
                    (data.Canvas ? "進階介紹版面已儲存，可在既有畫布繼續編輯。\n" : "未建立進階介紹版面。\n") + (data.Publish == true ? "目前已上架。" : "依確認內容保持未上架。");
                row.PreviewText = row.LastReply;
            }, token);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Assistant product creation stopped in stage {Stage}; operation {Operation}; error {Type}", stage, id, ex.GetType().Name);
            await using var scope = scopes.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
            var row = await db.AssistantProductOperations.SingleAsync(x => x.Id == id && x.WebsiteId == site && x.UserId == person, CancellationToken.None);
            if (row.State != "completed")
            {
                row.State = row.ProductId.HasValue ? "partial" : "ready";
                row.LastReply = row.ProductId.HasValue ? "商品編號 " + row.ProductId + " 已建立，但「" + stage + "」尚未完成。商品保持未上架；回覆重試可接續剩餘步驟，不會重複新增商品。" : "商品尚未建立，「" + stage + "」處理未完成。原預覽已保留，可確認後重試。";
                if (ex is AssistantHistoryException known) row.LastReply += "\n" + known.Message;
                row.PreviewText = row.LastReply; row.LastRequestId = request; row.Revision = Guid.NewGuid(); row.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        await using var finalScope = scopes.CreateAsyncScope();
        return await finalScope.ServiceProvider.GetRequiredService<CokerDbContext>().AssistantProductOperations.AsNoTracking().SingleAsync(x => x.Id == id && x.WebsiteId == site && x.UserId == person, CancellationToken.None);
    }
}
