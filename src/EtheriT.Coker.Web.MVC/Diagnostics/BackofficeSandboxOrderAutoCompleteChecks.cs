using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Bonus;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    // 已出貨滿 14 天自動完成：開關、天數基準（ShippedDate → 最後編輯 → 下單）、排除條件、紅利、AuditLog、重跑不重複。
    private static async Task OrderAutoComplete(BackofficeSandbox box)
    {
        const long enabledSite = 999000001;
        const long disabledSite = 999000002;
        const long toggleId = 42;
        var member = Guid.Parse("44110000-0000-4000-8000-0000000000a1");
        var now = DateTime.Now;
        var db = box.Db;

        db.Websites.Add(new Website { Id = disabledSite, Title = "功能檢測未開啟", OrgName = "diagnostics-off", Locale = "zh-tw",
            Type = "web", Level = WebsiteLevelEnum.購物, ContactMail = "sender@example.invalid", DefaultUrl = "https://example.invalid" });
        db.FrontUsers.Add(new FrontUser { UUID = member, Account = "auto-complete-member", Password = "unusable", Name = "自動完成會員" });
        db.StoreSetDetail.AddRange(
            new StoreSetDetail { FK_WebsiteId = enabledSite, FK_StoreSetId = toggleId, value = "true", enable = true },
            new StoreSetDetail { FK_WebsiteId = disabledSite, FK_StoreSetId = toggleId, value = "", enable = true });

        Order_Header Order(long site, DateTime created, DateTime? shipped, DateTime? modified, string? refund = null) => new()
        {
            FK_WebsiteId = site, FK_UUID = member, Fk_Tid = Guid.NewGuid(), State = OrderStatusEnum.已出貨,
            CreationTime = created, ShippedDate = shipped, LastModificationTime = modified, refundTransactionId = refund,
            Subtotal = 500, GetBonus = 50,
            Orderer = "檢測", OrdererEmail = "buyer@example.invalid", OrdererCellPhone = "0900000000", OrdererAddress = "檢測地址", OrdererZipCode = "100",
            Recipient = "檢測", RecipientEmail = "buyer@example.invalid", RecipientCellPhone = "0900000000", RecipientAddress = "檢測地址", RecipientZipCode = "100"
        };
        var byShippedDate = Order(enabledSite, now.AddDays(-40), now.AddDays(-15), now.AddDays(-1));
        var byLastModified = Order(enabledSite, now.AddDays(-40), null, now.AddDays(-20));
        var byCreation = Order(enabledSite, now.AddDays(-20), null, null);
        var notYet = Order(enabledSite, now.AddDays(-40), now.AddDays(-3), now.AddDays(-30));
        var refunded = Order(enabledSite, now.AddDays(-40), now.AddDays(-30), null, "REFUND-1");
        var siteOff = Order(disabledSite, now.AddDays(-40), now.AddDays(-30), null);
        db.Order_Headers.AddRange(byShippedDate, byLastModified, byCreation, notYet, refunded, siteOff);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var job = box.Services.GetRequiredService<OrderAutoCompleteWorking>();
        await job.CompleteShippedOrdersAsync();
        db.ChangeTracker.Clear();

        var expectedDone = new[] { byShippedDate.Id, byLastModified.Id, byCreation.Id };
        var expectedKept = new[] { notYet.Id, refunded.Id, siteOff.Id };
        var states = await db.Order_Headers.AsNoTracking().ToDictionaryAsync(o => o.Id);
        Require(expectedDone.All(id => states[id].State == OrderStatusEnum.已完成 && states[id].CompletedDate != null),
            "Orders shipped 14+ days ago (by ShippedDate, last edit or creation) were not completed.");
        Require(expectedKept.All(id => states[id].State == OrderStatusEnum.已出貨 && states[id].CompletedDate == null),
            "Orders under 14 days, refunded, or on a disabled site must stay shipped.");

        var earned = await db.BonusLog.AsNoTracking()
            .Where(log => log.RefKey != null && log.Type == BonusLogTypeEnum.Earn).Select(log => log.RefKey!.Value).ToListAsync();
        Require(earned.OrderBy(id => id).SequenceEqual(expectedDone.OrderBy(id => id)),
            "Each auto-completed order must earn bonus exactly once, and no other order may earn.");

        var audits = await db.AuditLogs.AsNoTracking().Where(log => log.ClientName == "系統自動完成").ToListAsync();
        Require(audits.Count == expectedDone.Length && audits.All(log => log.UserId == 0 && log.FK_WebsiteId == enabledSite
                && log.ServiceName == "Order" && log.MethodName == "UpdateStatus"),
            "Each auto-completed order must write one system AuditLog for its own site.");

        // 隔天再跑：已完成的不再處理，紅利與紀錄都不會重複。
        await job.CompleteShippedOrdersAsync();
        db.ChangeTracker.Clear();
        Require(await db.BonusLog.CountAsync(log => log.Type == BonusLogTypeEnum.Earn) == expectedDone.Length
                && await db.AuditLogs.CountAsync(log => log.ClientName == "系統自動完成") == expectedDone.Length,
            "Running the job again must not grant bonus or write logs twice.");
    }
}
