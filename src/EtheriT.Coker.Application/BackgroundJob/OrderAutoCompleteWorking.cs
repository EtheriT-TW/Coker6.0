using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Application.Shared.Dto.Order;
using EtheriT.Coker.Application.Shared.Order;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace EtheriT.Coker.Application.BackgroundJob;

// 有開啟 StoreSet「出貨後自動完成訂單」的站台：已出貨滿 14 天的訂單自動改為已完成（含回饋紅利），不寄信。
public sealed class OrderAutoCompleteWorking(
    CokerDbContext db,
    BackgroundOperationContext operationContext,
    IOrderAppService orderAppService,
    ILogger<OrderAutoCompleteWorking> logger)
{
    public const string SettingKey = "OrderAutoComplete";
    private const int DaysAfterShipped = 14;
    private const long SystemUserId = 0;
    private const string SystemClientName = "系統自動完成";

    // 隔天半夜會再跑一次，失敗的訂單自然重試，不需要 Hangfire 重試。
    [AutomaticRetry(Attempts = 0)]
    public async Task CompleteShippedOrdersAsync()
    {
        foreach (var websiteId in await GetEnabledWebsiteIdsAsync())
        {
            // 紅利發放（BonusManagementAppService）要靠這裡拿站台 ID 與操作者。
            operationContext.Set(websiteId, SystemUserId);
            var threshold = DateTime.Now.AddDays(-DaysAfterShipped);

            var orderIds = await db.Order_Headers.AsNoTracking()
                .Where(o => o.FK_WebsiteId == websiteId
                    && !o.IsDeleted
                    && !o.IsTemp
                    && o.State == OrderStatusEnum.已出貨
                    && o.refundTransactionId == null
                    // 功能上線前出貨的舊單沒有 ShippedDate：改用最後編輯時間，再沒有就用下單時間。
                    && (o.ShippedDate ?? o.LastModificationTime ?? o.CreationTime) <= threshold)
                .Select(o => o.Id)
                .ToListAsync();

            var completed = 0;
            foreach (var orderId in orderIds)
            {
                if (await TryCompleteAsync(websiteId, orderId)) completed++;
            }

            if (orderIds.Count > 0)
                logger.LogInformation("訂單自動完成 WebsiteId={WebsiteId}：{Completed}/{Total} 筆",
                    websiteId, completed, orderIds.Count);
        }
    }

    private async Task<List<long>> GetEnabledWebsiteIdsAsync()
    {
        var details = await db.StoreSetDetail.AsNoTracking()
            .Where(d => !d.IsDeleted
                && !d.StoreSet.IsDeleted
                && !d.Website.IsDeleted
                && d.StoreSet.key == SettingKey)
            .Select(d => new { d.FK_WebsiteId, d.value, d.CreationTime })
            .ToListAsync();

        // 同一站可能存過多筆，跟 StoreSetAppService 一樣取最新一筆；checkBox 存的是逗號分隔的勾選值。
        return details
            .GroupBy(d => d.FK_WebsiteId)
            .Where(g => (g.OrderByDescending(d => d.CreationTime).First().value ?? "")
                .Split(',')
                .Any(v => v.Trim() == "true"))
            .Select(g => g.Key)
            .ToList();
    }

    private async Task<bool> TryCompleteAsync(long websiteId, long orderId)
    {
        try
        {
            var completed = false;
            var strategy = db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync();

                // 查詢到處理之間可能有人手動改了狀態（例如取消），只處理仍是已出貨的。
                var stillShipped = await db.Order_Headers
                    .AnyAsync(o => o.Id == orderId && o.State == OrderStatusEnum.已出貨);
                if (!stillShipped) return;

                // 跟後台手動改已完成走同一條：寫 CompletedDate、發回饋紅利。
                var result = await orderAppService.OrderStateChange(orderId, (int)OrderStatusEnum.已完成);
                if (!result.Success)
                    throw new InvalidOperationException(result.Message ?? result.Error ?? "訂單狀態更新失敗");

                db.AuditLogs.Add(new Core.Models.AuditLog
                {
                    ExecutionTime = DateTime.Now,
                    ServiceName = "Order",
                    MethodName = "UpdateStatus",
                    Parameters = JsonConvert.SerializeObject(new OrderUpdateStatusDto
                    {
                        Id = orderId,
                        Status = OrderStatusEnum.已完成,
                        Memo = null,
                        TrackingNumber = null
                    }),
                    ReturnValue = $"已出貨滿 {DaysAfterShipped} 天，自動改為已完成",
                    UserId = SystemUserId,
                    ClientName = SystemClientName,
                    FK_WebsiteId = websiteId
                });
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                completed = true;
            });
            return completed;
        }
        catch (Exception ex)
        {
            // 這筆已回滾；清掉追蹤中的殘留，避免下一筆一起存進去。
            db.ChangeTracker.Clear();
            logger.LogError(ex, "訂單自動完成失敗 WebsiteId={WebsiteId}, OrderId={OrderId}", websiteId, orderId);
            return false;
        }
    }
}
