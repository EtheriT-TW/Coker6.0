using AutoMapper;
using DevExtreme.AspNet.Data;
using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Authorization;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Order.Dto;
using EtheriT.Coker.Application.Shared.BonusManagement;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Authorizaion;
using EtheriT.Coker.Application.Shared.Dto.BonusManagement;
using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Bonus;
using EtheriT.Coker.Application.Shared.Dto.enumType.Logistics;
using EtheriT.Coker.Application.Shared.Dto.enumType.Marketing;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Application.Shared.Dto.enumType.Payment;
using EtheriT.Coker.Application.Shared.Dto.enumType.Product;
using EtheriT.Coker.Application.Shared.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.Mail;
using EtheriT.Coker.Application.Shared.Currency;
using EtheriT.Coker.Application.Shared.Dto.Order;
using EtheriT.Coker.Application.Shared.Dto.Recipients;
using EtheriT.Coker.Application.Shared.Dto.ShoppingCart;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.Shared.Dto.ThirdParty;
using EtheriT.Coker.Application.Shared.Dto.ThirdParty.ECPayDto;
using EtheriT.Coker.Application.Shared.Dto.Token;
using EtheriT.Coker.Application.Shared.Order;
using EtheriT.Coker.Application.Shared.Payment;
using EtheriT.Coker.Application.Shared.Recipients;
using EtheriT.Coker.Application.Shared.ShoppingCart;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Application.Token;
using EtheriT.Coker.Application.ThirdParty;
using EtheriT.Coker.Application.Shared.Marketing;
using EtheriT.Coker.Application.Shared.Dto.Marketing;
using EtheriT.Coker.Application.Marketing;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.Core.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Org.BouncyCastle.Asn1.Ocsp;
using System;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace EtheriT.Coker.Application.Order
{
    public class OrderAppService : IOrderAppService
    {
        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly ITokenAppService tokenAppService;
        private readonly IShoppingCartAppService shoppingCartAppService;
        private readonly IFrontAccountAppService accountAppService;
        private readonly IStoreSetAppService storeSetAppService;
        private readonly MailAppService mailAppService;
        private readonly IConfiguration configuration;
        private readonly IBonusManagementAppService bonusManagementAppService;
        private readonly IFileUploadAppService fileUploadAppService;
        private readonly ICheckoutDiscountService checkoutDiscountService;
        private readonly IPaymentAvailabilityService paymentAvailabilityService;
        private readonly IRecipientsAppService recipientsAppService;
        private readonly IMapper mapper;
        private readonly StringHandler stringHandler;
        public OrderAppService(
            CokerDbContext db,
            LoginUserData loginUserData,
            ITokenAppService tokenAppService,
            IShoppingCartAppService shoppingCartAppService,
            IFrontAccountAppService accountAppService,
            IStoreSetAppService storeSetAppService,
            IBonusManagementAppService bonusManagementAppService,
            MailAppService mailAppService,
            IConfiguration configuration,
            IFileUploadAppService fileUploadAppService,
            ICheckoutDiscountService checkoutDiscountService,
            IPaymentAvailabilityService paymentAvailabilityService,
            IRecipientsAppService recipientsAppService,
            IMapper mapper,
            StringHandler stringHandler
        )
        {
            this.db = db;
            this.loginUserData = loginUserData;
            this.tokenAppService = tokenAppService;
            this.shoppingCartAppService = shoppingCartAppService;
            this.accountAppService = accountAppService;
            this.storeSetAppService = storeSetAppService;
            this.mailAppService = mailAppService;
            this.configuration = configuration;
            this.bonusManagementAppService = bonusManagementAppService;
            this.fileUploadAppService = fileUploadAppService;
            this.checkoutDiscountService = checkoutDiscountService;
            this.paymentAvailabilityService = paymentAvailabilityService;
            this.recipientsAppService = recipientsAppService;
            this.mapper = mapper;
            this.stringHandler = stringHandler;

        }
        public Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions) => GetAllListCore(loadOptions, true);

        public Task<JsonResult> GetAllListForDiagnostics(DataSourceLoadOptions loadOptions) => GetAllListCore(loadOptions, false);

        private async Task<JsonResult> GetAllListCore(DataSourceLoadOptions loadOptions, bool reconcileExpiredOrders)
        {
            long WebsiteID = await loginUserData.GetWebsiteId();
            string error = string.Empty;
            try
            {
                var frontuser = await (from fu in db.FrontUsers
                                       join mapfrontweb in db.MappingFrontUserAndWebsite on fu.Id equals mapfrontweb.FK_UserId
                                       where mapfrontweb.FK_WebsiteId == WebsiteID
                                       select fu).ToListAsync();

                var dataQuery = await (from oh in db.Order_Headers.Include(e => e.LogisticsSetting)
                                       where !oh.IsTemp && oh.FK_WebsiteId == WebsiteID
                                       join ls in db.LogisticsSettings on oh.Shipping equals ls.Id
                                       orderby oh.Id descending
                                       select new OrderHeaderGetAllListDto
                                       {
                                           UUID = oh.FK_UUID,
                                           Id = ("000000000" + oh.Id.ToString()).Substring(oh.Id.ToString().Length, 9),
                                           Orderer = oh.Orderer ?? "",
                                           RecipientAddress = oh.RecipientAddress ?? "",
                                           Shipping = oh.Shipping == 0 ? ShippingTypeEnum.郵寄掛號.ToString() : oh.LogisticsSetting.Title,
                                           Payment = db.PaymentTypes.Where(e => e.Id == oh.Payment).Select(e => e.Title).FirstOrDefault() ?? "",
                                           State = oh.State.ToString(),
                                           Total = oh.Subtotal + oh.Freight,
                                           CreationTime = oh.CreationTime,
                                       }).ToListAsync();

                // 訂單列表不因角色權限顯示明文；需要查看完整資料時必須進入訂單明細。
                foreach (var order in dataQuery)
                {
                    order.Orderer = stringHandler.MaskName(order.Orderer);
                    order.RecipientAddress = stringHandler.MaskAddress(order.RecipientAddress);
                }

                if (dataQuery.Any())
                {
                    foreach (var data in dataQuery)
                    {
                        if (data.UUID != Guid.Empty)
                        {
                            var memberid = frontuser.FirstOrDefault(e => e.UUID == data.UUID)?.Id ?? 0;
                            var memberid_str = ($"000000000{memberid}").Substring(memberid.ToString().Length);
                            data.MemberId = memberid_str;
                        }
                    }
                }
                if (reconcileExpiredOrders) await CheckECPayExpiredOrders(false);
                var output = DataSourceLoader.Load(dataQuery, loadOptions);
                return new JsonResult(output, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
            }
            catch (Exception e)
            {
                error = e.Message;
            }
            return new JsonResult(new { error }, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
        }
        public async Task<ResponseMessageDto> CheckStock(List<OrderDetailAddDto> dto)
        {
            var response = new ResponseMessageDto();

            try
            {
                if (dto == null || dto.Count == 0)
                    throw new Exception("沒有可結帳的商品。");

                var scids = dto
                    .Select(x => x.Id)
                    .Distinct()
                    .ToList();

                var scs = await db.ShoppingCarts
                    .Where(x =>
                        scids.Contains(x.Id) &&
                        !x.IsOrder &&
                        !x.IsDeleted)
                    .ToListAsync();

                if (scs.Count != scids.Count)
                    throw new Exception("部分購物車商品已不存在，請重新整理購物車後再試。");

                var cartMap = scs.ToDictionary(x => x.Id);

                foreach (var detail in dto)
                {
                    if (!cartMap.TryGetValue(detail.Id, out var cart))
                        throw new Exception(
                            $"購物車商品 #{detail.Id} 已不存在，請重新整理購物車後再試。");

                    if (cart.Quantity != detail.Quantity)
                    {
                        throw new Exception(
                            $"商品數量於結帳過程中發生變動，" +
                            $"購物車編號：{detail.Id}，" +
                            $"目前數量：{cart.Quantity}，" +
                            $"結帳數量：{detail.Quantity}。");
                    }
                }

                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Success = false;
                response.Error = "CartChanged";
                response.Message = ex.Message;
            }

            return response;
        }
        public async Task<ResponseMessageDto> AddHeader(OrderHeaderAddDto dto)
        {
            var output = new ResponseMessageDto() { Success = false };
            TokenResponseDto? token = null;
            Guid? uuid = null;
            var isTemp = dto?.IsTemp == true;

            try
            {
                if (dto == null)
                    throw new Exception("訂單資料不可為空，請重新整理後再試。");

                // === 共用 context ===
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
                token = await tokenAppService.CheckToken(null) ?? throw new Exception("查無Token");
                if (!token.Success)
                    throw new Exception(token.Error ?? "登入狀態已失效，請重新整理後再嘗試。");

                uuid = await tokenAppService.GetUUID();
                var currentUuid = uuid.Value;
                var now = DateTime.Now;
                var refreshToken = token.RefreshToken ?? Guid.Empty;
                var userId = await db.Tokens
                        .Where(e => e.id == token.RefreshToken)
                        .Select(e => e.UserID)
                        .FirstOrDefaultAsync();

                if (dto.OrderId == null)
                {
                    dto.OrderId = await FindReusableTempOrderIdAsync(
                        websiteId,
                        currentUuid,
                        refreshToken,
                        now);
                }

                RecipientsDto? completedOrderRecipient = null;
                if (!isTemp)
                {
                    var validation = await ValidateFormalOrderCompletenessAsync(dto, websiteId);
                    if (!validation.PaymentGatewaySelectsCvsStore)
                        completedOrderRecipient = BuildCompletedOrderRecipient(dto, validation.ShippingType);
                }

                var bonusSetting = await bonusManagementAppService.GetBonusSettingForEdit();
                var bonusEnabled = bonusSetting?.BonusEnabled == true;

                DetailBuildResult? detailResult = null;

                if (bonusEnabled)
                {
                    var bonusOk = await shoppingCartAppService.checkBonusCanUse(currentUuid, dto.OrderDetails);
                    if (!bonusOk)
                        throw new Exception("紅利點數不足，請重新確認後再送出訂單。");
                }

                //  暫存訂單也要重算金額，但不能扣庫存 / 不能把購物車標成已下單 / 不能扣紅利
                detailResult = await BuildDetailSectionAsync(dto, userId, currentUuid, now, previewOnly: isTemp);

                if (!isTemp)
                {
                    var payableAmount =
                        detailResult.Subtotal +
                        detailResult.Freight;

                    await paymentAvailabilityService.ValidateAsync(
                        websiteId,
                        dto.Shipping,
                        dto.Payment,
                        payableAmount);
                }

                Order_Header header = null!;
                var strategy = db.Database.CreateExecutionStrategy();

                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await db.Database.BeginTransactionAsync();

                    header = await BuildHeaderSectionAsync(dto, websiteId, currentUuid, token, userId, now, isTemp, detailResult);

                    var logs = BuildLogSection(header, detailResult, currentUuid);

                    await SaveOrderAsync(header, detailResult, logs, now, userId, isTemp);

                    await tx.CommitAsync();
                });

                if (!isTemp && token.IsLogin && completedOrderRecipient != null)
                    await TrySyncCompletedOrderRecipientAsync(completedOrderRecipient, websiteId, currentUuid, header.Id);

                await FillPaymentMessageAndSendMailAsync(dto, websiteId, header!, output);

                output.Success = true;
                output.Object = header.Id;
            }
            catch (Exception ex)
            {
                output.Error = GetFullExceptionMessage(ex);
                await WriteAddHeaderCartDiagnosticsAsync(dto, token, uuid, isTemp, output.Error);
            }

            return output;
        }

        private async Task<long?> FindReusableTempOrderIdAsync(
            long websiteId,
            Guid uuid,
            Guid refreshToken,
            DateTime now)
        {
            if (refreshToken == Guid.Empty)
                return null;

            var latestFormalOrderId = await db.Order_Headers
                .AsNoTracking()
                .Where(e =>
                    e.FK_WebsiteId == websiteId &&
                    e.FK_UUID == uuid &&
                    e.Fk_Tid == refreshToken &&
                    !e.IsTemp &&
                    !e.IsDeleted)
                .Select(e => (long?)e.Id)
                .MaxAsync() ?? 0;

            var reusableAfter = now.AddMinutes(-30);

            return await db.Order_Headers
                .AsNoTracking()
                .Where(e =>
                    e.FK_WebsiteId == websiteId &&
                    e.FK_UUID == uuid &&
                    e.Fk_Tid == refreshToken &&
                    e.IsTemp &&
                    !e.IsDeleted &&
                    e.Id > latestFormalOrderId &&
                    e.CreationTime >= reusableAfter)
                .OrderByDescending(e => e.Id)
                .Select(e => (long?)e.Id)
                .FirstOrDefaultAsync();
        }

        private async Task<FormalOrderValidationResult> ValidateFormalOrderCompletenessAsync(OrderHeaderAddDto dto, long websiteId)
        {
            var missing = new List<string>();

            if (dto.OrderDetails == null || dto.OrderDetails.Count == 0)
                missing.Add("訂購商品");

            if (string.IsNullOrWhiteSpace(dto.Orderer))
                missing.Add("訂購人姓名");
            if (string.IsNullOrWhiteSpace(dto.OrdererEmail))
                missing.Add("訂購人 Email");
            else if (!System.Net.Mail.MailAddress.TryCreate(dto.OrdererEmail.Trim(), out _))
                throw new Exception("訂購人 Email 格式不正確。");
            if (string.IsNullOrWhiteSpace(dto.OrdererCellPhone))
                missing.Add("訂購人手機號碼");
            else if (!System.Text.RegularExpressions.Regex.IsMatch(dto.OrdererCellPhone.Trim(), @"^09\d{8}$"))
                throw new Exception("訂購人手機號碼格式不正確，請輸入 09 開頭的 10 碼手機號碼。");
            if (string.IsNullOrWhiteSpace(dto.OrdererAddress))
                missing.Add("訂購人地址");

            if (string.IsNullOrWhiteSpace(dto.Recipient))
                missing.Add("收件人姓名");
            if (string.IsNullOrWhiteSpace(dto.RecipientCellPhone))
                missing.Add("收件人手機號碼");
            else if (!System.Text.RegularExpressions.Regex.IsMatch(dto.RecipientCellPhone.Trim(), @"^09\d{8}$"))
                throw new Exception("收件人手機號碼格式不正確，請輸入 09 開頭的 10 碼手機號碼。");
            if (!string.IsNullOrWhiteSpace(dto.RecipientEmail) &&
                !System.Net.Mail.MailAddress.TryCreate(dto.RecipientEmail.Trim(), out _))
                throw new Exception("收件人 Email 格式不正確。");

            if (dto.Payment <= 0)
                missing.Add("付款方式");
            if (dto.Shipping <= 0)
                missing.Add("配送方式");

            if (missing.Count > 0)
                throw new Exception($"訂單資料尚未完成：{string.Join("、", missing)}。");

            var shipping = await db.LogisticsSettings
                .AsNoTracking()
                .Where(e => e.Id == dto.Shipping && e.FK_WebsiteId == websiteId && !e.IsDeleted)
                .Select(e => new { e.Id, e.LogisticsType })
                .FirstOrDefaultAsync();

            if (shipping == null)
                throw new Exception("選擇的配送方式不存在或不屬於目前網站，請重新選擇。");

            var paymentStoreSelectionMode = await (
                from value in db.PaymentTypesValues.AsNoTracking()
                join payment in db.PaymentTypes.AsNoTracking()
                    on value.FK_PaymentTypesId equals payment.Id
                where value.FK_WebsiteId == websiteId &&
                      value.Used &&
                      !value.IsDeleted &&
                      payment.Id == dto.Payment &&
                      !payment.IsDeleted
                select (CvsStoreSelectionModeEnum?)payment.CvsStoreSelectionMode)
                .FirstOrDefaultAsync();

            if (!paymentStoreSelectionMode.HasValue)
                throw new Exception("選擇的付款方式不存在或未在目前網站啟用，請重新選擇。");

            var paymentGatewaySelectsCvsStore =
                paymentStoreSelectionMode == CvsStoreSelectionModeEnum.PaymentGateway;

            if (IsCvsShippingType(shipping.LogisticsType))
            {
                if (paymentGatewaySelectsCvsStore)
                {
                    dto.CVSStoreID = null;
                    dto.CVSStoreName = null;
                    dto.CVSAddress = null;
                    dto.CVSTelephone = null;
                    dto.CVSOutSide = null;
                    dto.RecipientAddress = string.Empty;
                }
                else
                {
                    var missingStoreData = new List<string>();
                    if (string.IsNullOrWhiteSpace(dto.CVSStoreID)) missingStoreData.Add("門市代號");
                    if (string.IsNullOrWhiteSpace(dto.CVSStoreName)) missingStoreData.Add("門市名稱");
                    if (string.IsNullOrWhiteSpace(dto.CVSAddress)) missingStoreData.Add("門市地址");

                    if (missingStoreData.Count > 0)
                        throw new Exception($"超商取貨資料尚未完成：{string.Join("、", missingStoreData)}。請重新選擇取貨門市。");
                }
            }
            else
            {
                dto.CVSStoreID = null;
                dto.CVSStoreName = null;
                dto.CVSAddress = null;
                dto.CVSTelephone = null;
                dto.CVSOutSide = null;

                if (string.IsNullOrWhiteSpace(dto.RecipientAddress))
                    throw new Exception("請填寫收件人地址後再成立訂單。");
            }

            return new FormalOrderValidationResult
            {
                ShippingType = shipping.LogisticsType,
                PaymentGatewaySelectsCvsStore =
                    IsCvsShippingType(shipping.LogisticsType) && paymentGatewaySelectsCvsStore
            };
        }

        private sealed class FormalOrderValidationResult
        {
            public ShippingTypeEnum ShippingType { get; set; }
            public bool PaymentGatewaySelectsCvsStore { get; set; }
        }

        private static RecipientsDto BuildCompletedOrderRecipient(
            OrderHeaderAddDto dto,
            ShippingTypeEnum shippingType)
        {
            var isCvs = IsCvsShippingType(shippingType);

            return new RecipientsDto
            {
                Name = dto.Recipient.Trim(),
                Email = dto.RecipientEmail?.Trim() ?? string.Empty,
                Address = dto.RecipientAddress?.Trim() ?? string.Empty,
                ZipCode = dto.RecipientZipCode?.Trim() ?? string.Empty,
                CellPhone = dto.RecipientCellPhone.Trim(),
                TelePhone = dto.RecipientTelePhone?.Trim() ?? string.Empty,
                Sex = dto.RecipientSex ?? SexEnum.其他,
                LogisticsType = shippingType,
                CVSStoreID = isCvs ? dto.CVSStoreID?.Trim() ?? string.Empty : string.Empty,
                CVSStoreName = isCvs ? dto.CVSStoreName?.Trim() ?? string.Empty : string.Empty,
                CVSAddress = isCvs ? dto.CVSAddress?.Trim() ?? string.Empty : string.Empty,
                CVSTelephone = isCvs ? dto.CVSTelephone?.Trim() ?? string.Empty : string.Empty,
                CVSOutSide = isCvs ? dto.CVSOutSide?.Trim() ?? string.Empty : string.Empty
            };
        }

        private async Task TrySyncCompletedOrderRecipientAsync(
            RecipientsDto recipient,
            long websiteId,
            Guid uuid,
            long orderId)
        {
            try
            {
                var isWebsiteMember = await (
                    from frontUser in db.FrontUsers
                    join mapping in db.MappingFrontUserAndWebsite on frontUser.Id equals mapping.FK_UserId
                    where frontUser.UUID == uuid &&
                          mapping.FK_WebsiteId == websiteId &&
                          !frontUser.IsDeleted &&
                          !mapping.IsDeleted
                    select frontUser.Id)
                    .AnyAsync();

                if (!isWebsiteMember)
                    return;

                var result = await recipientsAppService.SaveCheckoutRecipient(recipient);
                if (!result.Success)
                {
                    await WriteCompletedOrderRecipientSyncFailureLogAsync(
                        websiteId,
                        orderId,
                        uuid,
                        result.Message ?? result.Error ?? "常用收件資訊同步失敗",
                        null);
                }
            }
            catch (Exception ex)
            {
                await WriteCompletedOrderRecipientSyncFailureLogAsync(
                    websiteId,
                    orderId,
                    uuid,
                    ex.Message,
                    ex);
            }
        }

        private async Task WriteCompletedOrderRecipientSyncFailureLogAsync(
            long websiteId,
            long orderId,
            Guid uuid,
            string error,
            Exception? ex)
        {
            try
            {
                await loginUserData.SetLogs(
                    0,
                    websiteId,
                    "OrderRecipientSyncFail",
                    JsonConvert.SerializeObject(new
                    {
                        OrderId = orderId,
                        UUID = uuid,
                        Error = error,
                        Exception = ex == null ? null : GetFullExceptionMessage(ex)
                    }));
            }
            catch
            {
                // 常用收件同步與記錄失敗都不能回滾已成立的訂單。
            }
        }

        private static bool IsCvsShippingType(ShippingTypeEnum logisticsType)
        {
            return logisticsType is
                ShippingTypeEnum.OK取貨 or
                ShippingTypeEnum.全家取貨 or
                ShippingTypeEnum.Seven取貨 or
                ShippingTypeEnum.萊爾富取貨 or
                ShippingTypeEnum.綠界_大宗寄倉_全家 or
                ShippingTypeEnum.綠界_大宗寄倉_711超商 or
                ShippingTypeEnum.綠界_大宗寄倉_711冷凍店取 or
                ShippingTypeEnum.綠界_大宗寄倉_萊爾富 or
                ShippingTypeEnum.綠界_門市寄取_全家 or
                ShippingTypeEnum.綠界_門市寄取_711超商 or
                ShippingTypeEnum.綠界_門市寄取_萊爾富 or
                ShippingTypeEnum.綠界_門市寄取_OK超商;
        }

        private static bool RecipientAddressContainsCvsStore(
            string recipientAddress,
            Order_Logistics? orderLogistics)
        {
            if (orderLogistics == null || string.IsNullOrWhiteSpace(recipientAddress))
                return false;

            var normalizedAddress = recipientAddress.Replace(" ", "");
            var storeName = orderLogistics.CVSStoreName?.Replace(" ", "") ?? string.Empty;
            var storeAddress = orderLogistics.CVSAddress?.Replace(" ", "") ?? string.Empty;

            if (!string.IsNullOrEmpty(storeAddress) &&
                string.Equals(normalizedAddress, storeAddress, StringComparison.OrdinalIgnoreCase))
                return true;

            return !string.IsNullOrEmpty(storeName) &&
                !string.IsNullOrEmpty(storeAddress) &&
                normalizedAddress.Contains(storeName, StringComparison.OrdinalIgnoreCase) &&
                normalizedAddress.Contains(storeAddress, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetFullExceptionMessage(Exception ex)
        {
            var messages = new List<string>();
            var current = ex;

            while (current != null)
            {
                if (!string.IsNullOrWhiteSpace(current.Message))
                    messages.Add(current.Message);

                current = current.InnerException;
            }

            return string.Join(" | ", messages.Distinct());
        }
        private static bool IsECPayApplePayPayment(PaymentType? payment)
        {
            return string.Equals(payment?.Code, "ECPayApplePay", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(payment?.Title, "ApplePay", StringComparison.OrdinalIgnoreCase);
        }
        private async Task WriteAddHeaderCartDiagnosticsAsync(OrderHeaderAddDto dto, TokenResponseDto? token, Guid? uuid, bool isTemp, string error)
        {
            try
            {
                var detailIds = dto.OrderDetails?
                    .Where(e => e != null)
                    .Select(e => e.Id)
                    .ToList() ?? new List<long>();

                var existingCartCount = detailIds.Count == 0
                    ? 0
                    : await db.ShoppingCarts.CountAsync(e => detailIds.Contains(e.Id) && !e.IsOrder);

                var matchingUuidCartCount = detailIds.Count == 0 || !uuid.HasValue
                    ? 0
                    : await db.ShoppingCarts.CountAsync(e => detailIds.Contains(e.Id) && e.UUID == uuid.Value && !e.IsOrder);

                await loginUserData.SetLogs(
                    0,
                    configuration.GetValue<long>("WebConfig:SiteId"),
                    "OrderAddHeaderFail",
                    JsonConvert.SerializeObject(new
                    {
                        IsTemp = isTemp,
                        Error = error,
                        TokenSuccess = token?.Success,
                        TokenRefreshToken = token?.RefreshToken,
                        UUID = uuid,
                        DetailCount = detailIds.Count,
                        DetailIds = detailIds,
                        ExistingCartCount = existingCartCount,
                        MatchingUuidCartCount = matchingUuidCartCount
                    })
                );
            }
            catch
            {
                // 診斷 log 不應影響下單流程。
            }
        }
        private async Task<DetailBuildResult> BuildDetailSectionAsync(OrderHeaderAddDto dto, long? userId, Guid uuid, DateTime now, bool previewOnly = false)
        {
            if (dto.OrderDetails == null || dto.OrderDetails.Count == 0)
                throw new Exception("沒有任何購買項目，無法建立訂單。");

            var cartIds = dto.OrderDetails.Select(d => d.Id).ToList();

            var carts = await db.ShoppingCarts
                .Include(sc => sc.Prod_Stock)
                    .ThenInclude(ps => ps.Prod)
                .Include(sc => sc.Prod_Price)
                .Where(sc =>
                    cartIds.Contains(sc.Id) &&
                    sc.UUID == uuid &&
                    !sc.IsOrder)
                .ToListAsync();

            if (carts.Count == 0)
                throw new Exception("購物車已失效或無任何品項，無法建立訂單。");

            if (carts.Count != cartIds.Count)
                throw new Exception("購物車資料有誤，請重新整理後再嘗試。");

            var currentAdditionalPrices = await ValidateExistingAdditionalCartsAsync(carts, now);

            var rewardCarts = await BuildCartMarketingRewardCartsAsync(
                dto,
                carts,
                uuid,
                userId,
                now,
                previewOnly);
            carts.AddRange(rewardCarts);

            var stockDict = carts
                .Select(sc => sc.Prod_Stock)
                .Where(ps => ps != null)
                .GroupBy(ps => ps!.Id)
                .ToDictionary(g => g.Key, g => g.First()!);

            var qtyByStockId = carts
                .GroupBy(sc => sc.FK_PSid)
                .ToDictionary(g => g.Key, g => g.Sum(sc => sc.Quantity));

            var specIds = carts
                .SelectMany(sc => new[]
                {
                    sc.FK_S1id,
                    sc.FK_S2id,
                    sc.Prod_Stock?.FK_S1id,
                    sc.Prod_Stock?.FK_S2id
                })
                .Where(id => id.HasValue && id.Value > 0)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();

            var specTitles = specIds.Any()
                ? await db.Prod_Specs
                    .IgnoreQueryFilters()
                    .Where(spec => specIds.Contains(spec.Id))
                    .ToDictionaryAsync(spec => spec.Id, spec => spec.Title)
                : new Dictionary<long, string>();

            foreach (var item in qtyByStockId)
            {
                var stockId = item.Key;
                var totalQty = item.Value;

                if (!stockDict.TryGetValue(stockId, out var stock) || stock == null)
                    throw new Exception($"找不到商品庫存資料（StockId={stockId}）。");

                var currentStock = stock.Stock ?? 0;

                if (currentStock < totalQty && stock.Prod?.NoStockManagement != true)
                    throw new Exception($"商品庫存不足（StockId={stockId}），剩餘 {currentStock}，欲購買 {totalQty}。");
            }

            decimal subtotal = 0;
            decimal discountEligibleSubtotal = 0;
            decimal totalBonus = 0;

            var discountItems = new List<CheckoutDiscountItemDto>();
            var bonusSetting = await bonusManagementAppService.GetBonusSettingForEdit();
            var bonusEnabled = bonusSetting?.BonusEnabled == true;

            foreach (var sc in carts)
            {
                var stock = sc.Prod_Stock;
                var currentS1Title = stock?.FK_S1id.HasValue == true && specTitles.TryGetValue(stock.FK_S1id.Value, out var checkoutS1Title)
                    ? checkoutS1Title
                    : null;
                var currentS2Title = stock?.FK_S2id.HasValue == true && specTitles.TryGetValue(stock.FK_S2id.Value, out var checkoutS2Title)
                    ? checkoutS2Title
                    : null;
                // Prod_Stock 仍存在且庫存足夠時，規格 ID／名稱異動由購物車畫面
                // 提醒使用者確認；正式下單時將目前規格名稱寫入最終快照。

                decimal unitPrice;
                int unitBonus;

                if (sc.IsAdditional && currentAdditionalPrices.TryGetValue(sc.Id, out var currentAdditionalPrice))
                {
                    unitPrice = currentAdditionalPrice;
                    unitBonus = 0;
                }
                else if (sc.Prod_Price != null)
                {
                    unitPrice = (decimal)(sc.Prod_Price.Price ?? 0);
                    unitBonus = sc.Prod_Price.Bonus ?? 0;
                }
                else
                {
                    unitPrice = (decimal)sc.Price;
                    unitBonus = sc.Bonus ?? 0;
                }

                if (!bonusEnabled && unitBonus > 0)
                {
                    throw new Exception("目前未開放紅利使用，請重新整理購物車後再送出訂單。");
                }

                var qty = sc.Quantity;

                subtotal += unitPrice * qty;
                totalBonus += unitBonus * qty;

                if (!sc.IsAdditional)
                {
                    discountEligibleSubtotal += unitPrice * qty;
                    discountItems.Add(new CheckoutDiscountItemDto
                    {
                        ShoppingCartId = sc.Id,
                        ProductId = sc.Prod_Stock?.FK_Pid ?? 0,
                        ProductStockId = sc.FK_PSid,
                        ProductPriceId = sc.FK_PriceId,
                        UnitPrice = unitPrice,
                        Quantity = qty
                    });
                }
                // 正式訂單才回寫購物車狀態
                if (!previewOnly)
                {
                    var productId = sc.Prod_Stock?.FK_Pid;
                    var productName = sc.Prod_Stock?.Prod?.Title;

                    // 商品名稱最早會在加入購物車時寫入；正式下單時再以
                    // 當下商品資料確認一次，並保留舊購物車名稱作為 fallback。
                    if (string.IsNullOrWhiteSpace(productName))
                        productName = sc.ProdName;

                    if (!productId.HasValue || productId.Value <= 0)
                        throw new Exception($"找不到商品資料（ShoppingCartId={sc.Id}），無法建立訂單。");

                    if (string.IsNullOrWhiteSpace(productName))
                        throw new Exception($"商品名稱為空（ShoppingCartId={sc.Id}），無法建立訂單。");

                    sc.Price = unitPrice;
                    sc.Bonus = bonusEnabled ? unitBonus : 0;
                    sc.ProductId = productId.Value;
                    sc.ProdName = productName.Trim();
                    sc.S1Title = currentS1Title;
                    sc.S2Title = currentS2Title;
                    sc.IsOrder = true;
                    sc.LastModifierUserId = userId;
                    sc.LastModificationTime = now;
                }
            }

            if (!previewOnly)
            {
                foreach (var item in qtyByStockId)
                {
                    var stock = stockDict[item.Key];

                    if (stock.Prod?.NoStockManagement == true)
                        continue;

                    stock.Stock = (stock.Stock ?? 0) - item.Value;
                    stock.LastModifierUserId = userId;
                    stock.LastModificationTime = now;
                }
            }

            var productSubtotalBeforeDiscount = subtotal;

            var discountResult = await checkoutDiscountService.CalculateAsync(
                new CheckoutDiscountInputDto
                {
                    ProductSubtotal = discountEligibleSubtotal,
                    Items = discountItems,
                    CouponId = dto.CouponId,
                    ShippingId = dto.Shipping,
                    PaymentId = dto.Payment,
                    PreviewOnly = previewOnly
                }
            );

            var checkoutDiscount = (int)Math.Round(
                discountResult.TotalDiscountAmount,
                MidpointRounding.AwayFromZero
            );

            checkoutDiscount = Math.Max(
                0,
                Math.Min(
                    checkoutDiscount,
                    (int)Math.Round(productSubtotalBeforeDiscount, MidpointRounding.AwayFromZero)
                )
            );

            subtotal = Math.Max(0, subtotal - checkoutDiscount);

            if (bonusEnabled && bonusSetting != null)
            {
                var userBonus = (await bonusManagementAppService
                    .GetQueryFrontUsersTotalAvaliableBonus(new List<Guid> { uuid }))
                    .FirstOrDefault();

                if (userBonus != null)
                {
                    var availableBonus = userBonus.TotalAvaliableBonus;

                    var productBonus = totalBonus;
                    var remainingBonus = Math.Max(0, availableBonus - productBonus);

                    int redeemBonus = 0;

                    var canRedeem =
                        bonusSetting.MaxRedemptionPercent != null &&
                        bonusSetting.MaxRedemptionPercent > 0 &&
                        bonusSetting.MinOrderForRedemption != null &&
                        bonusSetting.MinOrderForRedemption > 0 &&
                        subtotal >= bonusSetting.MinOrderForRedemption.Value;

                    if (canRedeem && remainingBonus > 0)
                    {
                        var percentageDiscountLimit = Math.Round(
                            subtotal * bonusSetting.MaxRedemptionPercent.Value / 100,
                            MidpointRounding.AwayFromZero);
                        var bonusDiscount = bonusSetting.MaximumDiscount.HasValue &&
                                            bonusSetting.MaximumDiscount.Value > 0
                            ? Math.Min(percentageDiscountLimit, bonusSetting.MaximumDiscount.Value)
                            : percentageDiscountLimit;

                        redeemBonus = (int)Math.Min(bonusDiscount, remainingBonus);

                        subtotal = Math.Max(0, subtotal - redeemBonus);
                    }

                    var finalBonusUsed = productBonus + redeemBonus;

                    if (finalBonusUsed > availableBonus)
                        throw new Exception("紅利點數不足，請重新確認後再送出訂單。");

                    totalBonus = finalBonusUsed;
                }
            }

            // 運費門檻使用所有折抵完成後的商品小計
            var freightResult = await CalculateFreightAsync(dto.Shipping, carts, subtotal);

            return new DetailBuildResult
            {
                ShoppingCarts = carts,
                StockDict = stockDict,
                Subtotal = subtotal,
                Discount = checkoutDiscount,
                DiscountBreakdownJson = SerializeDiscountBreakdown(
                    discountResult,
                    productSubtotalBeforeDiscount
                ),
                // 紅利是點數，維持整數
                TotalBonus = (int)Math.Round(totalBonus, MidpointRounding.AwayFromZero),
                Freight = freightResult.Freight,
                PackingPointTotal = freightResult.PackingPointTotal,
                BoxUsages = freightResult.BoxUsages
            };
        }

        private async Task<Dictionary<long, decimal>> ValidateExistingAdditionalCartsAsync(
            List<Coker.Core.Models.ShoppingCart> selectedCarts,
            DateTime now)
        {
            var additionalCarts = selectedCarts.Where(x => x.IsAdditional).ToList();
            if (!additionalCarts.Any())
                return new Dictionary<long, decimal>();

            var baseCarts = selectedCarts.Where(x => !x.IsAdditional).ToList();
            if (!baseCarts.Any())
                throw new Exception("加價購／贈品不可單獨結帳，請一併選擇符合活動資格的主要商品。");

            var parentSpecTitles = await LoadCartSpecTitlesAsync(baseCarts);

            var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
            var additionalStockIds = additionalCarts.Select(x => x.FK_PSid).Distinct().ToList();
            var additionalRewardItemIds = additionalCarts
                .Where(x => x.FK_MarketingRewardItemId.HasValue)
                .Select(x => x.FK_MarketingRewardItemId!.Value)
                .Distinct()
                .ToList();
            var campaigns = await db.MarketingCampaigns
                .AsNoTracking()
                .Include(x => x.Rules).ThenInclude(x => x.Condition)
                .Include(x => x.Rules).ThenInclude(x => x.ScopeItems)
                .Include(x => x.Rules).ThenInclude(x => x.Reward).ThenInclude(x => x.Items)
                .Where(x => !x.IsDeleted && x.FK_WebsiteId == websiteId &&
                            x.Status == MarketingDisplayStatusEnum.活動中 && x.StartTime <= now &&
                            (x.NeverEnd || (x.EndTime.HasValue && x.EndTime.Value >= now)))
                .Where(x => x.Rules.Any(r => !r.IsDeleted && r.Enabled &&
                    r.RuleType == MarketingRuleTypeEnum.AddOnPurchase &&
                    r.Reward.Items.Any(i => !i.IsDeleted && i.Enabled &&
                        (additionalRewardItemIds.Contains(i.Id) || additionalStockIds.Contains(i.FK_ProdStockId)))))
                .OrderBy(x => x.Priority).ThenBy(x => x.Id)
                .ToListAsync();

            var matched = new List<(MarketingCampaign Campaign, MarketingRule Rule, MarketingRewardItem Item, Coker.Core.Models.ShoppingCart Cart, int QualificationCount)>();

            foreach (var additional in additionalCarts)
            {
                (MarketingCampaign Campaign, MarketingRule Rule, MarketingRewardItem Item, int QualificationCount)? candidate = null;

                foreach (var campaign in campaigns.OrderByDescending(x => x.Rules.Any(rule =>
                    !rule.IsDeleted && rule.Enabled && rule.Reward != null &&
                    rule.Reward.Items.Any(item => !item.IsDeleted && item.Enabled &&
                        additional.FK_MarketingRewardItemId.HasValue &&
                        item.Id == additional.FK_MarketingRewardItemId.Value))))
                {
                    foreach (var rule in campaign.Rules.Where(x => !x.IsDeleted && x.Enabled &&
                                 x.RuleType == MarketingRuleTypeEnum.AddOnPurchase &&
                                 x.Condition != null && !x.Condition.IsDeleted &&
                                 x.Reward != null && !x.Reward.IsDeleted)
                                 .OrderByDescending(x => x.Reward.Items.Any(item =>
                                     !item.IsDeleted && item.Enabled &&
                                     additional.FK_MarketingRewardItemId.HasValue &&
                                     item.Id == additional.FK_MarketingRewardItemId.Value))
                                 .ThenByDescending(x => x.Reward.Items.Any(item =>
                                     !item.IsDeleted && item.Enabled &&
                                     !additional.FK_MarketingRewardItemId.HasValue &&
                                     item.FK_ProdStockId == additional.FK_PSid &&
                                     item.OfferPrice == additional.Price))
                                 .ThenBy(x => x.SortOrder))
                    {
                        var item = rule.Reward.Items.FirstOrDefault(x => !x.IsDeleted && x.Enabled &&
                            (additional.FK_MarketingRewardItemId.HasValue
                                ? x.Id == additional.FK_MarketingRewardItemId.Value
                                : x.FK_ProdStockId == additional.FK_PSid));
                        if (item == null)
                            continue;

                        var scopeIds = rule.ScopeItems.Where(x => !x.IsDeleted &&
                                x.TargetType == MarketingScopeTargetTypeEnum.Product)
                            .Select(x => x.TargetId).ToHashSet();
                        var conditionType = rule.Condition.ConditionType;
                        int qualificationCount;

                        if (conditionType == MarketingConditionTypeEnum.OrderAmount ||
                            conditionType == MarketingConditionTypeEnum.ScopeAmount)
                        {
                            var qualifying = conditionType == MarketingConditionTypeEnum.ScopeAmount
                                ? baseCarts.Where(x => x.Prod_Stock != null && scopeIds.Contains(x.Prod_Stock.FK_Pid))
                                : baseCarts.AsEnumerable();
                            var amount = qualifying.Sum(x => (x.Prod_Price?.Price ?? x.Price) * x.Quantity);
                            var threshold = rule.Condition.MinAmount ?? 0;
                            qualificationCount = threshold > 0 && amount >= threshold
                                ? (campaign.Repeatable ? (int)Math.Floor(amount / threshold) : 1)
                                : 0;
                        }
                        else if (conditionType == MarketingConditionTypeEnum.ScopeQuantity ||
                                 conditionType == MarketingConditionTypeEnum.BuySpecificProduct)
                        {
                            var quantity = baseCarts.Where(x => x.Prod_Stock != null && scopeIds.Contains(x.Prod_Stock.FK_Pid))
                                .Sum(x => x.Quantity);
                            var threshold = Math.Max(rule.Condition.MinQuantity ?? 1, 1);
                            qualificationCount = quantity >= threshold
                                ? (campaign.Repeatable ? quantity / threshold : 1)
                                : 0;
                        }
                        else
                        {
                            qualificationCount = 0;
                        }

                        if (qualificationCount > 0)
                        {
                            candidate = (campaign, rule, item, qualificationCount);
                            break;
                        }
                    }

                    if (candidate.HasValue)
                        break;
                }

                if (!candidate.HasValue)
                    throw new Exception($"「{additional.ProdName ?? "優惠商品"}」已不符合加價購／贈品資格，請返回購物車重新選擇。");

                matched.Add((candidate.Value.Campaign, candidate.Value.Rule, candidate.Value.Item, additional, candidate.Value.QualificationCount));
            }

            foreach (var group in matched.GroupBy(x => new { CampaignId = x.Campaign.Id, RuleId = x.Rule.Id }))
            {
                var first = group.First();
                var allowance = first.QualificationCount * Math.Max(first.Rule.Reward.SelectionQuantityPerQualification, 1);
                if (group.Sum(x => x.Cart.Quantity) > allowance)
                    throw new Exception($"「{first.Campaign.Name}」最多可選 {allowance} 件優惠商品，請調整後再結帳。");

                foreach (var itemGroup in group.GroupBy(x => x.Item.Id))
                {
                    var item = itemGroup.First().Item;
                    var itemLimit = Math.Max(item.MaxQuantityPerOrder, 1) *
                        (first.Campaign.Repeatable ? first.QualificationCount : 1);
                    if (itemGroup.Sum(x => x.Cart.Quantity) > itemLimit)
                        throw new Exception($"「{itemGroup.First().Cart.ProdName ?? "優惠商品"}」超過活動可選上限。");
                }
            }

            foreach (var match in matched)
            {
                var parentSnapshot = BuildAdditionalParentSnapshot(
                    match.Rule,
                    baseCarts,
                    parentSpecTitles
                );
                match.Cart.AdditionalParentShoppingCartId = parentSnapshot.ParentShoppingCartId;
                match.Cart.AdditionalParentLabel = parentSnapshot.Label;
            }

            return matched.ToDictionary(x => x.Cart.Id, x => x.Item.OfferPrice);
        }

        private async Task<List<Coker.Core.Models.ShoppingCart>> BuildCartMarketingRewardCartsAsync(
            OrderHeaderAddDto dto,
            List<Coker.Core.Models.ShoppingCart> selectedCarts,
            Guid uuid,
            long? userId,
            DateTime now,
            bool previewOnly)
        {
            var selections = (dto.RewardSelections ?? new List<ShoppingCartRewardSelectionDto>())
                .Where(x => x.CampaignId > 0 && x.RuleId > 0 && x.RewardItemId > 0 && x.Quantity > 0)
                .GroupBy(x => new { x.CampaignId, x.RuleId, x.RewardItemId })
                .Select(x => new ShoppingCartRewardSelectionDto
                {
                    CampaignId = x.Key.CampaignId,
                    RuleId = x.Key.RuleId,
                    RewardItemId = x.Key.RewardItemId,
                    Quantity = x.Sum(y => y.Quantity)
                })
                .ToList();

            if (!selections.Any())
                return new List<Coker.Core.Models.ShoppingCart>();

            var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
            var campaignIds = selections.Select(x => x.CampaignId).Distinct().ToList();
            var ruleIds = selections.Select(x => x.RuleId).Distinct().ToList();
            var campaigns = await db.MarketingCampaigns
                .Include(x => x.Rules).ThenInclude(x => x.Condition)
                .Include(x => x.Rules).ThenInclude(x => x.ScopeItems)
                .Include(x => x.Rules).ThenInclude(x => x.Reward).ThenInclude(x => x.Items)
                    .ThenInclude(x => x.ProdStock).ThenInclude(x => x.Prod)
                .Where(x => campaignIds.Contains(x.Id) && x.FK_WebsiteId == websiteId && !x.IsDeleted)
                .ToListAsync();

            var activeCampaigns = campaigns
                .Where(x => x.Status == MarketingDisplayStatusEnum.活動中 && x.StartTime <= now &&
                            (x.NeverEnd || (x.EndTime.HasValue && x.EndTime.Value >= now)))
                .ToDictionary(x => x.Id);
            var baseCarts = selectedCarts.Where(x => !x.IsAdditional).ToList();
            var parentSpecTitles = await LoadCartSpecTitlesAsync(baseCarts);
            var result = new List<Coker.Core.Models.ShoppingCart>();

            foreach (var selectionGroup in selections.GroupBy(x => new { x.CampaignId, x.RuleId }))
            {
                if (!activeCampaigns.TryGetValue(selectionGroup.Key.CampaignId, out var campaign))
                    throw new Exception("所選的滿額優惠已結束，請重新整理購物車。");

                var rule = campaign.Rules.FirstOrDefault(x => x.Id == selectionGroup.Key.RuleId &&
                    ruleIds.Contains(x.Id) && !x.IsDeleted && x.Enabled &&
                    x.RuleType == MarketingRuleTypeEnum.AddOnPurchase &&
                    x.Condition != null && !x.Condition.IsDeleted &&
                    x.Reward != null && !x.Reward.IsDeleted);
                if (rule == null)
                    throw new Exception("所選的滿額優惠規則已變更，請重新選擇優惠商品。");

                var conditionType = rule.Condition.ConditionType;
                if (conditionType != MarketingConditionTypeEnum.OrderAmount &&
                    conditionType != MarketingConditionTypeEnum.ScopeAmount)
                    throw new Exception("此優惠不適用於購物車滿額選取。");

                var scopeProductIds = rule.ScopeItems
                    .Where(x => !x.IsDeleted && x.TargetType == MarketingScopeTargetTypeEnum.Product)
                    .Select(x => x.TargetId).ToHashSet();
                var qualifyingCarts = conditionType == MarketingConditionTypeEnum.ScopeAmount
                    ? baseCarts.Where(x => x.Prod_Stock != null && scopeProductIds.Contains(x.Prod_Stock.FK_Pid))
                    : baseCarts.AsEnumerable();
                var qualifyingAmount = qualifyingCarts.Sum(x =>
                    (x.Prod_Price?.Price ?? x.Price) * x.Quantity);
                var minAmount = rule.Condition.MinAmount ?? 0;
                if (minAmount <= 0 || qualifyingAmount < minAmount)
                    throw new Exception($"尚未達到「{campaign.Name}」的滿額門檻。");

                var qualificationCount = campaign.Repeatable
                    ? Math.Max(1, (int)Math.Floor(qualifyingAmount / minAmount))
                    : 1;
                var parentSnapshot = BuildAdditionalParentSnapshot(
                    rule,
                    baseCarts,
                    parentSpecTitles
                );
                var totalAllowance = qualificationCount * Math.Max(rule.Reward.SelectionQuantityPerQualification, 1);
                var existingRuleQuantity = selectedCarts
                    .Where(x => x.IsAdditional && rule.Reward.Items.Any(item =>
                        x.FK_MarketingRewardItemId.HasValue
                            ? item.Id == x.FK_MarketingRewardItemId.Value
                            : item.FK_ProdStockId == x.FK_PSid && item.OfferPrice == x.Price))
                    .Sum(x => x.Quantity);
                if (existingRuleQuantity + selectionGroup.Sum(x => x.Quantity) > totalAllowance)
                    throw new Exception($"「{campaign.Name}」最多可選 {totalAllowance} 件優惠商品。");

                foreach (var selection in selectionGroup)
                {
                    var rewardItem = rule.Reward.Items.FirstOrDefault(x => x.Id == selection.RewardItemId &&
                        !x.IsDeleted && x.Enabled && x.ProdStock != null && !x.ProdStock.IsDeleted &&
                        x.ProdStock.Prod != null && !x.ProdStock.Prod.IsDeleted &&
                        x.ProdStock.Prod.Visible && !x.ProdStock.Prod.RemovedFromShelves);
                    if (rewardItem == null)
                        throw new Exception("優惠商品已下架或活動內容已變更，請重新選擇。");

                    var itemLimit = Math.Max(rewardItem.MaxQuantityPerOrder, 1) *
                        (campaign.Repeatable ? qualificationCount : 1);
                    var existingItemQuantity = selectedCarts
                        .Where(x => x.IsAdditional &&
                            (x.FK_MarketingRewardItemId.HasValue
                                ? x.FK_MarketingRewardItemId.Value == rewardItem.Id
                                : x.FK_PSid == rewardItem.FK_ProdStockId && x.Price == rewardItem.OfferPrice))
                        .Sum(x => x.Quantity);
                    if (existingItemQuantity + selection.Quantity > itemLimit)
                        throw new Exception($"「{rewardItem.ProdStock.Prod.Title}」最多可選 {itemLimit} 件。");

                    var alreadySelected = selectedCarts.Concat(result)
                        .Where(x => x.FK_PSid == rewardItem.FK_ProdStockId)
                        .Sum(x => x.Quantity);
                    if (!rewardItem.ProdStock.Prod.NoStockManagement &&
                        alreadySelected + selection.Quantity > (rewardItem.ProdStock.Stock ?? 0))
                        throw new Exception($"「{rewardItem.ProdStock.Prod.Title}」庫存不足，請調整數量。");

                    var cart = new Coker.Core.Models.ShoppingCart
                    {
                        FK_Tid = selectedCarts.First().FK_Tid,
                        UUID = uuid,
                        FK_Uid = userId,
                        FK_PSid = rewardItem.FK_ProdStockId,
                        FK_PriceId = null,
                        FK_S1id = rewardItem.ProdStock.FK_S1id,
                        FK_S2id = rewardItem.ProdStock.FK_S2id,
                        Quantity = selection.Quantity,
                        Price = rewardItem.OfferPrice,
                        Bonus = 0,
                        IsAdditional = true,
                        FK_MarketingRewardItemId = rewardItem.Id,
                        AdditionalParentShoppingCartId = parentSnapshot.ParentShoppingCartId,
                        AdditionalParentLabel = parentSnapshot.Label,
                        IsOrder = !previewOnly,
                        ProductId = rewardItem.ProdStock.FK_Pid,
                        ProdName = rewardItem.ProdStock.Prod.Title,
                        Ser_No = 500,
                        CreatorUserId = userId ?? 0,
                        CreationTime = now,
                        Prod_Stock = rewardItem.ProdStock
                    };
                    if (!previewOnly)
                        db.ShoppingCarts.Add(cart);
                    result.Add(cart);
                }
            }

            return result;
        }

        private async Task<Dictionary<long, string>> LoadCartSpecTitlesAsync(
            IEnumerable<Coker.Core.Models.ShoppingCart> carts)
        {
            var specIds = carts
                .SelectMany(x => new[]
                {
                    x.Prod_Stock?.FK_S1id ?? x.FK_S1id,
                    x.Prod_Stock?.FK_S2id ?? x.FK_S2id
                })
                .Where(x => x.HasValue && x.Value > 0)
                .Select(x => x!.Value)
                .Distinct()
                .ToList();

            return specIds.Any()
                ? await db.Prod_Specs
                    .IgnoreQueryFilters()
                    .Where(x => specIds.Contains(x.Id))
                    .ToDictionaryAsync(x => x.Id, x => x.Title)
                : new Dictionary<long, string>();
        }

        private static (long? ParentShoppingCartId, string Label) BuildAdditionalParentSnapshot(
            Core.Models.MarketingRule rule,
            IReadOnlyList<Coker.Core.Models.ShoppingCart> baseCarts,
            IReadOnlyDictionary<long, string> specTitles)
        {
            var conditionType = rule.Condition?.ConditionType;
            if (conditionType == MarketingConditionTypeEnum.OrderAmount ||
                conditionType == MarketingConditionTypeEnum.OrderQuantity ||
                conditionType == MarketingConditionTypeEnum.ScopeAmount)
            {
                return (null, "本筆訂單");
            }

            var scopeProductIds = rule.ScopeItems
                .Where(x => !x.IsDeleted && x.TargetType == MarketingScopeTargetTypeEnum.Product)
                .Select(x => x.TargetId)
                .ToHashSet();
            var parents = baseCarts
                .Where(x => x.Prod_Stock != null && scopeProductIds.Contains(x.Prod_Stock.FK_Pid))
                .ToList();

            if (!parents.Any())
                return (null, "本筆訂單");

            var label = string.Join("、", parents
                .Select(x => FormatShoppingCartProductLabel(x, specTitles))
                .Distinct());
            return (parents.Last().Id, label);
        }

        private static string FormatShoppingCartProductLabel(
            Coker.Core.Models.ShoppingCart cart,
            IReadOnlyDictionary<long, string> specTitles)
        {
            var productName = cart.Prod_Stock?.Prod?.Title ?? cart.ProdName ?? "商品";
            var specIds = new[]
            {
                cart.Prod_Stock?.FK_S1id ?? cart.FK_S1id,
                cart.Prod_Stock?.FK_S2id ?? cart.FK_S2id
            };
            var specifications = specIds
                .Where(x => x.HasValue && specTitles.ContainsKey(x.Value))
                .Select(x => specTitles[x!.Value])
                .Where(x => !string.IsNullOrWhiteSpace(x));
            var specification = string.Join("、", specifications);

            return string.IsNullOrWhiteSpace(specification)
                ? productName
                : $"{productName}（{specification}）";
        }

        private static int CalculateOrderEarnPoints(
            decimal eligibleSubtotal,
            GetBonusSettingForEditOutput? bonusSetting)
        {
            if (bonusSetting?.BonusEnabled != true || eligibleSubtotal <= 0)
                return 0;

            var minimumOrderAmount = bonusSetting.MinOrderForEarnPoints ?? 0;
            if (minimumOrderAmount <= 0 || eligibleSubtotal < minimumOrderAmount)
                return 0;

            decimal earnPoints;
            if (bonusSetting.RewardCalculationType == BonusRewardCalculationTypeEnum.FixedPoints)
            {
                var fixedPoints = bonusSetting.RewardFixedPoints ?? 0;
                if (fixedPoints <= 0)
                    return 0;

                var multiplier = bonusSetting.RewardFixedPointsCumulative
                    ? Math.Floor(eligibleSubtotal / minimumOrderAmount)
                    : 1;
                earnPoints = multiplier * fixedPoints;
            }
            else
            {
                var rewardRatePercent = bonusSetting.RewardRatePercent ?? 0;
                if (rewardRatePercent <= 0)
                    return 0;

                earnPoints = Math.Floor(eligibleSubtotal * rewardRatePercent / 100);
            }

            if (earnPoints <= 0)
                return 0;

            return earnPoints >= int.MaxValue ? int.MaxValue : (int)earnPoints;
        }

        private async Task<Order_Header> BuildHeaderSectionAsync(
            OrderHeaderAddDto dto,
            long websiteId,
            Guid uuid,
            dynamic token,
            long? userId,
            DateTime now,
            bool isTemp,
            DetailBuildResult? detailResult)
        {
            Order_Header? oh;
            ShippingTypeEnum? LogisticsSubType = await db.LogisticsSettings
                    .Where(e => e.Id == dto.Shipping && e.FK_WebsiteId == websiteId && !e.IsDeleted)
                    .Select(e => (ShippingTypeEnum?)e.LogisticsType)
                    .FirstOrDefaultAsync();

            var IsCVSStore = LogisticsSubType != null && IsCvsShippingType(LogisticsSubType.Value);

            if (IsCVSStore &&
                !string.IsNullOrWhiteSpace(dto.CVSStoreName) &&
                !string.IsNullOrWhiteSpace(dto.CVSAddress))
                dto.RecipientAddress = $"{GetCVSType((ShippingTypeEnum)LogisticsSubType)}-{dto.CVSStoreName}({dto.CVSAddress})";
            else if (IsCVSStore)
                dto.RecipientAddress = string.Empty;

            if (dto.OrderId != null)
            {
                Guid refreshToken = token.RefreshToken ?? Guid.Empty;
                oh = await db.Order_Headers
                    .FirstOrDefaultAsync(e =>
                        e.Id == dto.OrderId &&
                        e.FK_WebsiteId == websiteId &&
                        e.FK_UUID == uuid &&
                        e.Fk_Tid == refreshToken &&
                        e.IsTemp &&
                        !e.IsDeleted);

                if (oh == null)
                    throw new Exception("找不到對應的暫存訂單。");

                // Apple Pay 的伺服器通知可能早於手機完成暫存單正式化。
                // 已由金流確認付款的狀態不可被前端送回的待確認狀態覆蓋。
                var stateBeforeFormalization = oh.State;
                var completedDateBeforeFormalization = oh.CompletedDate;

                mapper.Map(dto, oh);

                if (!isTemp && stateBeforeFormalization == OrderStatusEnum.已付款)
                {
                    oh.State = OrderStatusEnum.已付款;
                    oh.CompletedDate = completedDateBeforeFormalization;
                }

                oh.FK_WebsiteId = websiteId;
                oh.FK_UUID = uuid;
                oh.Fk_Tid = token.RefreshToken;
                oh.Fk_UserId = userId;
                oh.CreationTime = now;

                ApplyDetailResultToHeader(oh, detailResult);

                if (detailResult != null)
                {
                    var bonusSetting = await bonusManagementAppService.GetBonusSettingForEdit();
                    var bonusEnabled = bonusSetting?.BonusEnabled == true;

                    // 只有正式訂單才扣紅利
                    if (!isTemp && bonusEnabled && detailResult.TotalBonus > 0)
                    {
                        var bonusResult = await bonusManagementAppService.SaveTransaction(new CreateUserTransactionDto
                        {
                            IsSendMail = false,
                            TransactionOperation = "-",
                            MemberUUID = new List<Guid> { uuid },
                            TransactionPoint = detailResult.TotalBonus,
                            TransactionReason = $"購物使用紅利點數-訂單編號：{oh.Id:D9}",
                            RefKey = oh.Id,
                            Type = BonusLogTypeEnum.Redeem,
                            EnableIdempotencyByRefKey = true
                        });

                        if (!bonusResult.Success)
                            throw new Exception(bonusResult.Message ?? "紅利點數扣除失敗，無法建立訂單。");
                    }

                    // 正式訂單依折抵後商品小計計算回饋；暫存單不保留回饋紅利
                    oh.GetBonus = !isTemp
                        ? CalculateOrderEarnPoints(detailResult.Subtotal, bonusSetting)
                        : 0;

                    ApplyBoxMemoToHeader(oh, detailResult);
                }

                try
                {
                    await loginUserData.SaveChanges(oh);
                }
                catch (Exception ex)
                {
                    throw new Exception($"更新暫存訂單主檔儲存失敗：{GetFullExceptionMessage(ex)}", ex);
                }
            }
            else
            {
                oh = mapper.Map<Order_Header>(dto);

                oh.FK_WebsiteId = websiteId;
                oh.FK_UUID = uuid;
                oh.Fk_Tid = token.RefreshToken;
                oh.Fk_UserId = userId;
                oh.CreationTime = now;

                db.Order_Headers.Add(oh);
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    throw new Exception($"新增訂單主檔儲存失敗：{GetFullExceptionMessage(ex)}", ex);
                }

                if (detailResult != null)
                {
                    ApplyDetailResultToHeader(oh, detailResult);

                    var bonusSetting = await bonusManagementAppService.GetBonusSettingForEdit();
                    var bonusEnabled = bonusSetting?.BonusEnabled == true;

                    // 只有正式訂單才扣紅利
                    if (!isTemp && bonusEnabled && detailResult.TotalBonus > 0)
                    {
                        var bonusResult = await bonusManagementAppService.SaveTransaction(new CreateUserTransactionDto
                        {
                            IsSendMail = false,
                            TransactionOperation = "-",
                            MemberUUID = new List<Guid> { uuid },
                            TransactionPoint = detailResult.TotalBonus,
                            TransactionReason = $"購物使用紅利點數-訂單編號：{oh.Id:D9}",
                            RefKey = oh.Id,
                            Type = BonusLogTypeEnum.Redeem,
                            EnableIdempotencyByRefKey = true
                        });

                        if (!bonusResult.Success)
                            throw new Exception(bonusResult.Message ?? "紅利點數扣除失敗，無法建立訂單。");
                    }

                    // 正式訂單依折抵後商品小計計算回饋；暫存單不保留回饋紅利
                    oh.GetBonus = !isTemp
                        ? CalculateOrderEarnPoints(detailResult.Subtotal, bonusSetting)
                        : 0;

                    ApplyBoxMemoToHeader(oh, detailResult);

                    try
                    {
                        await db.SaveChangesAsync();
                    }
                    catch (Exception ex)
                    {
                        throw new Exception($"更新訂單金額儲存失敗：{GetFullExceptionMessage(ex)}", ex);
                    }
                }
            }

            await UpsertOrderLogisticsAsync(
                oh,
                dto,
                LogisticsSubType,
                IsCVSStore,
                userId,
                now);

            return oh;
        }

        private async Task UpsertOrderLogisticsAsync(
            Order_Header header,
            OrderHeaderAddDto dto,
            ShippingTypeEnum? logisticsSubType,
            bool isCvsStore,
            long? userId,
            DateTime now)
        {
            var requiresLogisticsRecord = logisticsSubType != null &&
                (logisticsSubType == ShippingTypeEnum.綠界_中華郵政 ||
                 logisticsSubType == ShippingTypeEnum.綠界_黑貓_常溫 ||
                 logisticsSubType == ShippingTypeEnum.綠界_黑貓_冷藏 ||
                 logisticsSubType == ShippingTypeEnum.綠界_黑貓_冷凍 ||
                 isCvsStore);

            var activeLogistics = await db.Order_Logistics
                .Where(e => e.FK_OhId == header.Id && !e.IsDeleted)
                .OrderByDescending(e => e.Id)
                .ToListAsync();

            if (!requiresLogisticsRecord)
            {
                if (activeLogistics.Count == 0)
                    return;

                foreach (var staleLogistics in activeLogistics)
                {
                    staleLogistics.IsDeleted = true;
                    staleLogistics.DeletionTime = now;
                    staleLogistics.DeleterUserId = userId ?? 0;
                }

                await db.SaveChangesAsync();
                return;
            }

            var orderLogistics = activeLogistics.FirstOrDefault();

            foreach (var duplicateLogistics in activeLogistics.Skip(1))
            {
                duplicateLogistics.IsDeleted = true;
                duplicateLogistics.DeletionTime = now;
                duplicateLogistics.DeleterUserId = userId ?? 0;
            }

            if (orderLogistics == null)
            {
                orderLogistics = new Order_Logistics
                {
                    FK_OhId = header.Id,
                    CreatorUserId = userId ?? 0,
                    CreationTime = now
                };
                db.Order_Logistics.Add(orderLogistics);
            }

            orderLogistics.LogisticsSubType = GetLogisticsSubType(logisticsSubType!.Value);
            if (isCvsStore)
            {
                orderLogistics.LogisticsType ="CVS";
                orderLogistics.CVSStoreID = dto.CVSStoreID;
                orderLogistics.CVSStoreName = dto.CVSStoreName;
                orderLogistics.CVSAddress = dto.CVSAddress;
                orderLogistics.CVSTelephone = dto.CVSTelephone;
                orderLogistics.CVSOutSide = dto.CVSOutSide;
            }
            else
            {
                orderLogistics.LogisticsType = "HOME";
                orderLogistics.ReceiverZipCode = header.RecipientZipCode;
                orderLogistics.ReceiverAddress = header.RecipientAddress;
                orderLogistics.Specification ??= "0001";
                switch (logisticsSubType)
                {
                    case ShippingTypeEnum.綠界_中華郵政:
                    case ShippingTypeEnum.綠界_黑貓_常溫:
                        orderLogistics.Temperature = "0001";
                        break;
                    case ShippingTypeEnum.綠界_黑貓_冷藏:
                        orderLogistics.Temperature = "0002";
                        break;
                    case ShippingTypeEnum.綠界_黑貓_冷凍:
                        orderLogistics.Temperature = "0003";
                        break;
                }
            }

            try
            {
                await db.SaveChangesAsync();

                var persisted = await db.Order_Logistics
                    .AsNoTracking()
                    .AnyAsync(e =>
                        e.FK_OhId == header.Id &&
                        !e.IsDeleted &&
                        e.LogisticsType == orderLogistics.LogisticsType &&
                        (!isCvsStore || e.CVSStoreID == dto.CVSStoreID));

                if (!persisted)
                    throw new Exception("訂單物流資料寫入後無法讀回，請勿重複付款並聯絡管理員。");
            }
            catch (Exception ex)
            {
                throw new Exception($"訂單物流儲存失敗：{GetFullExceptionMessage(ex)}", ex);
            }
        }

        private static void ApplyBoxMemoToHeader(Order_Header oh, DetailBuildResult? detailResult)
        {
            if (detailResult == null)
            {
                oh.SystemMemo = null;
                return;
            }

            var memoParts = new List<string>();

            if (detailResult.BoxUsages != null && detailResult.BoxUsages.Any())
            {
                var boxMemo = string.Join("、", detailResult.BoxUsages
                    .Select(x => $"{x.Name} × {x.Count}"));

                memoParts.Add($"配箱資訊：{boxMemo}（運費：{detailResult.Freight}）");
            }

            oh.SystemMemo = memoParts.Any()
                ? string.Join("；", memoParts)
                : null;
        }
        // 金額顯示格式：依商店標價幣別的小數位數。
        // 設定未存過時 CurrencyCatalog 會退回預設（TWD／0 位小數）。
        // 紅利與包材是點數不是金額，一律維持 "#,##0"。
        private async Task<string> GetPriceFormatAsync(long websiteId)
        {
            var currencyCode = await (
                from sd in db.StoreSetDetail
                join ss in db.StoreSet on sd.FK_StoreSetId equals ss.Id
                where sd.FK_WebsiteId == websiteId
                where ss.key == "priceCurrency"
                select sd.value
            ).FirstOrDefaultAsync();

            var digits = CurrencyCatalog.Resolve(currencyCode).DecimalDigits;
            return digits > 0 ? "#,##0." + new string('0', digits) : "#,##0";
        }

        private static void ApplyDetailResultToHeader(Order_Header oh, DetailBuildResult? detailResult)
        {
            if (detailResult == null) return;

            // 暫存單與正式單都要覆寫金額
            oh.Subtotal = detailResult.Subtotal;
            oh.Discount = detailResult.Discount;
            oh.DiscountBreakdownJson = detailResult.DiscountBreakdownJson;
            oh.Bonus = detailResult.TotalBonus;
            oh.Freight = detailResult.Freight;
        }

        private static string? SerializeDiscountBreakdown(
            CheckoutDiscountResultDto discountResult,
            decimal productAmount)
        {
            var appliedDiscounts = discountResult.AppliedDiscounts
                .Where(x => x.DiscountAmount > 0)
                .ToList();

            var hasAdditionalProductAmount =
                discountResult.EligibleProductAmount > 0 &&
                productAmount > discountResult.EligibleProductAmount;

            if (!appliedDiscounts.Any() && !hasAdditionalProductAmount)
                return null;

            var snapshot = new OrderDiscountBreakdownDto
            {
                Version = 1,
                EligibleProductAmount = discountResult.EligibleProductAmount,
                TotalDiscountAmount = appliedDiscounts.Sum(x => x.DiscountAmount),
                Items = appliedDiscounts.Select(x => new OrderDiscountBreakdownItemDto
                {
                    SourceType = x.SourceType,
                    CampaignId = x.CampaignId,
                    RuleId = x.RuleId,
                    CouponId = x.CouponId,
                    Name = x.Name,
                    CampaignType = x.CampaignType,
                    RuleType = x.RuleType,
                    ThresholdAmount = x.ThresholdAmount,
                    BaseAmount = x.BaseAmount,
                    DiscountAmount = x.DiscountAmount,
                    AppliedTimes = x.AppliedTimes
                }).ToList()
            };

            return JsonConvert.SerializeObject(snapshot, Formatting.None);
        }

        private static OrderDiscountBreakdownDto? DeserializeDiscountBreakdown(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                var snapshot = JsonConvert.DeserializeObject<OrderDiscountBreakdownDto>(json);
                return snapshot != null &&
                    (snapshot.EligibleProductAmount > 0 || snapshot.Items?.Any() == true)
                        ? snapshot
                        : null;
            }
            catch (JsonException)
            {
                // 舊訂單或損壞的快照仍可使用 Order_Header.Discount 顯示折扣合計。
                return null;
            }
        }

        private static string BuildDiscountBreakdownMailRows(string? json)
        {
            var snapshot = DeserializeDiscountBreakdown(json);
            if (snapshot == null)
                return "";

            var items = snapshot.Items
                .Where(item => item.DiscountAmount > 0)
                .ToList();
            var isSingleItem = items.Count == 1;

            return string.Join("", items.Select(item =>
            {
                var name = System.Net.WebUtility.HtmlEncode(
                    string.IsNullOrWhiteSpace(item.Name) ? "活動折扣" : item.Name
                );
                var repeatText = item.AppliedTimes > 1
                    ? $"（套用 {item.AppliedTimes} 次）"
                    : "";
                var rowClass = isSingleItem ? "text-end text-bold" : "text-end";
                var amountClass = isSingleItem
                    ? "text-red ms-1 text-size1_25"
                    : "text-red ms-1";

                return $@"<tr>
                    <td colspan='6' class='{rowClass}'>{name}{repeatText}
                    <span class='{amountClass}'>-{item.DiscountAmount.ToString("$#,##0")}</span></td>
                </tr>";
            }));
        }

        private static bool ShouldShowDiscountTotal(string? json)
        {
            var snapshot = DeserializeDiscountBreakdown(json);
            var itemCount = snapshot?.Items?.Count(item => item.DiscountAmount > 0) ?? 0;

            // 舊訂單沒有明細快照時仍顯示折扣總額；只有一筆明細時則避免重複顯示。
            return itemCount != 1;
        }

        private static string BuildEligibleProductAmountMailRow(string? json, decimal productAmount)
        {
            var snapshot = DeserializeDiscountBreakdown(json);
            if (snapshot == null ||
                snapshot.EligibleProductAmount <= 0 ||
                productAmount <= snapshot.EligibleProductAmount)
            {
                return "";
            }

            return $@"<tr>
                <td colspan='6' class='text-end'>一般商品金額（不含加價購）
                <span class='ms-1 text-size1_25'>{snapshot.EligibleProductAmount.ToString("$#,##0")}</span></td>
            </tr>";
        }

        private string GetCVSType(ShippingTypeEnum type)
        {
            switch (type)
            {
                case ShippingTypeEnum.OK取貨:
                case ShippingTypeEnum.綠界_門市寄取_OK超商:
                    return "OK超商";
                case ShippingTypeEnum.全家取貨:
                case ShippingTypeEnum.綠界_大宗寄倉_全家:
                case ShippingTypeEnum.綠界_門市寄取_全家:
                    return "全家";
                case ShippingTypeEnum.Seven取貨:
                case ShippingTypeEnum.綠界_大宗寄倉_711超商:
                case ShippingTypeEnum.綠界_大宗寄倉_711冷凍店取:
                case ShippingTypeEnum.綠界_門市寄取_711超商:
                    return "7-Eleven";
                case ShippingTypeEnum.萊爾富取貨:
                case ShippingTypeEnum.綠界_大宗寄倉_萊爾富:
                case ShippingTypeEnum.綠界_門市寄取_萊爾富:
                    return "萊爾富";
                default:
                    return "";
            }
        }
        private string GetLogisticsSubType(ShippingTypeEnum type)
        {
            switch (type)
            {
                case ShippingTypeEnum.綠界_大宗寄倉_全家:
                    return "FAMI";
                case ShippingTypeEnum.綠界_大宗寄倉_711超商:
                    return "UNIMART";
                case ShippingTypeEnum.綠界_大宗寄倉_711冷凍店取:
                    return "UNIMARTFREEZE";
                case ShippingTypeEnum.綠界_大宗寄倉_萊爾富:
                    return "HILIFE";
                case ShippingTypeEnum.綠界_門市寄取_全家:
                    return "FAMIC2C";
                case ShippingTypeEnum.綠界_門市寄取_711超商:
                    return "UNIMARTC2C";
                case ShippingTypeEnum.綠界_門市寄取_萊爾富:
                    return "HILIFEC2C";
                case ShippingTypeEnum.綠界_門市寄取_OK超商:
                    return "OKMARTC2C";
                case ShippingTypeEnum.綠界_中華郵政:
                    return "POST";
                case ShippingTypeEnum.綠界_黑貓_常溫:
                case ShippingTypeEnum.綠界_黑貓_冷藏:
                case ShippingTypeEnum.綠界_黑貓_冷凍:
                    return "TCAT";
                default:
                    return "";
            }
        }
        private async Task<FreightCalcResult> CalculateFreightAsync(long shippingId, List<Coker.Core.Models.ShoppingCart> carts, decimal subtotal)
        {
            var setting = await db.LogisticsSettings
                .Include(x => x.logisticsBoxFees)
                    .ThenInclude(x => x.logisticsBox)
                .FirstOrDefaultAsync(x => x.Id == shippingId && !x.IsDeleted);

            if (setting == null)
                throw new Exception("查無運費設定資料。");

            switch (setting.FreightType)
            {
                case FreightTypeEnum.免運費:
                    return new FreightCalcResult
                    {
                        Freight = 0,
                        PackingPointTotal = 0,
                        BoxUsages = new List<BoxUsageResult>()
                    };

                case FreightTypeEnum.依箱計費:
                    var totalPackingPoint = GetTotalPackingPoint(carts);
                    return CalculateBoxFreight(setting, totalPackingPoint, subtotal);

                case FreightTypeEnum.單筆計算:
                default:
                    return CalculateNormalFreight(setting, subtotal);
            }
        }
        private int GetTotalPackingPoint(List<Coker.Core.Models.ShoppingCart> carts)
        {
            return carts.Sum(sc =>
            {
                var point = sc.Prod_Stock?.PackingPoint ?? 0;
                return point * sc.Quantity;
            });
        }
        private int ApplyDiscountFreight(LogisticsSetting setting, decimal subtotal, int originFreight)
        {
            var lowCon = setting.Low_Con ?? 0;
            var disFreight = setting.Dis_Freight ?? 0;
            var discountType = setting.DiscountFreightType;

            if (lowCon <= 0 || subtotal < lowCon || discountType == null)
                return originFreight;

            switch (discountType.Value)
            {
                case DiscountFreightType.指定折抵後運費:
                    return Math.Max(0, disFreight);

                case DiscountFreightType.折抵固定運費金額:
                    return Math.Max(0, originFreight - Math.Max(0, disFreight));

                default:
                    return originFreight;
            }
        }
        private FreightCalcResult CalculateNormalFreight(LogisticsSetting setting, decimal subtotal)
        {
            var originFreight = (int)Math.Round(setting.Freight ?? 0m, MidpointRounding.AwayFromZero);
            var finalFreight = ApplyDiscountFreight(setting, subtotal, originFreight);

            return new FreightCalcResult
            {
                Freight = finalFreight,
                PackingPointTotal = 0,
                BoxUsages = new List<BoxUsageResult>()
            };
        }
        private FreightCalcResult CalculateBoxFreight(LogisticsSetting setting, int totalPackingPoint, decimal subtotal)
        {
            var fees = (setting.logisticsBoxFees ?? new List<LogisticsBoxFee>())
                .Where(x => x.logisticsBox != null && !x.logisticsBox.IsDeleted && x.Fee >= 0)
                .Select(x => new
                {
                    LogisticsBoxId = x.FK_LogisticsBoxId,
                    Name = x.logisticsBox!.Name ?? "",
                    CapacityPoint = x.logisticsBox.CapacityPoint,
                    Fee = x.Fee
                })
                .Where(x => x.CapacityPoint > 0)
                .OrderBy(x => x.CapacityPoint)
                .ThenBy(x => x.Fee)
                .ToList();

            if (!fees.Any() || totalPackingPoint <= 0)
            {
                return new FreightCalcResult
                {
                    Freight = 0,
                    PackingPointTotal = totalPackingPoint,
                    BoxUsages = new List<BoxUsageResult>()
                };
            }

            var bestUnitBox = fees
                .OrderBy(x => x.Fee / x.CapacityPoint)
                .First();

            int remaining = totalPackingPoint;
            decimal totalFreight = 0;
            var used = new List<BoxUsageResult>();

            if (remaining > bestUnitBox.CapacityPoint)
            {
                var count = remaining / bestUnitBox.CapacityPoint;
                if (count > 0)
                {
                    used.Add(new BoxUsageResult
                    {
                        LogisticsBoxId = bestUnitBox.LogisticsBoxId,
                        Name = bestUnitBox.Name,
                        CapacityPoint = bestUnitBox.CapacityPoint,
                        Fee = bestUnitBox.Fee,
                        Count = count
                    });

                    totalFreight += count * bestUnitBox.Fee;
                    remaining -= count * bestUnitBox.CapacityPoint;
                }
            }

            if (remaining > 0)
            {
                var fitBox = fees.FirstOrDefault(x => x.CapacityPoint >= remaining);

                if (fitBox == null)
                {
                    fitBox = fees.Last();
                    var extraCount = (int)Math.Ceiling((decimal)remaining / fitBox.CapacityPoint);

                    used.Add(new BoxUsageResult
                    {
                        LogisticsBoxId = fitBox.LogisticsBoxId,
                        Name = fitBox.Name,
                        CapacityPoint = fitBox.CapacityPoint,
                        Fee = fitBox.Fee,
                        Count = extraCount
                    });

                    totalFreight += extraCount * fitBox.Fee;
                }
                else
                {
                    used.Add(new BoxUsageResult
                    {
                        LogisticsBoxId = fitBox.LogisticsBoxId,
                        Name = fitBox.Name,
                        CapacityPoint = fitBox.CapacityPoint,
                        Fee = fitBox.Fee,
                        Count = 1
                    });

                    totalFreight += fitBox.Fee;
                }
            }

            var merged = used
                .GroupBy(x => x.LogisticsBoxId)
                .Select(g =>
                {
                    var first = g.First();
                    return new BoxUsageResult
                    {
                        LogisticsBoxId = first.LogisticsBoxId,
                        Name = first.Name,
                        CapacityPoint = first.CapacityPoint,
                        Fee = first.Fee,
                        Count = g.Sum(x => x.Count)
                    };
                })
                .ToList();

            var originFreight = (int)Math.Round(totalFreight, MidpointRounding.AwayFromZero);
            var finalFreight = ApplyDiscountFreight(setting, subtotal, originFreight);

            return new FreightCalcResult
            {
                Freight = finalFreight,
                PackingPointTotal = totalPackingPoint,
                BoxUsages = merged
            };
        }
        private List<Prod_Log> BuildLogSection(
            Order_Header header,
            DetailBuildResult? detailResult,
            Guid uuid)                 // 型別同樣依你實際情況調整
        {
            var logs = new List<Prod_Log>();

            if (detailResult == null) return logs;   // 暫存單不需要 log

            foreach (var sc in detailResult.ShoppingCarts)
            {
                var stock = detailResult.StockDict[sc.FK_PSid];

                logs.Add(new Prod_Log
                {
                    FK_Pid = stock.FK_Pid,
                    FK_UserId = header.CreatorUserId,
                    UUID = uuid,
                    Action = LogActionEnum.加入訂單
                });
            }

            return logs;
        }
        private async Task SaveOrderAsync(
            Order_Header header,
            DetailBuildResult? detailResult,
            List<Prod_Log> logs,
            DateTime now,
            long? userId,
            bool isTemp)
        {
            // 暫存單不用建立明細 / log
            if (isTemp || detailResult == null)
                return;

            var ods = new List<Order_Details>();
            var ohlo = await db.Order_Logistics.Where(e => e.FK_OhId == header.Id).FirstOrDefaultAsync();

            foreach (var sc in detailResult.ShoppingCarts)
            {
                // 你原本建立 Order_Details 的欄位搬過來這裡
                ods.Add(new Order_Details
                {
                    FK_OId = header.Id,
                    FK_SCId = sc.Id,
                    CreationTime = now,
                });

                // 如果庫存變成 0，要把商品狀態改成售完
                var stock = detailResult.StockDict[sc.FK_PSid];
                var prod = stock.Prod;
                if (stock.Stock == 0 && prod != null && prod.Status != ProdStatusEnum.售完 && !prod.NoStockManagement)
                {
                    prod.oStatus = prod.Status;
                    prod.Status = ProdStatusEnum.售完;
                }
            }

            db.Order_Details.AddRange(ods);
            db.Prod_Logs.AddRange(logs);

            // 這次 SaveChanges：
            // 會把 ShoppingCart / Prod_Stock / Prod / Order_Details / Prod_Log 一次寫入
            await db.SaveChangesAsync();
        }
        private async Task FillPaymentMessageAndSendMailAsync(
            OrderHeaderAddDto dto,
            long websiteId,
            Order_Header header,
            ResponseMessageDto output)
        {
            // 先查付款方式名稱
            var paymentType = await (
                from pt in db.PaymentTypes
                join ptv in db.PaymentTypesValues on pt.Id equals ptv.FK_PaymentTypesId
                join tp in db.ThirdParties on pt.FK_ThirdPartyId equals tp.Id
                where ptv.FK_WebsiteId == websiteId
                where pt.Id == header.Payment
                select tp.Title
            ).FirstOrDefaultAsync();

            var mailoutput = new ResponseMessageDto { Success = true };

            // 正式單才寄信
            if (!dto.IsTemp)
            {
                mailoutput = await SendMail(header.Id);
            }

            if (paymentType != null)
            {
                var createTime = header.CreationTime;
                switch (paymentType)
                {
                    default:
                        output.Message =
                            $"Default,{header.Id},{createTime:yyyy-MM-dd HH:mm}, {createTime.Year}年<span>{createTime.Month}月{createTime.Day + 1}日23點59分</span>";
                        break;
                    case "支付連":
                        output.Message = $"PCHomePay,{header.Id},{createTime:yyyy-MM-dd HH:mm}";
                        break;
                    case "LINE Pay":
                        output.Message = $"LinePay,{header.Id},{createTime:yyyy-MM-dd HH:mm}";
                        break;
                    case "綠界支付":
                        output.Message = $"ECPay,{header.Id},{createTime:yyyy-MM-dd HH:mm}";
                        break;
                }
            }

            if (!mailoutput.Success)
            {
                await WriteOrderMailFailureLogAsync("OrderCreatedMailFail", header.Id, mailoutput);
                // 不 rollback 訂單，但把錯誤訊息回給前端
                output.Error = mailoutput.Message;
            }
        }
        private async Task WriteOrderMailFailureLogAsync(string eventName, long orderId, ResponseMessageDto? mailResult, Exception? ex = null)
        {
            try
            {
                await loginUserData.SetLogs(
                    0,
                    configuration.GetValue<long>("WebConfig:SiteId"),
                    eventName,
                    JsonConvert.SerializeObject(new
                    {
                        OrderId = orderId,
                        Success = mailResult?.Success,
                        Message = mailResult?.Message,
                        Error = mailResult?.Error,
                        Exception = ex == null ? null : GetFullExceptionMessage(ex)
                    })
                );
            }
            catch
            {
                // 寄信失敗 log 不應影響訂單流程。
            }
        }
        public async Task<ResponseMessageDto> FrontUserUpdate(OrderHeaderAddDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            Guid UUID = await tokenAppService.GetUUID();

            try
            {
                var font_user = await db.FrontUsers.Where(e => e.UUID == UUID).FirstOrDefaultAsync();
                if (font_user != null)
                {
                    var userdata = mapper.Map<FrontEditUserDto>(dto);
                    userdata.Email = null;
                    response = await accountAppService.FrontUserEdit(userdata);
                }
                else throw new Exception("查無會員資料，無法儲存");
            }
            catch (Exception ex)
            {
                response.Error = "Error";
                response.Message = ex.Message;
            }
            return response;
        }
        private async Task<IQueryable<Order_Header>> GetFrontOwnedOrdersAsync()
        {
            var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
            var token = await tokenAppService.CheckToken(null);
            if (websiteId <= 0 || token == null || !token.Success)
                throw new Exception("查無訂單資訊");

            var orders = db.Order_Headers.AsNoTracking()
                .Where(e => e.FK_WebsiteId == websiteId && !e.IsDeleted);
            if (token.IsLogin)
            {
                var uuid = await tokenAppService.GetUUID();
                if (uuid == Guid.Empty) throw new Exception("查無訂單資訊");
                return orders.Where(e => e.FK_UUID == uuid);
            }

            if (!token.RefreshToken.HasValue || token.RefreshToken.Value == Guid.Empty)
                throw new Exception("查無訂單資訊");
            return orders.Where(e => e.Fk_Tid == token.RefreshToken.Value);
        }

        public async Task<OrderHeaderGetOneDto> GetHeaderOne(long id, bool checkFrontOwnership = false)
        {
            try
            {
                var WebsiteId = configuration.GetValue<long>("WebConfig:SiteId") != 0 ? configuration.GetValue<long>("WebConfig:SiteId") : await loginUserData.GetWebsiteId();
                var orders = checkFrontOwnership
                    ? await GetFrontOwnedOrdersAsync()
                    : db.Order_Headers.AsNoTracking();
                var result = await orders
                    .FirstOrDefaultAsync(e =>
                        e.Id == id &&
                        e.FK_WebsiteId == WebsiteId &&
                        !e.IsDeleted);

                if (result != null)
                {
                    var orderLogistics = await db.Order_Logistics
                        .AsNoTracking()
                        .Where(e => e.FK_OhId == result.Id && !e.IsDeleted)
                        .OrderByDescending(e => e.Id)
                        .FirstOrDefaultAsync();

                    string ship_text = "";
                    var isCvsShipping = false;
                    if (result.Shipping == 0)
                    {
                        ship_text = "郵寄掛號";
                    }
                    else
                    {
                        var ls = db.LogisticsSettings.Where(e => e.Id == result.Shipping).Select(e => e.LogisticsType).FirstOrDefault();
                        ship_text = ls.ToString().Replace("_", "/").Replace("Seven", "7-11");
                        isCvsShipping = IsCvsShippingType(ls);
                    }

                    var recipientAddress = result.RecipientAddress?.Replace(" ", "") ?? string.Empty;
                    if (!isCvsShipping &&
                        RecipientAddressContainsCvsStore(recipientAddress, orderLogistics) &&
                        string.Equals(result.Recipient?.Trim(), result.Orderer?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(result.RecipientCellPhone?.Trim(), result.OrdererCellPhone?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(result.OrdererAddress))
                    {
                        recipientAddress = result.OrdererAddress.Replace(" ", "");
                    }

                    var returnState = orderLogistics == null ? null : await ECPayLogisticsState.GetReturnAsync(db, WebsiteId, orderLogistics);
                    OrderHeaderGetOneDto output = new OrderHeaderGetOneDto()
                    {
                        Id = result.Id,
                        Orderer = result.Orderer,
                        OrdererTelePhone = result.OrdererTelePhone == null ? "-" : result.OrdererTelePhone,
                        OrdererCellPhone = result.OrdererCellPhone,
                        OrdererEmail = result.OrdererEmail,
                        Recipient = result.Recipient,
                        RecipientTelePhone = result.RecipientTelePhone == null ? "-" : result.RecipientTelePhone,
                        RecipientCellPhone = result.RecipientCellPhone,
                        RecipientAddress = recipientAddress,
                        RecipientEmail = result.RecipientEmail,
                        BookingNote = orderLogistics?.BookingNote,
                        ReturnBookingNote = returnState?.BookingNote,
                        ReturnLogisticsStatusStr = orderLogistics == null ? "" : ECPayLogisticsState.ReturnText(orderLogistics, returnState),
                        HasLogisticsReturn = !string.IsNullOrEmpty(orderLogistics?.RtnMerchantTradeNo) || !string.IsNullOrEmpty(orderLogistics?.RtnOrderNo),
                        CanQueryLogistics = !string.IsNullOrEmpty(orderLogistics?.MerchantTradeNo) || !string.IsNullOrEmpty(orderLogistics?.AllPayLogisticsID),
                        LogisticsStatusStr = ECPayLogisticsState.StatusText(orderLogistics?.LogisticsStatusCode),
                        CVSStoreID = isCvsShipping ? orderLogistics?.CVSStoreID : null,
                        CVSStoreName = isCvsShipping ? orderLogistics?.CVSStoreName : null,
                        CVSAddress = isCvsShipping ? orderLogistics?.CVSAddress : null,
                        InvoiceRecipient = result.InvoiceRecipient,
                        InvoiceTitle = result.InvoiceTitle,
                        InvoiceType = result.InvoiceType,
                        InvoiceTypeTitle = result.InvoiceType.ToString(),
                        Carrier = result.Carrier,
                        UniformId = result.UniformId,
                        InvoiceAddress = result.InvoiceAddress,
                        Payment = result.Payment.ToString(),
                        PaymentCode = result.Payment,
                        Shipping = ship_text,
                        State = result.State,
                        CompletedDate = result.CompletedDate,
                        StateStr = ((OrderStatusEnum)result.State).ToString(),
                        Remark = (result.Remark == "" || result.Remark == null) ? "無" : result.Remark,
                        SystemMemo = (result.SystemMemo == "" || result.SystemMemo == null) ? "無" : result.SystemMemo,
                        Subtotal = result.Subtotal,
                        Total = result.Subtotal + result.Freight,
                        Discount = result.Discount,
                        DiscountBreakdown = DeserializeDiscountBreakdown(result.DiscountBreakdownJson),
                        Bonus = result.Bonus,
                        GetBonus = result.GetBonus,
                        CouponId = result.CouponId,
                        Freight = result.Freight,
                        Service_Charge = result.Service_Charge,
                        CreationTime = result.CreationTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        TransactionId = result.TransactionId,
                        RefundTransactionId = result.refundTransactionId,
                        Memo = result.Memo ?? "",
                        TrackingNumber = ECPayLogisticsState.TrackingNumber(orderLogistics, result.TrackingNumber),
                    };
                    if (output.Payment != "")
                    {
                        var payments = await (from pt in db.PaymentTypes
                                              join ptv in db.PaymentTypesValues on pt.Id equals ptv.FK_PaymentTypesId
                                              where ptv.FK_WebsiteId == WebsiteId
                                              select pt).ToListAsync();

                        if (payments.FirstOrDefault(e => e.Id == long.Parse(output.Payment)) != null)
                        {
                            var payment = payments.FirstOrDefault(e => e.Id == long.Parse(output.Payment));
                            if (payment.Code.ToLower().StartsWith("pchome"))
                            {
                                output.Payment = "支付連-" + payment.Title?.ToString() ?? "";
                            }
                            else if (payment.Code.ToLower().StartsWith("ecpay"))
                            {
                                output.Payment = "綠界支付-" + payment.Title?.ToString() ?? "";
                            }
                            else
                            {
                                output.Payment = payment.Title?.ToString() ?? "";
                            }
                            output.ThirdParties = payment.FK_ThirdPartyId;

                            output.CanRefund = payment.CanRefund || IsECPayApplePayPayment(payment);

                            List<long> neediconpayment = new List<long> { 2, 7, 8, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20 };
                            if (neediconpayment.Contains(output.PaymentCode)) output.PaymentIcon = $"/images/paymenticon/{payment.Icons}";
                            else output.PaymentIcon = "";
                        }
                    }

                    return output;
                }
                else throw new Exception("查無訂單資料");
            }
            catch (Exception e)
            {

            }

            return null;
        }
        // 改寫部分 後續會將舊程式碼移除
        private async Task<List<OrderHeaderDisplayDto>> GetHeaderDisplay(List<long> ohids, bool check)
        {
            List<OrderHeaderDisplayDto> output = new List<OrderHeaderDisplayDto>();
            try
            {
                var WebsiteId = configuration.GetValue<long>("WebConfig:SiteId") != 0 ? configuration.GetValue<long>("WebConfig:SiteId") : await loginUserData.GetWebsiteId();
                var priceFormat = await GetPriceFormatAsync(WebsiteId);
                List<Order_Header> order_headers = new List<Order_Header>();
                if (check)
                {
                    var checktoken = await tokenAppService.CheckToken(null);
                    if (checktoken != null)
                    {
                        var timeago = DateTime.Now.AddHours(-1);
                        if (checktoken.IsLogin)
                        {
                            Guid UUID = await tokenAppService.GetUUID();
                            order_headers = await db.Order_Headers
                                .Where(e =>
                                    ohids.Contains(e.Id) &&
                                    e.FK_UUID == UUID &&
                                    e.FK_WebsiteId == WebsiteId &&
                                    (e.CreationTime > timeago || e.RepayDate > timeago))
                                .ToListAsync();
                        }
                        else order_headers = await db.Order_Headers
                            .Where(e =>
                                ohids.Contains(e.Id) &&
                                e.Fk_Tid == checktoken.RefreshToken &&
                                e.FK_WebsiteId == WebsiteId &&
                                (e.CreationTime > timeago || e.RepayDate > timeago))
                            .ToListAsync();
                    }
                    else throw new Exception("查無Token資料");
                }
                else order_headers = await db.Order_Headers.Where(e => ohids.Contains(e.Id)).ToListAsync();

                foreach (var order_header in order_headers)
                {
                    var temp_output = mapper.Map<OrderHeaderDisplayDto>(order_header);
                    var userdata = await db.FrontUsers.Where(e => e.UUID == order_header.FK_UUID).FirstOrDefaultAsync();

                    if (userdata != null)
                    {
                        temp_output.OrdererId = userdata.Id;
                    }

                    temp_output.Subtotal = order_header.Subtotal.ToString(priceFormat);
                    temp_output.Discount = (order_header.Discount ?? 0).ToString(priceFormat);
                    temp_output.DiscountBreakdown = DeserializeDiscountBreakdown(order_header.DiscountBreakdownJson);
                    temp_output.Bonus = (order_header.Bonus ?? 0).ToString("#,##0");
                    temp_output.GetBonus = (order_header.GetBonus ?? 0).ToString("#,##0");
                    temp_output.CouponId = order_header.CouponId?.ToString() ?? "";
                    temp_output.Freight = order_header.Freight.ToString(priceFormat);
                    temp_output.Total = (order_header.Subtotal + order_header.Freight).ToString(priceFormat);
                    temp_output.StateStr = ((OrderStatusEnum)temp_output.State).ToString();
                    temp_output.InvoiceTypeTitle = order_header.InvoiceType.ToString();
                    temp_output.PersonalInvoiceTypeTitle = order_header.PersonalInvoiceType?.ToString();
                    temp_output.Carrier = order_header.Carrier;

                    foreach (var property in temp_output.GetType().GetProperties())
                    {
                        var value = property.GetValue(temp_output)?.ToString();
                        if (value != null)
                        {
                            if (property.Name.EndsWith("Sex"))
                            {
                                if (!Enum.TryParse<SexEnum>(value, out var sex))
                                    continue;

                                switch (sex)
                                {
                                    case SexEnum.男:
                                        property.SetValue(temp_output, "先生");
                                        break;

                                    case SexEnum.女:
                                        property.SetValue(temp_output, "小姐");
                                        break;

                                    case SexEnum.其他:
                                        property.SetValue(temp_output, "小姐/先生");
                                        break;
                                }
                            }
                            else if (property.Name.EndsWith("Address")) property.SetValue(temp_output, value.Replace(" ", ""));
                        }
                    }

                    var shipping = await db.LogisticsSettings.Where(e => e.FK_WebsiteId == WebsiteId && e.Id == order_header.Shipping).FirstOrDefaultAsync();
                    var shipping_str1 = shipping?.Title ?? "";
                    var shipping_str3 = (shipping?.LogisticsType ?? ShippingTypeEnum.郵寄掛號).ToString().Replace("_", "/");
                    temp_output.Shipping = shipping_str1 != "" ? shipping_str3 != "" ? $"{shipping_str1} {shipping_str3}" : $"{shipping_str1}" : "";

                    var isCvsShipping = shipping != null && IsCvsShippingType(shipping.LogisticsType);
                    var logistics = await db.Order_Logistics.Where(e => e.FK_OhId == order_header.Id).FirstOrDefaultAsync();

                    if (logistics != null)
                    {
                        if (order_header.CreationTime >= DateTime.Now.AddDays(-14))
                        {
                            if (await CheckThirdPartyDataExits()) temp_output.CVSStoreID = logistics.CVSStoreID;
                        }
                        temp_output.AllPayLogisticsID = logistics.AllPayLogisticsID;
                        temp_output.BookingNote = logistics.BookingNote;
                        temp_output.CVSAddress = logistics.CVSAddress;
                        temp_output.CVSOutSide = logistics.CVSOutSide;
                        temp_output.CVSStoreName = logistics.CVSStoreName;
                        temp_output.CVSTelephone = logistics.CVSTelephone;
                        if (logistics.LogisticsType == "CVS" && !string.IsNullOrEmpty(logistics.CVSStoreName))
                        {
                            var cvsDetail = !string.IsNullOrEmpty(logistics.CVSAddress)
                                ? logistics.CVSAddress
                                : !string.IsNullOrEmpty(logistics.CVSStoreID)
                                    ? $"門市代號：{logistics.CVSStoreID}"
                                    : string.Empty;
                            temp_output.Shipping += string.IsNullOrEmpty(cvsDetail)
                                ? $"　{logistics.CVSStoreName}"
                                : $"　{logistics.CVSStoreName}({cvsDetail})";
                        }

                        temp_output.TrackingNumber = ECPayLogisticsState.TrackingNumber(logistics, temp_output.TrackingNumber);
                        temp_output.CanQueryLogistics = !string.IsNullOrEmpty(logistics.MerchantTradeNo) || !string.IsNullOrEmpty(logistics.AllPayLogisticsID);
                        temp_output.LogisticsStatusStr = ECPayLogisticsState.StatusText(logistics.LogisticsStatusCode);
                        temp_output.LogisticsStatus = temp_output.LogisticsStatusStr;
                        temp_output.HasLogisticsReturn = !string.IsNullOrEmpty(logistics.RtnMerchantTradeNo) || !string.IsNullOrEmpty(logistics.RtnOrderNo);
                        var returnState = await ECPayLogisticsState.GetReturnAsync(db, WebsiteId, logistics);
                        temp_output.ReturnBookingNote = returnState?.BookingNote;
                        temp_output.ReturnLogisticsStatusStr = ECPayLogisticsState.ReturnText(logistics, returnState);
                        if (!string.IsNullOrEmpty(logistics.RtnOrderNo))
                            temp_output.ReturnLogisticsStatusStr = $"退貨編號：{logistics.RtnOrderNo}；{temp_output.ReturnLogisticsStatusStr}";

                    }

                    if (!isCvsShipping)
                    {
                        temp_output.CVSStoreID = null;
                        temp_output.CVSAddress = null;
                        temp_output.CVSOutSide = null;
                        temp_output.CVSStoreName = null;
                        temp_output.CVSTelephone = null;
                        temp_output.Shipping = shipping_str1 != "" ? shipping_str3 != "" ? $"{shipping_str1} {shipping_str3}" : $"{shipping_str1}" : "";
                    }

                    temp_output.LogisticsType = ((int)shipping?.LogisticsType);
                    temp_output.LogisticsTypeStr = "CVS";

                    switch (shipping?.LogisticsType)
                    {
                        case ShippingTypeEnum.綠界_大宗寄倉_全家:
                        case ShippingTypeEnum.綠界_大宗寄倉_711超商:
                        case ShippingTypeEnum.綠界_大宗寄倉_711冷凍店取:
                        case ShippingTypeEnum.綠界_大宗寄倉_萊爾富:
                            temp_output.LogisticsSubTypeStr = "B2C";
                            break;
                        case ShippingTypeEnum.綠界_門市寄取_711超商:
                            temp_output.LogisticsSubTypeStr = "C2C711";
                            break;
                        case ShippingTypeEnum.綠界_門市寄取_全家:
                            temp_output.LogisticsSubTypeStr = "C2CFAMI";
                            break;
                        case ShippingTypeEnum.綠界_門市寄取_萊爾富:
                            temp_output.LogisticsSubTypeStr = "C2CHILIFE";
                            break;
                        case ShippingTypeEnum.綠界_門市寄取_OK超商:
                            temp_output.LogisticsTypeStr = "CVS";
                            temp_output.LogisticsSubTypeStr = "C2COKMART";
                            break;
                        case ShippingTypeEnum.綠界_中華郵政:
                        case ShippingTypeEnum.綠界_黑貓_常溫:
                        case ShippingTypeEnum.綠界_黑貓_冷藏:
                        case ShippingTypeEnum.綠界_黑貓_冷凍:
                            temp_output.LogisticsTypeStr = "HOME";
                            temp_output.LogisticsSubTypeStr = "HOME";
                            break;
                    }

                    var payment = await (from pt in db.PaymentTypes
                                         join ptv in db.PaymentTypesValues on pt.Id equals ptv.FK_PaymentTypesId
                                         where ptv.FK_WebsiteId == WebsiteId
                                         where pt.Id == order_header.Payment
                                         select pt).FirstOrDefaultAsync();

                    if (payment.Code.ToLower().StartsWith("pchome")) temp_output.Payment = "支付連-" + payment.Title?.ToString() ?? "";
                    else temp_output.Payment = payment.Title?.ToString() ?? "";

                    temp_output.CanRefund = payment.CanRefund || IsECPayApplePayPayment(payment);
                    temp_output.ThirdParties = payment.FK_ThirdPartyId;
                    temp_output.PaymentPendingMessage = ECPayPendingPaymentPolicy.GetPendingMessage(payment.Code);

                    temp_output.CreationTime = order_header.CreationTime.ToString("yyyy-MM-dd HH:mm");
                    output.Add(temp_output);
                }
            }
            catch (Exception ex)
            {
            }
            return output;
        }
        public async Task<List<OrderDetailsGetAllDto>> GetOrderDetails(long id)
        {
            var details = await GetOrderDetailSnapshotDisplayAsync(id);

            return details.Select(detail => new OrderDetailsGetAllDto
            {
                PId = detail.ProdId,
                PSId = detail.ProdStockId,
                Title = detail.Title,
                Description = detail.Describe,
                ImagePath = detail.ImagePath,
                S1Title = detail.S1Title,
                S2Title = detail.S2Title,
                Price = detail.Price,
                BonusPrice = detail.Bonus,
                SCPrice = detail.Price,
                Quantity = detail.Quantity,
                Subtotal = detail.Subtotal,
                IsAdditional = detail.IsAdditional,
                FK_MarketingRewardItemId = detail.FK_MarketingRewardItemId,
                AdditionalParentShoppingCartId = detail.AdditionalParentShoppingCartId,
                AdditionalParentLabel = detail.AdditionalParentLabel
            }).ToList();
        }
        // 改寫部分 後續會將舊程式碼移除
        private async Task<List<OrderDetailDisplayDto>> GetDetailsDisplay(long ohid)
        {
            try
            {
                return await GetOrderDetailSnapshotDisplayAsync(ohid);
            }
            catch (Exception ex)
            {
                return new List<OrderDetailDisplayDto>();
            }
        }
        // 改寫部分 後續會將舊程式碼移除
        public async Task<List<OrderDisplayDto>> GetOrderDisplay(List<long> ohids, bool check)
        {
            List<OrderDisplayDto> output = new List<OrderDisplayDto>();

            try
            {
                var order_headers = await GetHeaderDisplay(ohids, check);
                var priceFormat = await GetPriceFormatAsync(
                    configuration.GetValue<long>("WebConfig:SiteId") != 0
                        ? configuration.GetValue<long>("WebConfig:SiteId")
                        : await loginUserData.GetWebsiteId());

                if (order_headers.Any())
                {
                    foreach (var order_header in order_headers)
                    {
                        var details = await GetDetailsDisplay(order_header.Id);

                        var productSubtotal = details.Sum(x => x.Subtotal);
                        var productBonus = details.Sum(x => x.SubtotalBonus);

                        var totalBonus = 0;
                        if (!string.IsNullOrWhiteSpace(order_header.Bonus))
                        {
                            int.TryParse(order_header.Bonus.Replace(",", ""), out totalBonus);
                        }

                        var redeemBonus = Math.Max(0, totalBonus - productBonus);

                        order_header.ProductSubtotal = productSubtotal.ToString(priceFormat);
                        order_header.ProductBonus = productBonus.ToString("#,##0");
                        order_header.RedeemBonus = redeemBonus.ToString("#,##0");

                        var temp_output = new OrderDisplayDto
                        {
                            OrderHeader = order_header,
                            OrderDetails = details
                        };

                        output.Add(temp_output);
                    }
                }
                else
                {
                    throw new Exception("查無訂單資訊");
                }
            }
            catch (Exception ex)
            {
            }

            return output;
        }
        public async Task<OrderDisplayDto> CheckOrder(long ohid)
        {
            OrderDisplayDto output = new OrderDisplayDto();
            var WebsiteId = configuration.GetValue<long>("WebConfig:SiteId");
            var priceFormat = await GetPriceFormatAsync(WebsiteId);

            try
            {
                // Verify ownership before exposing order state or building contact details.
                var orders = await GetFrontOwnedOrdersAsync();
                var order = await orders
                    .FirstOrDefaultAsync(e => e.Id == ohid && !e.IsTemp);

                if (order == null)
                    throw new Exception("查無訂單資訊");

                var payment = await db.PaymentTypes
                    .FirstOrDefaultAsync(e => e.Id == order.Payment);

                if (!CanRepay(order, payment, DateTime.Now))
                    throw new Exception($"訂單狀態為{order.State}，不可重新付款");

                var ohdata = await GetHeaderDisplay(new List<long> { ohid }, false);

                if (!ohdata.Any())
                    throw new Exception("查無訂單資訊");

                output.OrderHeader = ohdata[0];

                var scids = await db.Order_Details
                    .Where(e => e.FK_OId == ohid)
                    .Select(e => e.FK_SCId)
                    .ToListAsync();

                if (!scids.Any())
                    throw new Exception("查無詳細訂單資訊");

                var change_details = await shoppingCartAppService.CheckStockPrice(scids);

                if (!change_details.Any())
                    throw new Exception("查無詳細訂單資訊");

                var oldsubtotal = decimal.Parse(ohdata[0].Subtotal.Replace(",", ""));
                ohdata[0].OldSubtotal = oldsubtotal;

                var subtotal = oldsubtotal;
                var dis_details = new List<OrderDetailDisplayDto>();

                foreach (var change_detail in change_details)
                {
                    OrderDetailDisplayDto temp_detail = mapper.Map<OrderDetailDisplayDto>(change_detail);

                    var tag = await (
                        from tags in db.Tags
                        join ta in db.Tag_Associates on tags.Id equals ta.FK_TId
                        where tags.FK_WebsiteId == WebsiteId
                        where tags.Title == "售完"
                        where ta.FK_AId == temp_detail.ProdId
                        where ta.Type == TagAssociateTypeEnum.商品
                        select tags
                    ).FirstOrDefaultAsync();

                    if (tag != null)
                    {
                        temp_detail.Describe = "商品已下架";

                        var price = temp_detail.Price;
                        var quantity = temp_detail.Quantity;

                        subtotal -= price * quantity;
                        ohdata[0].Subtotal = subtotal.ToString(priceFormat);

                        dis_details.Add(temp_detail);
                        continue;
                    }

                    var change = false;
                    var old_price = temp_detail.Price;
                    var old_quantity = temp_detail.Quantity;
                    var new_price = old_price;
                    var new_quantity = old_quantity;

                    var stock = await db.Prod_Stocks
                        .Include(e => e.Prod)
                        .FirstOrDefaultAsync(e => e.Id == temp_detail.ProdStockId);

                    if (stock == null)
                        throw new Exception("查無商品庫存資訊");

                    if (stock.Stock == 0 && stock.Prod?.NoStockManagement != true)
                    {
                        temp_detail.OldQuantity = temp_detail.Quantity;
                        temp_detail.Quantity = 0;
                        new_quantity = 0;
                        temp_detail.Describe = "商品規格庫存為0";
                        change = true;
                    }
                    else if (stock.Stock < temp_detail.Quantity && stock.Prod?.NoStockManagement != true)
                    {
                        temp_detail.OldQuantity = temp_detail.Quantity;
                        temp_detail.Quantity = stock.Stock ?? 0;
                        new_quantity = stock.Stock ?? 0;
                        temp_detail.Describe = "商品規格庫存不足";
                        change = true;
                    }

                    if (temp_detail.OldPrice > 0 && temp_detail.OldPrice != temp_detail.Price)
                    {
                        old_price = temp_detail.OldPrice;
                        new_price = temp_detail.Price;
                        temp_detail.Describe = "商品規格價格更動";
                        change = true;
                    }

                    if (change)
                    {
                        subtotal += (new_price * new_quantity) - (old_price * old_quantity);
                        ohdata[0].Subtotal = subtotal.ToString(priceFormat);
                        dis_details.Add(temp_detail);
                    }
                }

                if (dis_details.Any())
                {
                    output.OrderDetails = dis_details;
                    output.Message = "Change";
                }
                else
                {
                    output.Message = "NoChange";
                }

                output.Success = true;
            }
            catch (Exception ex)
            {
                output.Error = "Error";
                output.Message = ex.Message;
            }

            return output;
        }
        public async Task<ResponseMessageDto> OrderRepay(OrderRepaySetDto dto)
        {
            var response = new ResponseMessageDto();

            try
            {
                if (dto == null || dto.ohid <= 0)
                    throw new Exception("訂單編號錯誤");

                var uuid = await tokenAppService.GetUUID();
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");

                var order = await db.Order_Headers
                    .FirstOrDefaultAsync(e =>
                        e.Id == dto.ohid &&
                        e.FK_UUID == uuid &&
                        e.FK_WebsiteId == websiteId &&
                        !e.IsTemp &&
                        !e.IsDeleted);

                if (order == null)
                    throw new Exception("查無訂單資訊");

                var payment = await db.PaymentTypes
                    .FirstOrDefaultAsync(e => e.Id == order.Payment && !e.IsDeleted);

                if (payment == null)
                    throw new Exception("查無訂單付款方式");

                if (!CanRepay(order, payment, DateTime.Now))
                    throw new Exception($"訂單狀態為{order.State}，目前不可重新付款");

                response.Success = true;
                response.Message = "OK";
            }
            catch (Exception ex)
            {
                response.Success = false;
                response.Error = "Error";
                response.Message = ex.Message;
            }

            return response;
        }
        public async Task<ResponseMessageDto> Reorder(long ohid)
        {
            ResponseMessageDto output = new ResponseMessageDto();

            try
            {
                var uuid = await tokenAppService.GetUUID();
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
                var oldscids = await (from sc in db.ShoppingCarts
                                      join od in db.Order_Details on sc.Id equals od.FK_SCId
                                      join oh in db.Order_Headers on od.FK_OId equals oh.Id
                                      where oh.Id == ohid &&
                                            oh.FK_UUID == uuid &&
                                            oh.FK_WebsiteId == websiteId &&
                                            !oh.IsTemp &&
                                            !oh.IsDeleted
                                      select sc.Id).ToListAsync();
                if (oldscids.Any())
                {
                    output = await shoppingCartAppService.Reorder(oldscids);
                    if (output.Success) output.Message = ohid.ToString();
                }
                else throw new Exception("查無舊訂單資訊");
            }
            catch (Exception ex)
            {
                output.Error = "Error";
                output.Message = ex.Message;
            }
            return output;
        }
        public async Task<ResponseMessageDto> ReorderDisplay(long ohid)
        {
            var output = new ResponseMessageDto();

            try
            {
                var orderHeaders = await GetHeaderDisplay(new List<long> { ohid }, true);
                if (!orderHeaders.Any())
                    throw new Exception("查無訂單資訊");

                var oldOrderDetails = await GetDetailsDisplay(ohid);
                if (!oldOrderDetails.Any())
                    throw new Exception("查無舊訂單資訊");

                var newOrderDetails = await shoppingCartAppService.GetAll();
                if (!newOrderDetails.Any())
                    throw new Exception("查無再次下訂資訊");

                bool MatchesReorderIdentity(
                    OrderDetailDisplayDto oldItem,
                    ShoppingCartDisplayDto newItem)
                {
                    if (oldItem.ProdStockId != newItem.PSId ||
                        oldItem.IsAdditional != newItem.IsAdditional)
                        return false;

                    if (!oldItem.IsAdditional)
                        return true;

                    // 同一規格可能同時出現於不同加價購活動，有獎勵品項 ID 時必須精準配對。
                    return !oldItem.FK_MarketingRewardItemId.HasValue ||
                        !newItem.FK_MarketingRewardItemId.HasValue ||
                        oldItem.FK_MarketingRewardItemId == newItem.FK_MarketingRewardItemId;
                }

                var result = new List<ShoppingCartDisplayDto>();
                var matchedOldCartIds = new HashSet<long>();

                foreach (var item in newOrderDetails)
                {
                    var candidates = oldOrderDetails
                        .Where(x => !matchedOldCartIds.Contains(x.SCId) && MatchesReorderIdentity(x, item))
                        .ToList();
                    var oldItem = candidates.FirstOrDefault(x => x.ProdPriceId == (item.PPId ?? 0))
                        ?? candidates.FirstOrDefault();

                    // 購物車可能原本已有其他商品，只顯示此次再買一次涉及的品項。
                    if (oldItem == null)
                        continue;

                    matchedOldCartIds.Add(oldItem.SCId);

                    item.OldPrice = oldItem.Price;
                    item.OldBonus = oldItem.Bonus;
                    item.OldQuantity = oldItem.Quantity;

                    result.Add(item);
                }

                output.Success = true;
                output.Object = result;
            }
            catch (Exception ex)
            {
                output.Success = false;
                output.Error = "Error";
                output.Message = ex.Message;
                output.Object = null;
            }

            return output;
        }
        public async Task<OrderDataGetAllDto> GetHistoryOrder(int page)
        {
            var response = new OrderDataGetAllDto();
            var output = new List<OrderDataGetDto>();

            Guid UUID = await tokenAppService.GetUUID();
            var WebsiteId = configuration.GetValue<long>("WebConfig:SiteId");

            try
            {
                if (UUID != Guid.Empty)
                {
                    var order_headers = await db.Order_Headers
                        .Where(e =>
                            e.FK_UUID == UUID &&
                            e.FK_WebsiteId == WebsiteId &&
                            !e.IsTemp &&
                            !e.IsDeleted)
                        .OrderByDescending(e => e.CreationTime).ToListAsync();

                    response.Page_Total = (int)Math.Ceiling(order_headers.Count / 8.0);
                    order_headers = order_headers.Skip((page - 1) * 8).Take(8).ToList();

                    var paymentList = await db.PaymentTypes.ToListAsync();

                    foreach (var order_header in order_headers)
                    {
                        // 判斷訂單在Member可執行的動作 取消訂單/重新付款
                        var temp_OrderHeader = await GetHeaderOne(order_header.Id);
                        var now = DateTime.Now;
                        var payment = paymentList.FirstOrDefault(p => p.Id == order_header.Payment);
                        var repayInfo = GetRepayInfo(order_header, payment, now);

                        temp_OrderHeader.RepayAvailableAt = repayInfo.AvailableAt;
                        temp_OrderHeader.RepayRemainingSeconds = repayInfo.RemainingSeconds;
                        temp_OrderHeader.RepayWaitingMessage = repayInfo.WaitingMessage;
                        temp_OrderHeader.Action = ResolveMemberAction(order_header, payment, now);

                        // 倒數結束當下的動作由後端先算好，前端倒數到 0 時直接套用，不必重新整理頁面。
                        temp_OrderHeader.ActionAfterWait =
                            repayInfo.RemainingSeconds > 0 && repayInfo.AvailableAt.HasValue
                                ? ResolveMemberAction(order_header, payment, repayInfo.AvailableAt.Value)
                                : "";

                        var snapshotDetails = await GetDetailsDisplay(order_header.Id);
                        var temp_OrderDetails = mapper.Map<List<ShoppingCartDisplayDto>>(snapshotDetails);
                        output.Add(new OrderDataGetDto()
                        {
                            OrderHeader = temp_OrderHeader,
                            OrderDetails = temp_OrderDetails
                        });
                    }
                }
                response.OrderData = output;
                response.Success = true;

                await CheckECPayExpiredOrders(true);
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }
            return response;
        }

        /// <summary>
        /// 判斷會員訂單在指定時間點可執行的動作：Repay／Cancel／RepayCancel／空字串。
        /// </summary>
        private static string ResolveMemberAction(Order_Header order, PaymentType? payment, DateTime at)
        {
            // 按照重新付款、完成訂單、創建訂單的順序判斷24小時內
            var past24Hours = at.AddHours(-24);
            var isInTime =
                (order.RepayDate != null && order.RepayDate >= past24Hours) ||
                (order.CompletedDate != null && order.CompletedDate >= past24Hours) ||
                order.CreationTime >= past24Hours;

            var canRefund = payment?.CanRefund == true || IsECPayApplePayPayment(payment);
            var canRepay = GetRepayInfo(order, payment, at).CanRepay;
            var canCancel =
                isInTime &&
                !ECPayPendingPaymentPolicy.IsResultPending(order, payment, at) &&
                (
                    order.State == OrderStatusEnum.待確認 ||
                    order.State == OrderStatusEnum.待付款 ||
                    (order.State == OrderStatusEnum.已付款 && canRefund)
                );

            if (canRepay && canCancel) return "RepayCancel";
            if (canRepay) return "Repay";
            if (canCancel) return "Cancel";
            return "";
        }

        private static RepayInfoDto GetRepayInfo(Order_Header order, PaymentType? payment, DateTime now)
        {
            var result = new RepayInfoDto
            {
                CanRepay = false,
                AvailableAt = null,
                RemainingSeconds = 0,
                WaitingMessage = ""
            };

            // 綠界結果未出前不可換交易編號，否則後續通知會對不上訂單。
            if (ECPayPendingPaymentPolicy.IsResultPending(order, payment, now))
            {
                var countdownAt = ECPayPendingPaymentPolicy.GetCountdownAvailableAt(order, payment);
                if (countdownAt.HasValue)
                {
                    var waitSeconds = (int)Math.Ceiling((countdownAt.Value - now).TotalSeconds);
                    result.AvailableAt = countdownAt;
                    result.RemainingSeconds = Math.Max(0, waitSeconds);
                    result.WaitingMessage = $"約 {Math.Ceiling(waitSeconds / 60m)} 分鐘後可重新付款";
                }

                return result;
            }

            // 明確付款失敗，一律允許重新付款
            if (order.State == OrderStatusEnum.付款失敗)
            {
                result.CanRepay = true;
                return result;
            }

            // 第三方付款首次導轉未完成時可能仍停在待確認，
            // 待確認與待付款都是尚未收款、可於等待時間後補刷的狀態。
            if (order.State != OrderStatusEnum.待確認 &&
                order.State != OrderStatusEnum.待付款)
                return result;

            if (payment?.RepayAfterMinutes == null || payment.RepayAfterMinutes <= 0)
                return result;

            var baseTime = order.RepayDate ?? order.CreationTime;
            var availableAt = baseTime.AddMinutes(payment.RepayAfterMinutes.Value);

            result.AvailableAt = availableAt;

            if (now >= availableAt)
            {
                result.CanRepay = true;
                result.RemainingSeconds = 0;
                return result;
            }

            var remainingSeconds = (int)Math.Ceiling((availableAt - now).TotalSeconds);

            result.CanRepay = false;
            result.RemainingSeconds = Math.Max(0, remainingSeconds);
            result.WaitingMessage = $"約 {Math.Ceiling(remainingSeconds / 60m)} 分鐘後可重新付款";

            return result;
        }

        private class RepayInfoDto
        {
            public bool CanRepay { get; set; }
            public DateTime? AvailableAt { get; set; }
            public int RemainingSeconds { get; set; }
            public string WaitingMessage { get; set; } = "";
        }
        private static bool CanRepay(Order_Header order, PaymentType? payment, DateTime now)
        {
            if (ECPayPendingPaymentPolicy.IsResultPending(order, payment, now))
                return false;

            // 明確付款失敗，一律允許重新付款
            if (order.State == OrderStatusEnum.付款失敗)
                return true;

            // 首次第三方付款導轉未完成時，訂單可能停在待確認。
            if (order.State != OrderStatusEnum.待確認 &&
                order.State != OrderStatusEnum.待付款)
                return false;

            // 付款方式沒有設定 RepayAfterMinutes，就不允許待付款逾時補刷
            if (payment?.RepayAfterMinutes == null || payment.RepayAfterMinutes <= 0)
                return false;

            // 如果曾經重新付款過，應該從最近一次重新付款時間開始算
            var baseTime = order.RepayDate ?? order.CreationTime;

            return now >= baseTime.AddMinutes(payment.RepayAfterMinutes.Value);
        }
        // 沒有規格圖的明細改用商品預設圖片（後台指定 → 第一張商品圖 → 第一張規格圖）；
        // 商品已刪除等取不到時，沿用舊規則：第一張商品圖
        private async Task FillProductCoverImagePathAsync(long ohid, long websiteId, List<OrderDetailDisplayDto> details)
        {
            var prodIds = details
                .Where(x => string.IsNullOrWhiteSpace(x.ImagePath) && x.ProdId > 0)
                .Select(x => x.ProdId)
                .Distinct()
                .ToList();
            if (prodIds.Count == 0) return;

            var orderWebsiteId = websiteId != 0
                ? websiteId
                : await db.Order_Headers
                    .Where(x => x.Id == ohid)
                    .Select(x => x.FK_WebsiteId)
                    .FirstOrDefaultAsync();

            var uploadIdByProd = await fileUploadAppService.GetProductDisplayUploadIdMapAsync(prodIds, orderWebsiteId);
            var uploadIds = uploadIdByProd.Values.Distinct().ToList();
            var pathByUploadId = uploadIds.Count == 0
                ? new Dictionary<long, string?>()
                : await db.FileUploads
                    .Where(x => uploadIds.Contains(x.Id))
                    .ToDictionaryAsync(x => x.Id, x => x.DownloadFileName);

            var legacyProdIds = prodIds.Where(id => !uploadIdByProd.ContainsKey(id)).ToList();
            var legacyPathByProd = new Dictionary<long, string?>();
            if (legacyProdIds.Count > 0)
            {
                var legacyRows = await (
                    from f in db.FileBinds
                    join fu in db.FileUploads on f.FK_FileUploadId equals fu.Id
                    where legacyProdIds.Contains(f.Sid)
                          && f.type == (int)FileBindTypeEnum.產品
                          && (websiteId == 0 || fu.FK_WebsiteId == websiteId)
                          && fu.ContentType.StartsWith("image")
                    select new { f.Sid, f.SerNo, f.CreationTime, fu.DownloadFileName }
                ).ToListAsync();
                legacyPathByProd = legacyRows
                    .GroupBy(x => x.Sid)
                    .ToDictionary(
                        g => g.Key,
                        g => g.OrderBy(x => x.SerNo).ThenBy(x => x.CreationTime).First().DownloadFileName);
            }

            foreach (var item in details.Where(x => string.IsNullOrWhiteSpace(x.ImagePath) && x.ProdId > 0))
            {
                if (uploadIdByProd.TryGetValue(item.ProdId, out var uploadId) &&
                    pathByUploadId.TryGetValue(uploadId, out var coverPath) &&
                    !string.IsNullOrWhiteSpace(coverPath))
                {
                    item.ImagePath = coverPath;
                }
                else if (legacyPathByProd.TryGetValue(item.ProdId, out var legacyPath) &&
                    !string.IsNullOrWhiteSpace(legacyPath))
                {
                    item.ImagePath = legacyPath;
                }
            }
        }

        private async Task<List<OrderDetailDisplayDto>> GetOrderDetailSnapshotDisplayAsync(long ohid)
        {
            var orgName = await loginUserData.GetWebsiteOrgName();
            var websiteId = configuration.GetValue<long>("WebConfig:SiteId");

            var layoutSetting = await storeSetAppService.getValues(new Shared.Dto.StoreSet.StoreSetGetValueInput
            {
                key = "ProductPageLayout",
                SiteId = websiteId
            });
            var isLayout2 = layoutSetting?.detailItem?.value?.FirstOrDefault() == "Layout_2";

            var details = await (
                from od in db.Order_Details
                join sc in db.ShoppingCarts on od.FK_SCId equals sc.Id
                where od.FK_OId == ohid
                      && !od.IsDeleted
                      && sc.Quantity > 0
                      && sc.IsOrder
                orderby od.Id
                select new OrderDetailDisplayDto
                {
                    PId = sc.ProductId ?? 0,
                    ProdId = sc.ProductId ?? 0,
                    SCId = sc.Id,
                    ProdStockId = sc.FK_PSid,
                    ProdPriceId = sc.FK_PriceId ?? 0,

                    Title = sc.ProdName ?? "",
                    Describe = "",

                    S1Title = sc.S1Title ?? "",
                    S2Title = sc.S2Title ?? "",

                    Price = sc.Price,
                    Bonus = sc.Bonus ?? 0,
                    Quantity = sc.Quantity,
                    IsAdditional = sc.IsAdditional,
                    FK_MarketingRewardItemId = sc.FK_MarketingRewardItemId,
                    AdditionalParentShoppingCartId = sc.AdditionalParentShoppingCartId,
                    AdditionalParentLabel = sc.AdditionalParentLabel,

                    Subtotal = sc.Price * sc.Quantity,
                    SubtotalBonus = (sc.Bonus ?? 0) * sc.Quantity,

                    // 版型二：先用買的那個規格的規格圖；
                    // 其餘情況由 FillProductCoverImagePathAsync 補商品預設圖片，都沒有才用預設圖。
                    ImagePath = (
                        from f in db.FileBinds.Include(e => e.fileUpload)
                        where isLayout2
                              &&f.Sid == sc.FK_PSid
                              && f.type == (int)FileBindTypeEnum.產品規格圖
                              && f.fileUpload != null
                              && (websiteId == 0 || f.fileUpload.FK_WebsiteId == websiteId)
                              && f.fileUpload.ContentType.StartsWith("image")
                        orderby f.SerNo, f.CreationTime
                        select f.fileUpload.DownloadFileName
                    ).FirstOrDefault() ?? ""
                }
            ).ToListAsync();

            await FillProductCoverImagePathAsync(ohid, websiteId, details);

            foreach (var item in details)
            {
                if (string.IsNullOrWhiteSpace(item.ImagePath))
                {
                    item.ImagePath = "/images/RemovedProd.png";
                }

                if (!string.IsNullOrWhiteSpace(orgName) && !string.IsNullOrWhiteSpace(item.ImagePath))
                {
                    item.ImagePath = item.ImagePath
                        .Replace("upload", $"upload/{orgName}")
                        .Replace("//", "/");
                }
            }

            await FillAdditionalParentLabelsAsync(ohid, websiteId, details);
            return MarketingCartOrdering.SortByParentSnapshot(
                details,
                x => x.IsAdditional,
                x => x.SCId,
                x => x.AdditionalParentShoppingCartId);
        }

        private async Task FillAdditionalParentLabelsAsync(
            long orderHeaderId,
            long websiteId,
            List<OrderDetailDisplayDto> details)
        {
            var additionalDetails = details
                .Where(x => x.IsAdditional && string.IsNullOrWhiteSpace(x.AdditionalParentLabel))
                .ToList();
            var primaryDetails = details.Where(x => !x.IsAdditional).ToList();
            if (!additionalDetails.Any() || !primaryDetails.Any())
                return;

            var orderTime = await db.Order_Headers
                .AsNoTracking()
                .Where(x => x.Id == orderHeaderId)
                .Select(x => (DateTime?)x.CreationTime)
                .FirstOrDefaultAsync();
            var rewardStockIds = additionalDetails.Select(x => x.ProdStockId).Distinct().ToList();
            var rewardItemIds = additionalDetails
                .Where(x => x.FK_MarketingRewardItemId.HasValue)
                .Select(x => x.FK_MarketingRewardItemId!.Value)
                .Distinct()
                .ToList();

            // 新訂單使用 RewardItem FK 精確還原來源；舊訂單沒有 FK 時才退回 SKU／成交價推測。
            var campaigns = await db.MarketingCampaigns
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(x => x.Rules).ThenInclude(x => x.Condition)
                .Include(x => x.Rules).ThenInclude(x => x.ScopeItems)
                .Include(x => x.Rules).ThenInclude(x => x.Reward).ThenInclude(x => x.Items)
                .Where(x => x.FK_WebsiteId == websiteId &&
                    x.Rules.Any(r => r.RuleType == MarketingRuleTypeEnum.AddOnPurchase &&
                        r.Reward.Items.Any(i => rewardItemIds.Contains(i.Id) ||
                            rewardStockIds.Contains(i.FK_ProdStockId))))
                .ToListAsync();

            foreach (var additional in additionalDetails)
            {
                string? bestLabel = null;
                long? bestRewardItemId = additional.FK_MarketingRewardItemId;
                long? bestParentShoppingCartId = null;
                var bestScore = int.MinValue;

                foreach (var campaign in campaigns)
                {
                    var activeAtOrderTime = !orderTime.HasValue ||
                        (campaign.StartTime <= orderTime.Value &&
                         (campaign.NeverEnd || !campaign.EndTime.HasValue || campaign.EndTime.Value >= orderTime.Value));

                    foreach (var rule in campaign.Rules.Where(x =>
                                 x.RuleType == MarketingRuleTypeEnum.AddOnPurchase &&
                                 x.Condition != null && x.Reward != null &&
                                 x.Reward.Items.Any(i => additional.FK_MarketingRewardItemId.HasValue
                                     ? i.Id == additional.FK_MarketingRewardItemId.Value
                                     : i.FK_ProdStockId == additional.ProdStockId &&
                                       Math.Abs(i.OfferPrice - additional.Price) < 0.01m)))
                    {
                        var matchedRewardItem = rule.Reward.Items.First(i =>
                            additional.FK_MarketingRewardItemId.HasValue
                                ? i.Id == additional.FK_MarketingRewardItemId.Value
                                : i.FK_ProdStockId == additional.ProdStockId &&
                                  Math.Abs(i.OfferPrice - additional.Price) < 0.01m);
                        var conditionType = rule.Condition.ConditionType;
                        string label;
                        var score = activeAtOrderTime ? 1000 : 0;

                        if (conditionType == MarketingConditionTypeEnum.OrderAmount ||
                            conditionType == MarketingConditionTypeEnum.OrderQuantity ||
                            conditionType == MarketingConditionTypeEnum.ScopeAmount)
                        {
                            label = "本筆訂單";
                            score += 10;
                        }
                        else
                        {
                            var scopeProductIds = rule.ScopeItems
                                .Where(x => x.TargetType == MarketingScopeTargetTypeEnum.Product)
                                .Select(x => x.TargetId)
                                .ToHashSet();
                            var matchingParents = primaryDetails
                                .Where(x => scopeProductIds.Contains(x.ProdId))
                                .ToList();
                            var parents = matchingParents
                                .Select(FormatOrderProductLabel)
                                .Distinct()
                                .ToList();

                            if (!parents.Any())
                                continue;

                            label = string.Join("、", parents);
                            score += 100 + parents.Count;
                        }

                        score -= campaign.Priority;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestLabel = label;
                            bestRewardItemId = matchedRewardItem.Id;
                            bestParentShoppingCartId = conditionType == MarketingConditionTypeEnum.OrderAmount ||
                                conditionType == MarketingConditionTypeEnum.OrderQuantity ||
                                conditionType == MarketingConditionTypeEnum.ScopeAmount
                                    ? null
                                    : primaryDetails
                                        .Where(x => rule.ScopeItems.Any(scope =>
                                            scope.TargetType == MarketingScopeTargetTypeEnum.Product &&
                                            scope.TargetId == x.ProdId))
                                        .Select(x => (long?)x.SCId)
                                        .LastOrDefault();
                        }
                    }
                }

                additional.AdditionalParentLabel = bestLabel ?? "本筆訂單";
                additional.AdditionalParentShoppingCartId = bestParentShoppingCartId;
                // 舊訂單沒有保存 FK，僅在輸出 DTO 上補上推測結果，供標示與排序使用。
                additional.FK_MarketingRewardItemId ??= bestRewardItemId;
            }
        }

        private static string FormatOrderProductLabel(OrderDetailDisplayDto detail)
        {
            var specifications = new[] { detail.S1Title, detail.S2Title }
                .Where(x => !string.IsNullOrWhiteSpace(x));
            var specification = string.Join("、", specifications);
            return string.IsNullOrWhiteSpace(specification)
                ? detail.Title
                : $"{detail.Title}（{specification}）";
        }
        public async Task<ResponseMessageDto> Delete(long id)
        {
            ResponseMessageDto output = new ResponseMessageDto() { Success = false };

            try
            {
                long usetId = await loginUserData.GetUserId();
                var order_header = db.Order_Headers.Where(e => e.Id == id).FirstOrDefault();

                if (order_header != null)
                {
                    order_header.IsDeleted = true;
                    order_header.DeletionTime = DateTime.Now;
                    order_header.DeleterUserId = usetId;

                    var order_details = await db.Order_Details.Where(e => e.FK_OId == order_header.Id).ToListAsync();
                    if (order_details != null)
                    {
                        foreach (var order_detail in order_details)
                        {
                            order_detail.IsDeleted = true;
                            order_detail.DeletionTime = DateTime.Now;
                            order_detail.DeleterUserId = usetId;
                        }
                    }

                    db.SaveChanges();
                    output.Success = true;

                }
                else throw new Exception("查無訂單資料");
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<List<EnumDictionaryDto>> GetPreserveTypeEnum()
        {
            Dictionary<string, int> preserveTypeEnum = Enum.GetValues(typeof(PreserveTypeEnum))
                                        .Cast<PreserveTypeEnum>()
                                        .ToDictionary(k => k.ToString(), v => (int)v);

            var enumDictionaryDto = from data in preserveTypeEnum
                                    select new EnumDictionaryDto
                                    {
                                        Key = data.Key,
                                        Value = data.Value,
                                    };

            return enumDictionaryDto.ToList();
        }
        public async Task<List<EnumDictionaryDto>> GetShippingTypeEnum()
        {
            long WebsiteId = await loginUserData.GetWebsiteId();

            var removeList = new List<int> { };

            var thirdPartyKeypairValues = await (from tpkv in db.ThirdPartyKeypairValues
                                                 join tpk in db.ThirdPartyKeypairs on tpkv.FK_ThirdPartyKeypairId equals tpk.Id
                                                 join tp in db.ThirdParties on tpk.FK_TPid equals tp.Id
                                                 where tp.Title == "綠界物流"
                                                 where tpkv.FK_WebsiteId == WebsiteId
                                                 select new KeyValueDto() { Key = tpk.Code, Value = tpkv.Value }).ToListAsync();

            if (!thirdPartyKeypairValues.Any()) removeList = Enumerable.Range(8, 10).ToList();
            else
            {
                var thirdPartyDict = thirdPartyKeypairValues.ToDictionary(e => e.Key, e => e.Value);
                if (thirdPartyDict.GetValueOrDefault("EnableB2C") == "false") removeList.AddRange(Enumerable.Range(8, 4).ToList());
                if (thirdPartyDict.GetValueOrDefault("EnableC2C") == "false") removeList.AddRange(Enumerable.Range(12, 4).ToList());
                if (thirdPartyDict.GetValueOrDefault("EnableHomeDelivery") == "false") removeList.AddRange(Enumerable.Range(16, 2).ToList());
            }

            Dictionary<string, int> shippingTypeEnums = Enum.GetValues<ShippingTypeEnum>()
                                                                                                              .Where(e => !removeList.Contains((int)e))
                                                                                                              .ToDictionary(k => k.ToString(), v => (int)v);

            var enumDictionaryDto = from data in shippingTypeEnums
                                    select new EnumDictionaryDto
                                    {
                                        Key = data.Key == "Seven取貨" ? "7-11取貨" : data.Key.Replace("_", "/"),
                                        Value = data.Value,
                                    };

            return enumDictionaryDto.ToList();
        }
        public async Task<List<EnumDictionaryDto>> GetPaymentTypeEnum()
        {
            Dictionary<string, int> paymentTypeEnums = Enum.GetValues(typeof(PaymentTypeEnum))
                                        .Cast<PaymentTypeEnum>()
                                        .ToDictionary(k => k.ToString(), v => (int)v);

            var enumDictionaryDto = from data in paymentTypeEnums
                                    select new EnumDictionaryDto
                                    {
                                        Key = data.Key,
                                        Value = data.Value,
                                    };

            return enumDictionaryDto.ToList();
        }
        public List<SelectDto> GetFreightStatusTypeEnum()
        {
            return EnumHelper.EnumToKeyValueList<FreightStatusTypeEnum>();
        }

        public List<SelectDto> GetDiscountFreightTypeEnum()
        {
            return EnumHelper.EnumToKeyValueList<DiscountFreightType>();
        }
        public async Task<ResponseMessageDto> OrderStateChange(long ohid, int state)
        {
            var response = new ResponseMessageDto();

            try
            {
                var orderHeader = await db.Order_Headers
                    .Where(e => e.Id == ohid)
                    .FirstOrDefaultAsync();

                if (orderHeader == null)
                    throw new Exception("查無訂單資訊");

                var oldStatus = orderHeader.State;
                var newStatus = (OrderStatusEnum)state;
                var now = DateTime.Now;

                if (oldStatus == newStatus)
                {
                    // A previous payment path may already have written the closed
                    // status without refunding redeemed bonus. Reconcile it here;
                    // RefundRedeemByOrderAsync is idempotent by order RefKey.
                    if (IsClosedOrderStatusForBonus(newStatus))
                    {
                        await RefundUsedBonusByOrderAsync(orderHeader);
                        await db.SaveChangesAsync();
                    }

                    response.Success = true;
                    return response;
                }

                switch (newStatus)
                {
                    case OrderStatusEnum.已取消:
                    case OrderStatusEnum.付款失敗:
                        await RestoreStockByOrderAsync(orderHeader.Id);

                        if (newStatus == OrderStatusEnum.已取消 &&
                            (oldStatus == OrderStatusEnum.待確認 || oldStatus == OrderStatusEnum.待付款))
                        {
                            var paymentCode = await db.PaymentTypes
                                .Where(e => e.Id == orderHeader.Payment)
                                .Select(e => e.Code)
                                .FirstOrDefaultAsync();

                            // 這些付款方式的交易可能晚於取消才成功，保留編號才認得出是哪筆訂單。
                            if (oldStatus != OrderStatusEnum.待付款 ||
                                !ECPayPendingPaymentPolicy.IsResultWatched(paymentCode))
                            {
                                orderHeader.TransactionId = null;
                            }
                        }

                        break;

                    case OrderStatusEnum.已出貨:
                        orderHeader.ShippedDate = now;
                        break;

                    case OrderStatusEnum.已完成:
                        orderHeader.CompletedDate = now;
                        break;
                }

                orderHeader.State = newStatus;

                // All order status entry points (back office, payment callbacks and
                // member cancellation) must share the same bonus transition logic.
                await HandleOrderBonusStateChangeAsync(orderHeader, oldStatus, newStatus);

                if (newStatus == OrderStatusEnum.已取消)
                    await CancelOrderMailSend(orderHeader.Id, now);

                await db.SaveChangesAsync();

                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Success = false;
                response.Error = ex.Message;
                response.Message = ex.Message;
            }

            return response;
        }
        private async Task RestoreStockByOrderAsync(long orderId)
        {
            var shoppingCarts = await (
                from sc in db.ShoppingCarts
                join od in db.Order_Details on sc.Id equals od.FK_SCId
                where od.FK_OId == orderId && sc.IsOrder
                select sc
            ).ToListAsync();

            foreach (var sc in shoppingCarts)
            {
                var prodStock = await db.Prod_Stocks
                    .Include(e => e.Prod)
                    .Where(e => e.Id == sc.FK_PSid)
                    .FirstOrDefaultAsync();

                if (prodStock == null)
                    continue;

                if (prodStock.Prod?.NoStockManagement != true)
                {
                    if (prodStock.Prod != null && prodStock.Prod.Status == ProdStatusEnum.售完)
                    {
                        prodStock.Prod.Status = prodStock.Prod.oStatus ?? ProdStatusEnum.一般;
                    }

                    prodStock.Stock += sc.Quantity;
                }
            }
        }
        private bool IsClosedOrderStatusForBonus(OrderStatusEnum state)
        {
            return state == OrderStatusEnum.已取消
                || state == OrderStatusEnum.付款失敗;
        }
        public async Task<ResponseMessageDto> SendMail(long ohid)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                long WebsiteID = configuration.GetValue<long>("WebConfig:SiteId");
                if (WebsiteID == 0) WebsiteID = await loginUserData.GetWebsiteId();
                var Website = await db.Websites.Where(e => e.Id == WebsiteID).FirstOrDefaultAsync();
                var StoreSet = await storeSetAppService.getValues(new StoreSetGetValueInput { SiteId = WebsiteID, key = "HasInvoice" });
                // 信件內容會遮罩個資欄位，不可追蹤，否則遮罩值會被後續存檔寫回訂單。
                var order_header = await db.Order_Headers.AsNoTracking().Where(e => e.Id == ohid).FirstOrDefaultAsync();
                var order_details = await GetOrderDetails(ohid);
                bool hasInvoice =
                    StoreSet != null && StoreSet.Success && StoreSet.detailItem != null && StoreSet.detailItem.value != null &&
                    string.Join(",", StoreSet.detailItem.value) != "DisabledInvoice";


                if (order_header != null && order_details != null)
                {
                    var InvoiceRecipient = order_header.InvoiceRecipient == 1 ? "訂購人" : "收件人";
                    var InvoiceTable = string.Empty;
                    if (hasInvoice)
                    {
                        InvoiceTable = $"""
                        <tr class='thead'>
                            <td colspan='6'>發票類型：{order_header.PersonalInvoiceType}</td>
                        </tr>
                        """;
                        if (order_header.InvoiceType == InvoiceTypeEnum.個人發票)
                        {
                            if (order_header.PersonalInvoiceType != null && order_header.PersonalInvoiceType != PersonalInvoiceTypeEnum.紙本發票)
                            {
                                InvoiceTable += $"""
                                    <tr>
                                        <td colspan='2'>{order_header.PersonalInvoiceType}</td>
                                        <td colspan='4'>{order_header.Carrier}</td>
                                    </tr>
                                """;
                            }
                        }
                        else if (order_header.InvoiceType == InvoiceTypeEnum.公司發票)
                        {
                            InvoiceTable += $"<tr>" +
                                                            $"<td colspan='2'>發票抬頭</td>" +
                                                            $"<td colspan='4'>{order_header.InvoiceTitle}</td>" +
                                                            $"</tr>" +
                                                            $"<tr>" +
                                                            $"<td colspan='2'>統一編號</td>" +
                                                            $"<td colspan='4'>{order_header.UniformId}</td>" +
                                                            $"</tr>" +
                                                            $"<tr>" +
                                                            $"<td colspan='2'>寄送地址</td>" +
                                                            $"<td colspan='4'>{order_header.InvoiceAddress}</td>" +
                                                            $"</tr>";
                        }
                        InvoiceTable += $"""<tr class='thead'><td scope='col' colspan='6'>發票寄送：{InvoiceRecipient}</td></tr>""";
                    }

                    var Shipping = await db.LogisticsSettings.Where(e => e.Id == order_header.Shipping).FirstOrDefaultAsync();
                    var PaymentType = await db.PaymentTypes.Where(e => e.Id == order_header.Payment).Select(e => new { e.Title, e.FK_ThirdPartyId }).FirstOrDefaultAsync();
                    if (PaymentType == null) throw new Exception("查無付款方式資料");

                    var CVSName = "";
                    var Logistics = await db.Order_Logistics.Where(e => e.FK_OhId == order_header.Id).FirstOrDefaultAsync();
                    if (Logistics != null && !string.IsNullOrEmpty(Logistics.CVSStoreName)) CVSName = $"　({Logistics.CVSStoreName})";

                    var ThirdParty = await (from tpk in db.ThirdPartyKeypairs
                                            join tpkv in db.ThirdPartyKeypairValues on tpk.Id equals tpkv.FK_ThirdPartyKeypairId
                                            where tpk.FK_TPid == PaymentType.FK_ThirdPartyId
                                            where tpkv.FK_WebsiteId == WebsiteID
                                            select new ThirdPartyKeypairItemOutputDto()
                                            {
                                                Id = tpkv.Id,
                                                Title = tpk.Title,
                                                Code = tpk.Code,
                                                Value = tpkv.Value
                                            }).ToListAsync();
                    var PaymentTable = "";
                    var PaymentInfo = "";
                    if (PaymentType.Title == "ATM")
                    {
                        PaymentTable = $"<tr>" +
                                                        $"<td colspan='6' class='text-red'>您選擇的付款方式為ATM轉帳方式，目前尚未付款完成，請您於繳費期限內完成，繳費完成後請主動與公司客服聯絡。若逾期未付清款項將自動取消本訂單，謝謝。</td>" +
                                                        $"</tr>" +
                                                         $"<tr>" +
                                                         $"<td colspan='2'  scope='row' class='text-red'>繳費期限</td>" +
                                                         $"<td colspan='4'  class='text-red'>{order_header.CreationTime.AddDays(1).ToString("yyyy/MM/dd")}</td>" +
                                                         $"</tr>";
                        foreach (var data in ThirdParty)
                        {
                            PaymentInfo += $"<tr>" +
                                                                $"<td colspan='2' scope='row'>{data.Title}</td>" +
                                                                $"<td colspan='4'>{data.Value}</td>" +
                                                                $"</tr>";
                        }
                    }
                    else if (order_header.Payment == 29)
                    { //郵政劃撥
                        PaymentTable = $"<tr>" +
                                                        $"<td colspan='6' class='text-red'>您選擇的付款方式為郵政劃撥，目前尚未付款完成，請您於繳費期限內完成，繳費完成後請主動與公司客服聯絡。若逾期未付清款項將自動取消本訂單，謝謝。</td>" +
                                                        $"</tr>" +
                                                         $"<tr>" +
                                                         $"<td colspan='2'  scope='row' class='text-red'>繳費期限</td>" +
                                                         $"<td colspan='4'  class='text-red'>{order_header.CreationTime.AddDays(7).ToString("yyyy/MM/dd")}</td>" +
                                                         $"</tr>";
                        foreach (var data in ThirdParty)
                        {
                            PaymentInfo += $"<tr>" +
                                                                $"<td colspan='2' scope='row'>{data.Title}</td>" +
                                                                $"<td colspan='4'>{data.Value}</td>" +
                                                                $"</tr>";
                        }
                    }

                    static string FormatMoney(decimal value)
                    {
                        return value.ToString("$#,##0");
                    }

                    static string FormatBonus(decimal value)
                    {
                        return value.ToString("#,##0");
                    }

                    static string FormatPriceBonus(decimal price, decimal bonus)
                    {
                        if (price > 0 && bonus > 0)
                            return $"{FormatMoney(price)}<br/>紅利：{FormatBonus(bonus)}";

                        if (price > 0)
                            return FormatMoney(price);

                        if (bonus > 0)
                            return $"紅利：{FormatBonus(bonus)}";

                        return "$0";
                    }

                    var DetailsTable = "";
                    decimal productAmount = 0;
                    decimal productBonus = 0;

                    string BuildDetailRow(OrderDetailsGetAllDto data)
                    {
                        var specification = data.S1Title != ""
                            ? data.S2Title != ""
                                ? $"{data.S1Title}、{data.S2Title}"
                                : data.S1Title
                            : "";

                        var unitPrice = data.Price;
                        var unitBonus = data.BonusPrice ?? 0;
                        var quantity = data.Quantity;

                        var linePrice = unitPrice * quantity;
                        var lineBonus = unitBonus * quantity;

                        productAmount += linePrice;
                        productBonus += lineBonus;

                        var isOrderLevelAdditional =
                            data.IsAdditional &&
                            string.Equals(
                                data.AdditionalParentLabel,
                                "本筆訂單",
                                StringComparison.Ordinal);

                        var rowClass = !data.IsAdditional
                            ? "primary-row"
                            : isOrderLevelAdditional
                                ? "order-additional-row"
                                : "product-additional-row";

                        var badge = data.IsAdditional
                            ? "<span class='additional-badge'>加價購／贈品</span> "
                            : "";

                        var firstCellClass = !data.IsAdditional
                            ? ""
                            : isOrderLevelAdditional
                                ? "order-additional-product-cell"
                                : "product-additional-product-cell";

                                                return $"""
                            <tr class='{rowClass}'>
                                <td colspan='2' class='{firstCellClass}'>{badge}{data.Title}</td>
                                <td style='text-align: center;'>{specification}</td>
                                <td style='text-align: right;'>{FormatPriceBonus(unitPrice, unitBonus)}</td>
                                <td style='text-align: center;'>{quantity}</td>
                                <td style='text-align: right;'>{FormatPriceBonus(linePrice, lineBonus)}</td>
                            </tr>
                        """;
                    }

                    string? currentAdditionalGroup = null;

                    foreach (var data in order_details)
                    {
                        // ============================
                        // 一般商品
                        // ============================
                        if (!data.IsAdditional)
                        {
                            currentAdditionalGroup = null;

                            DetailsTable += BuildDetailRow(data);
                            continue;
                        }

                        // ============================
                        // 優惠商品
                        // ============================
                        var parentLabel = string.IsNullOrWhiteSpace(data.AdditionalParentLabel)
                            ? "本筆訂單"
                            : data.AdditionalParentLabel.Trim();

                        var isOrderLevel =
                            string.Equals(
                                parentLabel,
                                "本筆訂單",
                                StringComparison.Ordinal);

                        var groupKey = isOrderLevel
                            ? "__ORDER_LEVEL__"
                            : $"PRODUCT:{parentLabel}";

                        // 同一組連續優惠商品只顯示一次標題
                        if (!string.Equals(
                            currentAdditionalGroup,
                            groupKey,
                            StringComparison.Ordinal))
                        {
                            currentAdditionalGroup = groupKey;

                            // 只有訂單層級優惠需要獨立標題。
                            // 商品型優惠直接靠排序 + 縮排表示隸屬關係。
                            if (isOrderLevel)
                            {
                                DetailsTable += """
                                    <tr class='order-additional-heading'>
                                        <td colspan='6'>
                                            <strong>訂單加價購／贈品</strong>
                                            <span class='additional-heading-note'>
                                                本筆訂單符合優惠活動條件
                                            </span>
                                        </td>
                                    </tr>
                                """;
                            }
                        }

                        DetailsTable += BuildDetailRow(data);
                    }

                    var totalBonus = order_header.Bonus ?? 0;
                    var redeemBonus = Math.Max(totalBonus - productBonus, 0);
                    var discountAmount = order_header.Discount ?? 0;

                    var OrdererEmailSecret = (order_header.OrdererEmail.Length > 5 ? order_header.OrdererEmail.Substring(0, 4) : order_header.OrdererEmail.Substring(0, 1)) + "**********";
                    order_header.OrdererCellPhone = (order_header.OrdererCellPhone.Length > 4 ? order_header.OrdererCellPhone.Substring(0, 4) : order_header.OrdererCellPhone.Substring(0, 1)) + "******";
                    order_header.OrdererTelePhone = !string.IsNullOrEmpty(order_header.OrdererTelePhone)
                    ? order_header.OrdererTelePhone.Length > 3
                        ? order_header.OrdererTelePhone.Substring(0, 3) + "******"
                        : order_header.OrdererTelePhone.Substring(0, 1) + "******"
                    : "";
                    var OrdererSex = order_header.OrdererSex switch
                    {
                        SexEnum.男 => "先生",
                        SexEnum.女 => "小姐",
                        SexEnum.其他 => "小姐/先生",
                        _ => ""
                    };
                    order_header.RecipientAddress = order_header.RecipientAddress.Replace(" ", "").Substring(0, 6) + "**********";
                    order_header.RecipientCellPhone = (order_header.RecipientCellPhone.Length > 4 ? order_header.RecipientCellPhone.Substring(0, 4) : order_header.RecipientCellPhone.Substring(0, 1)) + "******";
                    order_header.RecipientTelePhone = !string.IsNullOrEmpty(order_header.RecipientTelePhone)
                     ? order_header.RecipientTelePhone.Length > 3
                         ? order_header.RecipientTelePhone.Substring(0, 3) + "******"
                         : order_header.RecipientTelePhone.Substring(0, 1) + "******"
                     : "";
                    var RecipientSex = order_header.RecipientSex switch
                    {
                        SexEnum.男 => "先生",
                        SexEnum.女 => "小姐",
                        SexEnum.其他 => "小姐/先生",
                        _ => ""
                    };

                    var mailhtml = @$"<div class='text-size1'><h2 class='text-red'>親愛的會員，您好！</h2>
                 <br/>
                 <div>非常感謝您的訂購，以下為您的訂購清單，而非付款收據，為保障您的安全，部分訊息將以'*'標記。</div>
                 <ul>
                 <li>若您使用ATM轉帳付款，請於訂購日起兩日內轉帳，繳費完成後請主動與公司客服聯絡。</li>
                 <li>若您使用其他付款方式或貨到付款，您可以至訂單查詢了解訂單詳情與處理進度。</li>
                 <li>如因交易條件有誤、商品缺貨、價格誤刊或有其他本公司無法接受訂單之情形，本公司保留商品出貨與否的權利。</li>
                 </ul>
                 <hr/>
                 <h2><span class='text-red'>訂單編號：</span>{("000000000" + order_header.Id).Substring((order_header.Id.ToString()).Length)}</h2>
                 <div class=''>下單時間：{order_header.CreationTime.ToString("yyyy/MM/dd HH:mm")}</div>
                 <table>
                 <tbody>
                 <tr class='thead'><td scope='col' colspan='6'>訂購人：{order_header.Orderer.Substring(0, 1) + "*****"} {OrdererSex}</td></tr>
                 <tr>
                 <td colspan='1'>電子信箱</td>
                 <td colspan='5'>{OrdererEmailSecret}</td>
                 </tr>
                 <tr>
                 <td colspan='1'>手機</td>
                 <td colspan='2'>{order_header.OrdererCellPhone}</td>
                 <td colspan='1'>電話</td>
                 <td colspan='2'>{order_header.OrdererTelePhone}</td>
                 </tr>
                 <tr class='thead'><td scope='col' colspan='6'>收件人：{order_header.Recipient.Substring(0, 1) + "*****"} {RecipientSex}</td></tr>
                 <tr>
                 <td colspan='1'>寄送地址</td>
                 <td colspan='5'>{order_header.RecipientAddress}</td>
                 </tr>
                 <tr>
                 <td colspan='1'>手機</td>
                 <td colspan='2'>{order_header.RecipientCellPhone}</td>
                 <td colspan='1'>電話</td>
                 <td colspan='2'>{order_header.RecipientTelePhone}</td>
                 </tr>
                {InvoiceTable}
                 <tr class='thead'><td scope='col' colspan='6'>備註</td></tr>
                 <tr>
                 <td colspan='6'>{order_header.Remark}</td>
                 </tr>
                {(
                    !string.IsNullOrWhiteSpace(order_header.SystemMemo)
                    ? $@"<tr class='thead'><td scope='col' colspan='6'>系統資訊</td></tr>
                         <tr>
                             <td colspan='6'>{order_header.SystemMemo}</td>
                         </tr>"
                    : ""
                )}
                 <tr class='thead'>
                 <td scope='col' colspan='2' class='text-center'>購物明細</td>
                 <td scope='col' class='text-center'>規格</td>
                 <td scope='col' class='text-center'>單價</td>
                 <td scope='col' class='text-center'>數量</td>
                 <td scope='col' class='text-center'>小計</td>
                 </tr>
                 {DetailsTable}
                 <tr>
                    <td colspan='6' class='text-end text-bold'>商品金額<span class='ms-1 text-size1_25'>{productAmount.ToString("$#,##0")}</span></td>
                </tr>
                {BuildEligibleProductAmountMailRow(order_header.DiscountBreakdownJson, productAmount)}
                {(
                    discountAmount > 0 && ShouldShowDiscountTotal(order_header.DiscountBreakdownJson) ?
                    $@"<tr>
                        <td colspan='6' class='text-end text-bold'>活動折扣<span class='text-red ms-1 text-size1_25'>-{discountAmount.ToString("$#,##0")}</span></td>
                    </tr>" :
                    ""
                )}
                {BuildDiscountBreakdownMailRows(order_header.DiscountBreakdownJson)}
                {(
                    redeemBonus > 0 ?
                    $@"<tr>
                        <td colspan='6' class='text-end text-bold'>紅利折抵<span class='text-red ms-1 text-size1_25'>-{redeemBonus.ToString("#,##0")}點</span></td>
                    </tr>" :
                    ""
                )}
                <tr>
                    <td colspan='6' class='text-end text-bold'>運費<span class='ms-1 text-size1_25'>{order_header.Freight.ToString("$#,##0")}</span></td>
                </tr>
                {(
                    totalBonus > 0 ?
                    $@"<tr>
                        <td colspan='6' class='text-end text-bold'>總使用紅利<span class='text-red ms-1 text-size1_25'>{totalBonus.ToString("#,##0")}點</span></td>
                    </tr>" :
                    ""
                )}
                <tr>
                    <td colspan='6' class='text-end text-bold'>消費總計<span class='text-red ms-1 text-size1_5'>{(order_header.Freight + order_header.Subtotal).ToString("$#,##0")}</span></td>
                </tr>
                 <tr class='thead'><td colspan='6' scope='col'>運送方式：<span class='text-red ms-1 text-size1_5'>{Shipping!.Title}　{Shipping.LogisticsType}{CVSName}</span></td></tr>
                 <tr class='thead'><td colspan='6'  scope='col'>付款方式：<span class='text-red ms-1 text-size1_5'>{PaymentType.Title}</span></td></tr>
                 {PaymentTable}
                 <tr class='thead'><td scope='col' colspan='6'>繳費資訊</td></tr>
                 {PaymentInfo}
                 <tr>
                 <td colspan='2' scope='row'>應繳金額</td>
                 <td colspan='4'>{(order_header.Freight + order_header.Subtotal).ToString("$#,##0")}</td>
                 </tr>
                 </tbody>
                 </table>
                 <br/>
                 <hr/>
                 <div class='text-bold text-red'>提醒您：此封『訂購通知』為系統發出，請勿直接回覆。</div>
                 <div class='text-bold text-red'>客服人員均不會要求消費者更改帳號或要求以ATM重新轉帳匯款。</div>
                 <div class='text-bold text-red'>若有上述情形，請立即撥打165防詐騙專線查詢。</div>
                 <hr/>
                 </div>";

                    var mailcss = """
                    * {
                        font-family: sans-serif;
                    }

                    .text-size1 {
                        font-size: 1rem;
                    }

                    .text-size1_25 {
                        font-size: 1.25rem;
                    }

                    .text-size1_5 {
                        font-size: 1.5rem;
                    }

                    .text-bold {
                        font-weight: bold;
                    }

                    .text-red {
                        color: red;
                    }

                    .text-center {
                        text-align: center;
                    }

                    .text-end {
                        text-align: right;
                    }

                    .ms-1 {
                        margin-left: 1rem;
                    }

                    .thead {
                        background-color: #F2F2F2;
                        font-weight: bold;
                    }

                    /* =========================
                        商品型附屬優惠
                        ========================= */

                    .product-additional-row td {
                        background: #fffafb;
                    }

                    .product-additional-product-cell {
                        padding-left: 38px;
                        border-left: 3px solid #e6a2ad;
                    }

                    /* =========================
                        訂單層級優惠
                        ========================= */

                    .order-additional-heading td {
                        background: #fff6f7;
                        color: #a83247;
                        font-weight: bold;
                        border-top: 2px solid #e6a2ad;
                    }

                    .order-additional-row td {
                        background: #fffafb;
                    }

                    /* 訂單優惠不是任何商品的 child，
                        所以不要做左側縮排 */
                    .order-additional-row td:first-child {
                        padding-left: 10px;
                    }

                    /* =========================
                        共用
                        ========================= */

                    .additional-heading-note {
                        margin-left: 8px;
                        color: #8a6670;
                        font-size: 12px;
                        font-weight: normal;
                    }

                    .additional-badge {
                        display: inline-block;
                        padding: 2px 6px;
                        border-radius: 10px;
                        background: #f7d9df;
                        color: #b52f47;
                        font-size: 12px;
                        font-weight: bold;
                    }

                    table {
                        border-collapse: collapse;
                        border: 2px solid #8c8c8c;
                        letter-spacing: 1px;
                        width: 600px;
                        margin: 1rem 0;
                    }

                    th,
                    td {
                        border: 1px solid #a0a0a0;
                        padding: 8px 10px;
                    }
                    """;
                    MailUserDataDto cc = new MailUserDataDto { Name = "客服信箱" };
                    var conpny = await (from c in db.MappingCompanyAndWebsites.Include(e => e.Company)
                                            .Where(e => e.FK_WebsiteId == WebsiteID && !e.IsDeleted && e.Company != null && !e.Company.IsDeleted)
                                            .OrderBy(e => e.Id)
                                        select c.Company).FirstOrDefaultAsync();
                    if (conpny != null)
                    {
                        cc.Email = conpny.Email;
                    }
                    else
                    {
                        var smtp = await storeSetAppService.getValues(new StoreSetGetValueInput { SiteId = WebsiteID, key = "SMTPAccount" });
                        if (smtp != null && smtp.Success && smtp.detailItem != null && smtp.detailItem.value != null && smtp.detailItem.value.Count > 0)
                        {
                            cc.Email = smtp.detailItem.value[0];
                        }
                    }

                    var sendDto = new SenderDto
                    {
                        Recipients = new List<MailUserDataDto>(){
                            new MailUserDataDto()
                            {
                                Name = order_header.Orderer,
                                Email = order_header.OrdererEmail,
                            }
                        },
                        Subject = $"【{Website.Title}】訂購通知",
                        Body = mailhtml,
                        Css = mailcss,
                    };

                    if (!string.IsNullOrEmpty(Website.ContactMail)) cc.Email = Website.ContactMail;
                    if (!string.IsNullOrEmpty(Website.Contact)) cc.Name = Website.Contact ?? cc.Name;
                    if (!string.IsNullOrEmpty(cc.Email)) sendDto.Bcc.Add(cc);

                    var sedResult = await mailAppService.sendMail(sendDto, Website.Contact);

                    response = sedResult;
                }
                else throw new Exception("查無訂購資料");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            return response;
        }
        public async Task<ResponseMessageDto> SendNotificationMail(long ohid)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                long WebsiteID = configuration.GetValue<long>("WebConfig:SiteId") == 0
                    ? await loginUserData.GetWebsiteId()
                    : configuration.GetValue<long>("WebConfig:SiteId");
                var Website = await db.Websites.Where(e => e.Id == WebsiteID).FirstOrDefaultAsync();
                var order_header = await db.Order_Headers.AsNoTracking().Where(e => e.Id == ohid).FirstOrDefaultAsync();
                var order_details = await GetOrderDetails(ohid);

                if (order_header != null && order_details != null)
                {
                    var shipDate = DateTime.Now;

                    var OrdererSex = order_header.OrdererSex switch
                    {
                        SexEnum.男 => "先生",
                        SexEnum.女 => "小姐",
                        SexEnum.其他 => "先生/小姐",
                        _ => ""
                    };
                    var RecipientSex = order_header.RecipientSex switch
                    {
                        SexEnum.男 => "先生",
                        SexEnum.女 => "小姐",
                        SexEnum.其他 => "先生/小姐",
                        _ => ""
                    };
                    var orderNo = ("000000000" + order_header.Id).Substring(order_header.Id.ToString().Length);
                    var freight = order_header.Freight.ToString("$#,##0");
                    var totalAmount = (order_header.Freight + order_header.Subtotal).ToString("$#,##0");
                    var contactMail = !string.IsNullOrEmpty(Website?.ContactMail) ? Website.ContactMail : "";
                    var trackingNumber = order_header.TrackingNumber ?? "";
                    var trackingNumberRow = string.IsNullOrEmpty(trackingNumber) ? "" : $@"，物流編號：<b class='trackingNumber text-orange'>{trackingNumber}</b>";

                    var DetailsList = "";
                    foreach (var data in order_details)
                    {
                        DetailsList += $@"<div class='row'><span class='prod-name'>{data.Title}</span><span class='prod-qty'>{data.Quantity}</span></div>";
                    }

                    var mailhtml = $@"<div class='text-size1'>
                <h2>親愛的 <span class='text-orange'>{stringHandler.MaskName(order_header.Orderer)}</span> {OrdererSex}您好：</h2>
                <div>您於【{Website?.Title ?? ""}】訂單已成立，商品於 <span class='text-orange'>{shipDate.ToString("yyyy/MM/dd")}</span> 寄出{trackingNumberRow}，請留意近期收貨。感謝您的支持！</div>

                <div class='info-box'>
                <div class='section-title'>訂單資訊</div>
                <div class='row'><span class='label'>訂單編號：</span>{orderNo}</div>
                <div class='row'><span class='label'>運費：</span>{freight}</div>
                <div class='row'><span class='label'>金額(含運費)：</span>{totalAmount}</div>

                <div class='section-title'>收件人資訊</div>
                <div class='row'><span class='label'>姓名：</span>{stringHandler.MaskName(order_header.Recipient)} {RecipientSex}</div>
                <div class='row'><span class='label'>電話：</span>{stringHandler.MaskTelPhone(order_header.RecipientTelePhone)}</div>
                <div class='row'><span class='label'>手機：</span>{stringHandler.MaskCellPhone(order_header.RecipientCellPhone)}</div>
                <div class='row'><span class='label'>地址：</span>{stringHandler.MaskAddress(order_header.RecipientAddress)}</div>
                <div class='row'><span class='label'>備註：</span>{order_header.Remark}</div>

                <div class='section-title'>訂購商品</div>
                <div class='row'><span class='prod-name text-bold'>商品名稱</span><span class='prod-qty text-bold'>數量</span></div>
                {DetailsList}
                </div>

                <br/>
                <div>如有任何問題請來函 <span class='text-bold'>{contactMail}</span>，我們會盡速為您處理。</div>
                <br/>
                <div class='text-bold text-red'>＊＊＊此為系統自動發出訊息，請勿直接回覆此信，以避免您的寶貴意見無法確實傳達！</div>
                <div class='text-bold'>【{Website?.Title ?? ""}】敬上</div>
            </div>";

                    var mailcss = "*{ font-family: sans-serif; } .text-size1{ font-size: 1rem; line-height: 1.5; } .text-bold { font-weight: bold; } .text-red { color: red; } .text-orange { color: #CC5500; } .info-box{ border: 1px solid #CC5500; padding: 8px 16px 16px; margin: 1rem 0; max-width: 600px; } .section-title{ display: inline-block; font-weight: bold; font-size: 1.05rem; color: #fff; background-color: #CC5500; padding: 4px 10px; margin: 14px 0 10px; } .row{ margin: 4px 0; padding-left: 12px; } .label{ display: inline-block; width: 7.5em; text-align: justify; text-align-last: justify; vertical-align: top; font-weight: bold; color: #555; margin-right: 6px; } .prod-name{ display: inline-block; width: 280px; vertical-align: top; word-break: break-all; } .prod-qty{ display: inline-block; width: 4em; text-align: right; vertical-align: top; }";

                    var sendDto = new SenderDto {
                        Recipients = new List<MailUserDataDto>() {
                            new MailUserDataDto(){
                                Name = order_header.Orderer,
                                Email = order_header.OrdererEmail,
                            }
                        },
                        Subject = $"【{Website.Title}】出貨通知(訂單編號：{orderNo})",
                        Body = mailhtml,
                        Css = mailcss,
                    };

                    if (!string.IsNullOrEmpty(Website.ContactMail)) {
                        sendDto.Bcc.Add(new MailUserDataDto
                        {
                            Name = !string.IsNullOrEmpty(Website.Contact) ? Website.Contact : "客服信箱",
                            Email = Website.ContactMail,
                        });
                    }

                    var sendResult = await mailAppService.sendMail(sendDto, Website.Contact);

                    response = sendResult;
                }
                else throw new Exception("查無訂購資料");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            return response;
        }
        public async Task<ResponseMessageDto> SendUpdateNotificationMail(long ohid)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                long WebsiteID = configuration.GetValue<long>("WebConfig:SiteId") == 0
                    ? await loginUserData.GetWebsiteId()
                    : configuration.GetValue<long>("WebConfig:SiteId");
                var Website = await db.Websites.Where(e => e.Id == WebsiteID).FirstOrDefaultAsync();
                var order_header = await db.Order_Headers.Where(e => e.Id == ohid).FirstOrDefaultAsync();
                var order_details = await GetOrderDetails(ohid);

                if (order_header != null && order_details != null)
                {
                    var shipDate = DateTime.Now;

                    var OrdererSex = order_header.OrdererSex switch
                    {
                        SexEnum.男 => "先生",
                        SexEnum.女 => "小姐",
                        SexEnum.其他 => "先生/小姐",
                        _ => ""
                    };
                    var RecipientSex = order_header.RecipientSex switch
                    {
                        SexEnum.男 => "先生",
                        SexEnum.女 => "小姐",
                        SexEnum.其他 => "先生/小姐",
                        _ => ""
                    };
                    var orderNo = ("000000000" + order_header.Id).Substring(order_header.Id.ToString().Length);
                    var freight = order_header.Freight.ToString("$#,##0");
                    var totalAmount = (order_header.Freight + order_header.Subtotal).ToString("$#,##0");
                    var contactMail = !string.IsNullOrEmpty(Website?.ContactMail) ? Website.ContactMail : "";
                    var trackingNumber = order_header.TrackingNumber ?? "";
                    var trackingNumberRow = string.IsNullOrEmpty(trackingNumber) ? "" : $@"，物流編號：<b class='trackingNumber text-orange'>{trackingNumber}</b>";

                    var DetailsList = "";
                    foreach (var data in order_details)
                    {
                        DetailsList += $@"<div class='row'><span class='prod-name'>{data.Title}</span><span class='prod-qty'>{data.Quantity}</span></div>";
                    }

                    var mailhtml = $@"<div class='text-size1'>
                        <h2>親愛的 <span class='text-orange'>{stringHandler.MaskName(order_header.Orderer)}</span> {OrdererSex}您好：</h2>
                        <div>您於【{Website?.Title ?? ""}】訂單已成立，商品於 <span class='text-orange'>{shipDate.ToString("yyyy/MM/dd")}</span> 寄出{trackingNumberRow}，請留意近期收貨。感謝您的支持！</div>

                        <br/>
                        <div>如有任何問題請來函 <span class='text-bold'>{contactMail}</span>，我們會盡速為您處理。</div>
                        <br/>
                        <div class='text-bold text-red'>＊＊＊此為系統自動發出訊息，請勿直接回覆此信，以避免您的寶貴意見無法確實傳達！</div>
                        <div class='text-bold'>【{Website?.Title ?? ""}】敬上</div>
                        </div>";

                    var mailcss = "*{ font-family: sans-serif; } .text-size1{ font-size: 1rem; line-height: 1.5; } .text-bold { font-weight: bold; } .text-red { color: red; } .text-orange { color: #CC5500; } .info-box{ border: 1px solid #CC5500; padding: 8px 16px 16px; margin: 1rem 0; max-width: 600px; } .section-title{ display: inline-block; font-weight: bold; font-size: 1.05rem; color: #fff; background-color: #CC5500; padding: 4px 10px; margin: 14px 0 10px; } .row{ margin: 4px 0; padding-left: 12px; } .label{ display: inline-block; width: 7.5em; text-align: justify; text-align-last: justify; vertical-align: top; font-weight: bold; color: #555; margin-right: 6px; } .prod-name{ display: inline-block; width: 280px; vertical-align: top; word-break: break-all; } .prod-qty{ display: inline-block; width: 4em; text-align: right; vertical-align: top; }";

                    var sendDto = new SenderDto{
                        Recipients = new List<MailUserDataDto>() {
                            new MailUserDataDto(){
                                Name = order_header.Orderer,
                                Email = order_header.OrdererEmail,
                            }
                        },
                        Subject = $"【{Website.Title}】更新-物流編號通知單(訂單編號：{orderNo})",
                        Body = mailhtml,
                        Css = mailcss,
                    };

                    if (!string.IsNullOrEmpty(Website.ContactMail)) {
                        sendDto.Bcc.Add(new MailUserDataDto
                        {
                            Name = !string.IsNullOrEmpty(Website.Contact) ? Website.Contact : "客服信箱",
                            Email = Website.ContactMail,
                        });
                    }

                    var sendResult = await mailAppService.sendMail(sendDto, Website.Contact);

                    response = sendResult;
                }
                else throw new Exception("查無訂購資料");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            return response;
        }
        public async Task<ResponseMessageDto> ShipOrder(long ohid)
        {
            // 1. 先走完整的狀態變更管線（庫存、紅利、transaction 都在裡面）
            var statusResult = await UpdateStatus(new OrderUpdateStatusDto
            {
                Id = ohid,
                Status = OrderStatusEnum.已出貨,
                Memo = null,
                TrackingNumber = null
            });
            if (!statusResult.Success) return statusResult;   // 狀態失敗直接回報

            // 2. 狀態成功才寄信
            var mailResult = await SendNotificationMail(ohid);
            if (!mailResult.Success)
            {
                // 狀態已改成功、只有信失敗 → Success 仍為 true，用 Message 區分
                return new ResponseMessageDto
                {
                    Success = true,
                    Message = "MailFailed",
                    Error = mailResult.Error
                };
            }
            return mailResult;
        }
        public List<SelectDto> getOrderStatusLookup()
        {
            return EnumHelper.EnumToKeyValueList<OrderStatusEnum>();
        }
        public async Task<ResponseMessageDto> UpdateStatus(OrderUpdateStatusDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto();

            try
            {
                var webSiteId = await loginUserData.GetCommonWebsiteId();
                if (webSiteId == 0) throw new Exception("網站不存在");
                var order = await db.Order_Headers
                    .Where(e => e.Id == dto.Id && e.FK_WebsiteId == webSiteId)
                    .FirstOrDefaultAsync();

                if (order == null)
                    throw new Exception("訂單不存在");

                var oldStatus = order.State;
                var newStatus = dto.Status;

                ValidateCancelStatusChange(order, oldStatus, newStatus, dto.ForceCancel);

                // 狀態相同：已結案訂單先對帳紅利，再更新備註。
                if (oldStatus == newStatus)
                {
                    // 允許後台重新儲存已結案訂單時修復過去漏掉的紅利回補。
                    // OrderStateChange 內部會依 Refund RefKey 做冪等判斷。
                    if (IsClosedOrderStatusForBonus(newStatus))
                    {
                        response = await OrderStateChange(order.Id, (int)newStatus);
                        if (!response.Success)
                            throw new Exception(response.Message ?? response.Error ?? "訂單紅利回補檢查失敗。");
                    }

                    if (dto.Memo != null)
                    {
                        order.Memo = dto.Memo;
                        order.TrackingNumber = dto.TrackingNumber;
                        await loginUserData.SaveChanges(order);
                    }

                    response.Success = true;
                    await loginUserData.SetLogs(
                        JsonConvert.SerializeObject(dto),
                        JsonConvert.SerializeObject(response)
                    );
                    return response;
                }

                var strategy = db.Database.CreateExecutionStrategy();

                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await db.Database.BeginTransactionAsync();

                    // 1. 先做狀態本身處理：庫存、CompletedDate、取消信、State
                    response = await OrderStateChange(order.Id, (int)newStatus);

                    if (!response.Success)
                        throw new Exception(response.Message ?? response.Error ?? "訂單狀態更新失敗");

                    // 2. 重新取回訂單
                    order = await db.Order_Headers
                        .Where(e => e.Id == dto.Id && e.FK_WebsiteId == webSiteId)
                        .FirstOrDefaultAsync();

                    if (order == null)
                        throw new Exception("訂單不存在");

                    // 3. 更新 Memo
                    if (dto.Memo != null)
                        order.Memo = dto.Memo;

                    //4.更新物流編號
                    if (dto.TrackingNumber != null)
                        order.TrackingNumber = dto.TrackingNumber;

                    await loginUserData.SaveChanges(order);

                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                });

                response.Success = true;
                await loginUserData.SetLogs(
                    JsonConvert.SerializeObject(dto),
                    JsonConvert.SerializeObject(response)
                );
            }
            catch (Exception e)
            {
                response.Success = false;
                response.Error = e.Message;
            }

            return response;
        }

        public async Task<ResponseMessageDto> UpdateLogistics(OrderUpdateLogisticsDto dto)
        {
            ResponseMessageDto response = new ResponseMessageDto();

            try
            {
                var webSiteId = await loginUserData.GetCommonWebsiteId();
                if (webSiteId == 0) throw new Exception("網站不存在");
                var order = await db.Order_Headers
                    .Where(e => e.Id == dto.Id && e.FK_WebsiteId == webSiteId)
                    .FirstOrDefaultAsync();

                if (order == null)
                    throw new Exception("訂單不存在");

                //4.更新物流編號
                if (dto.TrackingNumber != null)
                    order.TrackingNumber = dto.TrackingNumber;

                await loginUserData.SaveChanges(order);

                response.Success = true;
                await loginUserData.SetLogs(
                    JsonConvert.SerializeObject(dto),
                    JsonConvert.SerializeObject(response)
                );

                await db.SaveChangesAsync();
            }
            catch (Exception e)
            {
                response.Success = false;
                response.Error = e.Message;
            }

            return response;
        }
        private void ValidateCancelStatusChange(
            Order_Header order,
            OrderStatusEnum oldStatus,
            OrderStatusEnum newStatus,
            bool forceCancel)
        {
            if (oldStatus == newStatus)
                return;

            if (newStatus != OrderStatusEnum.已取消)
                return;

            if (oldStatus == OrderStatusEnum.已取消)
                throw new Exception("該筆訂單已取消。");

            switch (oldStatus)
            {
                case OrderStatusEnum.待確認:
                case OrderStatusEnum.待付款:
                case OrderStatusEnum.付款失敗:
                case OrderStatusEnum.已付款:
                    return;

                case OrderStatusEnum.已出貨:
                    if (!forceCancel)
                        throw new Exception("訂單已出貨，無法由前台取消，請聯繫客服處理。");

                    return;

                case OrderStatusEnum.已完成:
                    if (!forceCancel)
                        throw new Exception("訂單已完成，無法由前台取消，請聯繫客服處理。");

                    if (order.CompletedDate == null)
                        throw new Exception("訂單缺少完成時間，無法判斷是否可取消。");

                    if (DateTime.Now > order.CompletedDate.Value.AddDays(7))
                        throw new Exception("訂單已完成超過 7 天，不允許取消或退刷。");

                    return;

                default:
                    throw new Exception("目前訂單狀態不可取消。");
            }
        }
        private async Task HandleOrderBonusStateChangeAsync(
            Order_Header order,
            OrderStatusEnum oldStatus,
            OrderStatusEnum newStatus)
        {
            if (oldStatus == newStatus)
                return;

            // 完成訂單：發放回饋紅利
            if (newStatus == OrderStatusEnum.已完成 && oldStatus != OrderStatusEnum.已完成)
            {
                await AddEarnBonusByOrderAsync(order);
                return;
            }

            // 取消 / 付款失敗 / 退貨 / 退款：退還已使用紅利
            if (IsClosedOrderStatusForBonus(newStatus))
            {
                await RefundUsedBonusByOrderAsync(order);

                // 已完成後才取消 / 退貨 / 退款：追回已發放回饋紅利
                if (oldStatus == OrderStatusEnum.已完成)
                {
                    await RevokeEarnBonusByOrderAsync(order);
                }
            }
        }
        private async Task AddEarnBonusByOrderAsync(Order_Header order)
        {
            var earnPoints = order.GetBonus ?? 0;

            if (earnPoints <= 0)
                return;

            var result = await bonusManagementAppService.SaveTransaction(new CreateUserTransactionDto
            {
                IsSendMail = false,
                TransactionOperation = "+",
                MemberUUID = new List<Guid> { order.FK_UUID },
                TransactionPoint = earnPoints,
                TransactionReason = $"完成訂單回饋紅利-訂單編號[{order.Id:D9}]",
                RefKey = order.Id,
                Type = BonusLogTypeEnum.Earn,
                EnableIdempotencyByRefKey = true
            });

            if (!result.Success)
                throw new Exception(result.Message ?? result.Error ?? "回饋紅利發送失敗。");
        }
        private async Task RefundUsedBonusByOrderAsync(Order_Header order)
        {
            var usedBonus = order.Bonus ?? 0;
            if (usedBonus <= 0)
                return;
            var result = await bonusManagementAppService.RefundRedeemByOrderAsync(
                order.FK_UUID,
                order.Id,
                $"訂單取消退回紅利點數-訂單編號[{order.Id:D9}]"
            );

            if (!result.Success)
                throw new Exception(result.Message ?? result.Error ?? "訂單紅利退回失敗。");
        }
        private async Task RevokeEarnBonusByOrderAsync(Order_Header order)
        {
            var earnPoints = order.GetBonus ?? 0;

            if (earnPoints <= 0)
                return;

            var result = await bonusManagementAppService.RevokeEarnByOrderAsync(
                order.FK_UUID,
                order.Id,
                $"訂單退貨追回回饋紅利-訂單編號[{order.Id:D9}]"
            );

            if (!result.Success)
                throw new Exception(result.Message ?? result.Error ?? "訂單回饋紅利追回失敗。");
        }
        public async Task<List<MemberOrderDto>> GetMemberOrder(Guid UUID)
        {
            List<MemberOrderDto> output = new List<MemberOrderDto>();

            try
            {
                output = await db.Order_Headers
                    .Where(oh => oh.FK_UUID == UUID && !oh.IsTemp)
                    .OrderByDescending(oh => oh.CreationTime)
                    .Select(oh => new
                    {
                        oh.Id,
                        oh.CreationTime,
                        Payment = oh.PaymentType.Title,
                        oh.Subtotal,
                        oh.State,
                        OrderBonus = oh.Bonus ?? 0,
                        ProductBonus = oh.Order_Details
                            .Where(od => od.ShoppingCart != null)
                            .Sum(od => (od.ShoppingCart.Bonus ?? 0) * od.ShoppingCart.Quantity)
                    })
                    .Take(3)
                    .Select(x => new MemberOrderDto()
                    {
                        Id = x.Id,
                        OrderDate = x.CreationTime.ToString("g"),
                        Payment = x.Payment ?? "",
                        OrderTotal = (
                            x.Subtotal > 0 && (x.OrderBonus + x.ProductBonus) > 0
                                ? $"{x.Subtotal.ToString("N0")}\n紅利：{(x.OrderBonus + x.ProductBonus).ToString("N0")}"
                                : x.Subtotal > 0
                                    ? x.Subtotal.ToString("N0")
                                    : (x.OrderBonus + x.ProductBonus) > 0
                                        ? $"紅利：{(x.OrderBonus + x.ProductBonus).ToString("N0")}"
                                        : "0"
                        ),
                        Status = x.State.ToString(),
                    })
                    .ToListAsync();
                output = output.OrderBy(e => e.Id).ToList();
            }
            catch (Exception e)
            {
            }

            return output;
        }
        public async Task<ResponseMessageDto> PaySuccessMailSend(long ohid, DateTime date)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                long WebsiteID = configuration.GetValue<long>("WebConfig:SiteId") == 0 ? await loginUserData.GetWebsiteId() : configuration.GetValue<long>("WebConfig:SiteId");
                var Website = await db.Websites.Where(e => e.Id == WebsiteID).FirstOrDefaultAsync();
                var order_header = await db.Order_Headers.Where(e => e.Id == ohid).FirstOrDefaultAsync();

                if (order_header != null)
                {
                    var PaymentType = await db.PaymentTypes.Where(e => e.Id == order_header.Payment).FirstOrDefaultAsync();
                    var ThirdParty = await db.ThirdParties.Where(e => e.Id == PaymentType.FK_ThirdPartyId).FirstOrDefaultAsync();
                    var Payment = PaymentType?.Title ?? "";
                    var ThirdParty_Content = "";
                    switch (ThirdParty?.Id)
                    {
                        case 1:
                            Payment = "ATM轉帳";
                            ThirdParty_Content = $"<div>感謝您使用<span class='text-bold' style='margin: 0px 5px;'>{Payment}</span>方式進行付款</div>";
                            break;
                        case 2:
                            if (PaymentType?.Code == "PchomePayCARD")
                            {
                                Payment = "信用卡一次付清(信用卡)";
                            }
                            else if (PaymentType?.Code?.StartsWith("PchomePayInstallment") ?? false)
                            {
                                Payment += "(信用卡)";
                            }
                            ThirdParty_Content = $"<div>感謝您使用<span class='text-bold' style='margin: 0px 5px;'>{ThirdParty?.Title ?? ""}</span>平台進行付款</div>";
                            break;
                        case 3:
                            ThirdParty_Content = $"<div>感謝您使用<span class='text-bold' style='margin: 0px 5px;'>{ThirdParty?.Title.Replace(" ", "") ?? ""}</span>平台進行付款</div>";
                            break;
                    }

                    var mailhtml = $@"<div class='text-size1'><h2 class='text-red'>親愛的會員，您好！</h2>
                                                            <br/>
                                                             <div>您於【{Website?.Title ?? ""}】進行了{Payment}交易，以下為您的付款完成資訊：</div>
                                                            <br/>
                                                            <table>
                                                                <tbody>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>商店訂單編號</td>
                                                                        <td>{("000000000" + order_header.Id).Substring((order_header.Id.ToString()).Length)}</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>{ThirdParty?.Title.Replace(" ", "") ?? ""}交易序號</td>
                                                                        <td>{order_header.TransactionId}</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>訂單金額</td>
                                                                        <td>{(order_header.Freight + order_header.Subtotal).ToString("$#,##0")}</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>支付方式</td>
                                                                        <td>{Payment}</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>付款結果</td>
                                                                        <td>付款成功</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>付款完成日期</td>
                                                                        <td>{date.ToString("yyyy/MM/dd HH:mm")}</td>
                                                                    </tr>
                                                                </tbody>
                                                            </table>
                                                            <br/>
                                                             {ThirdParty_Content}
                                                             <div class='text-bold text-red'>貼心提醒：若欲詢問如商品資訊、商品出貨進度或退貨退款問題，請您與原訂購商店/網站聯繫。</div>
                                                            <br/>
                                                             <div class='text-bold text-red'>以上為您實際付款資訊，若您接獲自稱商店通知交易有「信用卡誤設分期付款」或「連續扣款」或「中獎通知」或「需加入LINE等社群帳號要求核對資料」等問題，皆為詐騙手法，請小心勿受騙上當，以免被有心詐騙者利用。</div>
                                                            <br/>
                                                             <hr/>
                                                             <div class='text-bold text-red'>提醒您：此封『付款完成通知』為系統發出，請勿直接回覆。</div>
                                                             <div class='text-bold text-red'>客服人員均不會要求消費者更改帳號或要求以ATM重新轉帳匯款。</div>
                                                             <div class='text-bold text-red'>若有上述情形，請立即撥打165防詐騙專線查詢。</div>
                                                             <hr/>
                                                        </div>";
                    var mailcss = "*{ font-family: sans-serif; } .text-size1{ font-size: 1rem; } .text-bold {  font-weight: bold; } .text-red {  color: red; } table { border-collapse: collapse; border: 2px solid #8c8c8c; letter-spacing: 1px; width: 600px; margin: 1rem 0 1rem 0; } th,td { border: 1px solid #a0a0a0; padding: 8px 10px; }";

                    if (ThirdParty?.Id == 2 && (PaymentType?.Code == "PchomePayCARD" || (PaymentType?.Code?.StartsWith("PchomePayInstallment") ?? false))) Payment = "信用卡付款";

                    var sedResult = await mailAppService.sendMail(new SenderDto
                    {
                        Recipients = new List<MailUserDataDto>(){
                                        new MailUserDataDto()
                                        {
                                            Name = order_header.Orderer,
                                            Email = order_header.OrdererEmail,
                                        }
                                    },
                        Subject = $"【{Website.Title}】付款完成通知信({Payment})",
                        Body = mailhtml,
                        Css = mailcss,
                    }, Website.Contact);

                    response = sedResult;
                    if (!response.Success)
                        await WriteOrderMailFailureLogAsync("PaySuccessMailFail", ohid, response);
                }
                else throw new Exception("查無訂購資料");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
                await WriteOrderMailFailureLogAsync("PaySuccessMailException", ohid, response, ex);
            }
            return response;
        }
        public async Task<ResponseMessageDto> PaidOrderConflictMailSend(long ohid, string merchantTradeNo)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var websiteId = configuration.GetValue<long>("WebConfig:SiteId");
                var website = await db.Websites.Where(e => e.Id == websiteId).FirstOrDefaultAsync();

                if (string.IsNullOrEmpty(website?.ContactMail))
                    throw new Exception("網站未設定客服信箱，無法寄送付款異常通知");

                var orderNo = ohid.ToString("D9");
                var mailhtml = $@"<div>訂單 {orderNo} 收到綠界付款成功通知，但訂單目前的狀態無法改為已付款（可能已取消）。</div>
                                  <div>綠界特店交易編號：{merchantTradeNo}</div>
                                  <div>請盡快確認訂單，並聯繫客人與綠界處理取消分期或退款。</div>";

                response = await mailAppService.sendMail(new SenderDto
                {
                    Recipients = new List<MailUserDataDto>()
                    {
                        new MailUserDataDto()
                        {
                            Name = !string.IsNullOrEmpty(website.Contact) ? website.Contact : "客服信箱",
                            Email = website.ContactMail,
                        }
                    },
                    Subject = $"【{website.Title}】付款與訂單狀態不一致(訂單編號：{orderNo})",
                    Body = mailhtml,
                    Css = "*{ font-family: sans-serif; }",
                }, website.Contact);

                if (!response.Success)
                    await WriteOrderMailFailureLogAsync("PaidOrderConflictMailFail", ohid, response);
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
                await WriteOrderMailFailureLogAsync("PaidOrderConflictMailException", ohid, response, ex);
            }
            return response;
        }
        public async Task<ResponseMessageDto> PayFailMailSend(long ohid, DateTime date)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            return response;
        }
        public async Task<ResponseMessageDto> CancelOrderMailSend(long ohid, DateTime date)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                long WebsiteID = configuration.GetValue<long>("WebConfig:SiteId") == 0 ? await loginUserData.GetWebsiteId() : configuration.GetValue<long>("WebConfig:SiteId");
                var Website = await db.Websites.Where(e => e.Id == WebsiteID).FirstOrDefaultAsync();
                var order_header = await db.Order_Headers.Where(e => e.Id == ohid).FirstOrDefaultAsync();

                if (order_header != null)
                {
                    var PaymentType = await db.PaymentTypes.Where(e => e.Id == order_header.Payment).FirstOrDefaultAsync();
                    var ThirdParty = await db.ThirdParties.Where(e => e.Id == PaymentType.FK_ThirdPartyId).FirstOrDefaultAsync();
                    var Payment = PaymentType?.Title ?? "";

                    var RefundTransactionId = "";
                    var AmountTitle = "訂單金額";
                    var Remind = "";
                    var MailTitle = "取消訂單通知";
                    if (PaymentType.Id == 1) Remind = "如有貨款需退回，請您與原訂購商店/網站聯繫。";
                    else if (order_header.refundTransactionId != null)
                    {
                        RefundTransactionId = $@"<tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>{ThirdParty?.Title.Replace(" ", "") ?? ""}退款序號</td>
                                                                        <td>{order_header.refundTransactionId}</td>
                                                                    </tr>";
                        AmountTitle = "退款金額";
                        Remind = "若欲詢問退貨退款相關問題，請您與原訂購商店/網站聯繫。";
                        var refundWorkDay = IsECPayApplePayPayment(PaymentType) && PaymentType.RefundWorkDay < 0
                            ? 21
                            : PaymentType.RefundWorkDay;
                        var RefundText = refundWorkDay < 0 ? "如有貨款需退回，請您與原訂購商店/網站聯繫。" : refundWorkDay == 0 ? $"貨款將即時退回，{Remind}" : $"貨款將在{refundWorkDay}個工作天內退回，{Remind}";
                        Remind = $"<div class='text-bold text-red'>貼心提醒：{RefundText}</div>";
                        MailTitle = "退款通知";
                    }

                    var DetailsTable = @"<table>
                                                                <tbody>
                                                                <tr class='text-bold' style='text-align: center; background-color: #F2F2F2;'>
                                                                     <td scope='col' colspan='2' class='text-center'>購物明細</td>
                                                                     <td scope='col' class='text-center'>規格</td>
                                                                     <td scope='col' class='text-center'>單價</td>
                                                                     <td scope='col' class='text-center'>數量</td>
                                                                     <td scope='col' class='text-center'>小計</td>
                                                                 </tr>";
                    var order_details = await GetOrderDetails(ohid);
                    foreach (var data in order_details)
                    {
                        var Specification = data.S1Title != "" ? data.S2Title != "" ? $"{data.S1Title}、{data.S2Title}" : data.S1Title : "";
                        var productTitle = System.Net.WebUtility.HtmlEncode(data.Title);
                        var parentLabel = string.IsNullOrWhiteSpace(data.AdditionalParentLabel)
                            ? "本筆訂單"
                            : data.AdditionalParentLabel.Trim();
                        var additionalLabel = "";

                        if (data.IsAdditional)
                        {
                            additionalLabel = string.Equals(parentLabel, "本筆訂單", StringComparison.Ordinal)
                                ? "<span style='color:#c62828;font-weight:bold;'>【訂單加價購／贈品】</span> "
                                : $"<span style='color:#c62828;font-weight:bold;'>【加價購／贈品】</span> {productTitle}<br/><small>隨 {System.Net.WebUtility.HtmlEncode(parentLabel)} 一併結帳</small>";

                            if (!string.Equals(parentLabel, "本筆訂單", StringComparison.Ordinal))
                                productTitle = "";
                        }

                        DetailsTable += $"<tr>" +
                                                        $"<td colspan='2'>{additionalLabel}{productTitle}</td>" +
                                                        $"<td style='text-align: center;'>{Specification}</td>" +
                                                        $"<td style='text-align: right;'>{(
                                                            data.Price > 0 ?
                                                                data.BonusPrice != null && data.BonusPrice > 0 ?
                                                                    data.Price.ToString("$#,##0") + $"{data.BonusPrice.Value.ToString("Ⓟ#,##0")}" :
                                                                    data.Price.ToString("$#,##0") :
                                                                data.BonusPrice != null && data.BonusPrice > 0 ?
                                                                    $"{data.BonusPrice.Value.ToString("Ⓟ#,##0")}" : 0
                                                        )}</td>" +
                                                        $"<td style='text-align: center;'>{data.Quantity}</td>" +
                                                        $"<td style='text-align: right;'>{(
                                                            data.Price > 0 ?
                                                                data.BonusPrice != null && data.BonusPrice > 0 ?
                                                                    (data.Price * data.Quantity).ToString("$#,##0") + $"{(data.BonusPrice * data.Quantity).Value.ToString("Ⓟ#,##0")}" :
                                                                    (data.Price * data.Quantity).ToString("$#,##0") :
                                                                data.BonusPrice != null && data.BonusPrice > 0 ?
                                                                    $"{(data.BonusPrice * data.Quantity).Value.ToString("Ⓟ#,##0")}" : 0
                                                        )}</td>" +
                                                        $"</tr>";
                    }
                    DetailsTable += "</tbody></table>";

                    var productAmount = order_details.Sum(x => x.Price * x.Quantity);
                    var productBonus = order_details.Sum(x => (x.BonusPrice ?? 0) * x.Quantity);
                    var totalBonus = order_header.Bonus ?? 0;
                    var redeemBonus = Math.Max(totalBonus - productBonus, 0);
                    var discountAmount = order_header.Discount ?? 0;
                    var SummaryTable = $@"<table>
                        <tbody>
                            <tr>
                                <td colspan='6' style='text-align:right;font-weight:bold;'>商品金額　{productAmount.ToString("$#,##0")}</td>
                            </tr>
                            {BuildEligibleProductAmountMailRow(order_header.DiscountBreakdownJson, productAmount)}
                            {(discountAmount > 0 && ShouldShowDiscountTotal(order_header.DiscountBreakdownJson)
                                ? $"<tr><td colspan='6' style='text-align:right;font-weight:bold;'>活動折扣　-{discountAmount.ToString("$#,##0")}</td></tr>"
                                : "")}
                            {BuildDiscountBreakdownMailRows(order_header.DiscountBreakdownJson)}
                            {(redeemBonus > 0
                                ? $"<tr><td colspan='6' style='text-align:right;font-weight:bold;'>紅利折抵　-{redeemBonus.ToString("#,##0")}點</td></tr>"
                                : "")}
                            <tr>
                                <td colspan='6' style='text-align:right;font-weight:bold;'>運費　{order_header.Freight.ToString("$#,##0")}</td>
                            </tr>
                            <tr>
                                <td colspan='6' style='text-align:right;font-weight:bold;'>總計　{(order_header.Freight + order_header.Subtotal).ToString("$#,##0")}</td>
                            </tr>
                        </tbody>
                    </table>";

                    var mailhtml = $@"<div class='text-size1'><h2 class='text-red'>親愛的會員，您好！</h2>
                                                            <br/>
                                                             <div>您於【{Website?.Title ?? ""}】有筆訂單已取消，以下為取消訂單資訊：</div>
                                                            <br/>
                                                            <table>
                                                                <tbody>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>商店訂單編號</td>
                                                                        <td>{("000000000" + order_header.Id).Substring((order_header.Id.ToString()).Length)}</td>
                                                                    </tr>
                                                                    {RefundTransactionId}
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>{AmountTitle}</td>
                                                                        <td>{(order_header.Freight + order_header.Subtotal).ToString("$#,##0")}</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>支付方式</td>
                                                                        <td>{Payment}</td>
                                                                    </tr>
                                                                    <tr>
                                                                        <td scope='row' class='text-bold' style='text-align: center; background-color: #F2F2F2;'>取消訂單日期</td>
                                                                        <td>{date.ToString("yyyy/MM/dd HH:mm")}</td>
                                                                    </tr>
                                                                </tbody>
                                                            </table>
                                                            <br/>
                                                            {DetailsTable}
                                                            {SummaryTable}
                                                            <br/>
                                                             {Remind}
                                                            <br/>
                                                             <hr/>
                                                             <div class='text-bold text-red'>提醒您：此封『{MailTitle}』為系統發出，請勿直接回覆。</div>
                                                             <div class='text-bold text-red'>客服人員均不會要求消費者更改帳號或要求以ATM重新轉帳匯款。</div>
                                                             <div class='text-bold text-red'>若有上述情形，請立即撥打165防詐騙專線查詢。</div>
                                                             <hr/>
                                                        </div>";
                    var mailcss = "*{ font-family: sans-serif; } .text-bold {  font-weight: bold; } .text-red {  color: red; } table { border-collapse: collapse; border: 2px solid #8c8c8c; letter-spacing: 1px; width: 600px; margin: 1rem 0 1rem 0; } th,td { border: 1px solid #a0a0a0; padding: 8px 10px; }";

                    var sedResult = await mailAppService.sendMail(new SenderDto
                    {
                        Recipients = new List<MailUserDataDto>(){
                                        new MailUserDataDto()
                                        {
                                            Name = order_header.Orderer,
                                            Email = order_header.OrdererEmail,
                                        }
                                    },
                        Subject = $"【{Website.Title}】{MailTitle}信",
                        Body = mailhtml,
                        Css = mailcss,
                    }, Website.Contact);

                    response = sedResult;
                    if (!response.Success)
                        await WriteOrderMailFailureLogAsync("CancelOrderMailFail", ohid, response);
                }
                else throw new Exception("查無訂購資料");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
                await WriteOrderMailFailureLogAsync("CancelOrderMailException", ohid, response, ex);
            }
            return response;
        }
        public async Task<ResponseMessageDto> CheckECPayExpiredOrders(bool isuser)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            ECPayThirdPartyDataDto ThirdPartyData = new ECPayThirdPartyDataDto();

            try
            {
                DateTime DateTimeNow = DateTime.Now;
                var WebsiteID = configuration.GetValue<long>("WebConfig:SiteId");
                if (WebsiteID == 0) WebsiteID = await loginUserData.GetWebsiteId();
                Guid UUID = await tokenAppService.GetUUID();

                var thirdPartyKeypairValues = await (from tpkv in db.ThirdPartyKeypairValues
                                                     join tpk in db.ThirdPartyKeypairs on tpkv.FK_ThirdPartyKeypairId equals tpk.Id
                                                     join tp in db.ThirdParties on tpk.FK_TPid equals tp.Id
                                                     where tp.Title == "綠界支付"
                                                     where tpkv.FK_WebsiteId == WebsiteID
                                                     select new KeyValueDto() { Key = tpk.Code, Value = tpkv.Value }).ToListAsync();

                if (!thirdPartyKeypairValues.Any()) throw new Exception("查無ThirdParty資料");

                var thirdPartyDict = thirdPartyKeypairValues.ToDictionary(e => e.Key, e => e.Value);
                ThirdPartyData.MerchantID = thirdPartyDict.GetValueOrDefault("MerchantID") ?? throw new Exception("商家未確實設置綠界支付資料");
                ThirdPartyData.PlatformID = thirdPartyDict.GetValueOrDefault("PlatformID") ?? "";
                ThirdPartyData.HashKey = thirdPartyDict.GetValueOrDefault("HashKey") ?? throw new Exception("商家未確實設置綠界支付資料");
                ThirdPartyData.HashIV = thirdPartyDict.GetValueOrDefault("HashIV") ?? throw new Exception("商家未確實設置綠界支付資料");

                ThirdPartyData.ExpireDate = thirdPartyDict.GetValueOrDefault("ExpireDate") ?? "";
                double expireDate = GetExpireDate(ThirdPartyData.ExpireDate, 3, 1, 60);

                ThirdPartyData.StoreExpireDate_CVS = thirdPartyDict.GetValueOrDefault("StoreExpireDate_CVS") ?? "";
                double storeExpireCVS = GetExpireDate(ThirdPartyData.StoreExpireDate_CVS, 7, 1, 30);

                ThirdPartyData.StoreExpireDate_Barcode = thirdPartyDict.GetValueOrDefault("StoreExpireDate_Barcode") ?? "";
                double storeExpireBarcode = GetExpireDate(ThirdPartyData.StoreExpireDate_Barcode, 7, 1, 30);

                var payments = new List<long>([21, 22, 23]);
                var query = db.Order_Headers.Where(e => e.FK_WebsiteId == WebsiteID && payments.Contains(e.Payment) && e.State == OrderStatusEnum.待付款 && !e.IsTemp);
                if (isuser) query = query.Where(e => e.FK_UUID == UUID);
                List<Order_Header> order_Headers = await query.ToListAsync();
                foreach (var order in order_Headers)
                {
                    var shouldFail = false;

                    switch (order.Payment)
                    {
                        case 21:
                            shouldFail = DateTimeNow > order.CreationTime.AddDays(expireDate).AddHours(1);
                            break;

                        case 22:
                            shouldFail = DateTimeNow > order.CreationTime.AddDays(storeExpireBarcode + 2).AddHours(1);
                            break;

                        case 23:
                            shouldFail = DateTimeNow > order.CreationTime.AddDays(storeExpireCVS).AddHours(1);
                            break;
                    }

                    if (!shouldFail)
                        continue;

                    var changeResult = await OrderStateChange(order.Id, (int)OrderStatusEnum.付款失敗);

                    if (!changeResult.Success)
                        throw new Exception(changeResult.Message ?? changeResult.Error ?? "逾期訂單狀態更新失敗。");

                }
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }
            return response;
        }
        private int GetExpireDate(string value, int defaultValue, int min, int max)
        {
            if (string.IsNullOrEmpty(value)) return defaultValue;
            if (!int.TryParse(value, out var parsed)) return defaultValue;
            return Math.Clamp(parsed, min, max);
        }
        public async Task<ResponseMessageDto> GetForPaymentAsync(long ohid, bool isTemp = false)
        {
            ResponseMessageDto response = new ResponseMessageDto();

            try
            {
                var websiteId = await loginUserData.GetCommonWebsiteId();

                var canPayStates = new List<OrderStatusEnum>
                {
                    OrderStatusEnum.待確認,
                    OrderStatusEnum.待付款,
                    OrderStatusEnum.付款失敗
                };

                var order = await db.Order_Headers
                    .AsNoTracking()
                    .Where(o =>
                        o.Id == ohid &&
                        o.FK_WebsiteId == websiteId &&
                        canPayStates.Contains(o.State))
                    .Select(x => new
                    {
                        x.Id,
                        x.IsTemp,
                        OrderNo = x.Id.ToString("D9"),
                        PaymentTime = DateTime.Now,
                        ProductAmount = x.Subtotal,
                        ShippingFee = x.Freight,
                        UseBonusAmount = x.Bonus ?? 0,
                        CouponDiscount = 0m,
                        Discount = x.Discount ?? 0
                    })
                    .FirstOrDefaultAsync();

                if (order == null)
                    throw new Exception("查無訂單資料或訂單狀態不正確");

                if (order.IsTemp && !isTemp)
                    throw new Exception("暫存訂單不可使用一般付款檢查流程");

                if (!order.IsTemp && isTemp)
                    throw new Exception("正式訂單不可使用暫存付款檢查流程");

                var payData = new PayOrderData
                {
                    OrderId = order.OrderNo,
                    PaymentTime = order.PaymentTime,
                    Currency = "TWD"
                };

                if (order.IsTemp)
                {
                    var amount = order.ProductAmount + order.ShippingFee;

                    if (amount <= 0)
                        throw new Exception("暫存訂單付款金額不可小於等於 0");

                    payData.Items.Add(new PayOrderItem
                    {
                        ItemId = "temp-order",
                        Name = "訂單金額",
                        Quantity = 1,
                        OriginalUnitPrice = amount,
                        OriginalLineAmount = amount,
                        PayUnitPrice = ToPaymentAmount(amount),
                        PayLineAmount = ToPaymentAmount(amount),
                        IsShipping = false
                    });

                    payData.PayableAmount = payData.Items.Sum(x => x.PayLineAmount);

                    response.Object = payData;
                    response.Success = true;
                    return response;
                }

                var Website = await db.Websites
                    .Where(e => e.Id == websiteId)
                    .FirstOrDefaultAsync();

                var details = await db.Order_Details
                    .AsNoTracking()
                    .Where(x => x.FK_OId == ohid && !x.IsDeleted)
                    .Select(x => new
                    {
                        DetailId = x.Id,
                        CartId = x.ShoppingCart != null ? x.ShoppingCart.Id : 0,

                        ProductId = x.ShoppingCart != null
                            ? x.ShoppingCart.ProductId ?? 0
                            : 0,

                        ProductName =
                            x.ShoppingCart != null &&
                            !string.IsNullOrWhiteSpace(x.ShoppingCart.ProdName)
                                ? x.ShoppingCart.ProdName
                                : null,

                        Quantity = x.ShoppingCart != null
                            ? x.ShoppingCart.Quantity
                            : 0,

                        UnitPrice = x.ShoppingCart != null
                            ? x.ShoppingCart.Price
                            : 0m,

                        // ★ 新增：商品本身需要的紅利點數
                        BonusPrice = x.ShoppingCart != null
                            ? x.ShoppingCart.Bonus ?? 0
                            : 0
                    })
                    .ToListAsync();

                if (!details.Any())
                    throw new Exception("查無訂單明細資料");

                var prodIds = details
                    .Select(x => x.ProductId)
                    .Where(x => x > 0)
                    .Distinct()
                    .ToList();

                var prodImages = await fileUploadAppService.getImgsFiles(new FileGetImgsInputDto
                {
                    Sid = prodIds,
                    Size = 3,
                    Type = (int)FileBindTypeEnum.產品
                });

                foreach (var detail in details)
                {
                    if (detail.Quantity <= 0)
                        throw new Exception($"明細 {detail.DetailId} 數量不可小於等於 0");

                    if (detail.UnitPrice < 0)
                        throw new Exception($"明細 {detail.DetailId} 單價不可小於 0");

                    var productName = string.IsNullOrWhiteSpace(detail.ProductName)
                        ? $"商品#{detail.CartId}"
                        : detail.ProductName;

                    decimal originalLineAmount = detail.UnitPrice * detail.Quantity;

                    var imgUrl = prodImages.FirstOrDefault(x => x.Sid == detail.ProductId)?.Link ?? "";
                    if (string.IsNullOrEmpty(imgUrl) || Website == null)
                        imgUrl = null;
                    else
                        imgUrl = $"{Website.DefaultUrl}{imgUrl}";

                    payData.Items.Add(new PayOrderItem
                    {
                        ItemId = detail.ProductId.ToString(),
                        Name = productName,
                        Quantity = detail.Quantity,
                        OriginalUnitPrice = detail.UnitPrice,
                        OriginalLineAmount = originalLineAmount,
                        PayUnitPrice = ToPaymentAmount(detail.UnitPrice),
                        PayLineAmount = ToPaymentAmount(originalLineAmount),
                        ImageUrl = imgUrl,
                        IsShipping = false
                    });
                }

                decimal shippingFee = order.ShippingFee;
                if (shippingFee > 0)
                {
                    payData.Items.Add(new PayOrderItem
                    {
                        ItemId = "shipping",
                        Name = "運費",
                        Quantity = 1,
                        OriginalUnitPrice = shippingFee,
                        OriginalLineAmount = shippingFee,
                        PayUnitPrice = ToPaymentAmount(shippingFee),
                        PayLineAmount = ToPaymentAmount(shippingFee),
                        IsShipping = true
                    });
                }

                int totalAdjustment = 0;

                int productBonus = details.Sum(x =>
                    (int)Math.Round(
                        Convert.ToDecimal(x.BonusPrice) * x.Quantity,
                        MidpointRounding.AwayFromZero
                    )
                );

                int redeemBonus = Math.Max(
                    order.UseBonusAmount - productBonus,
                    0
                );

                if (productBonus > order.UseBonusAmount)
                {
                    throw new Exception(
                        $"訂單紅利資料異常，" +
                        $"訂單使用紅利：{order.UseBonusAmount}，" +
                        $"商品紅利：{productBonus}"
                    );
                }

                if (redeemBonus > 0)
                {
                    payData.Adjustments.Add(new PayOrderAdjustment
                    {
                        Type = "Bonus",
                        Name = "紅利折抵",
                        Amount = redeemBonus
                    });

                    totalAdjustment += redeemBonus;
                }

                if (order.CouponDiscount > 0)
                {
                    int coupon = (int)Math.Round(order.CouponDiscount, MidpointRounding.AwayFromZero);

                    payData.Adjustments.Add(new PayOrderAdjustment
                    {
                        Type = "Coupon",
                        Name = "優惠券折抵",
                        Amount = coupon
                    });

                    totalAdjustment += coupon;
                }

                if (order.Discount > 0)
                {
                    int discount = (int)Math.Round(order.Discount, MidpointRounding.AwayFromZero);

                    payData.Adjustments.Add(new PayOrderAdjustment
                    {
                        Type = "Discount",
                        Name = "訂單折抵",
                        Amount = discount
                    });

                    totalAdjustment += discount;
                }

                var targetItems = payData.Items
                    .Where(x => !x.IsShipping && x.PayLineAmount > 0)
                    .ToList();

                int goodsTotal = targetItems.Sum(x => x.PayLineAmount);

                if (totalAdjustment > goodsTotal)
                    throw new Exception("折抵金額不可大於商品總額");

                if (totalAdjustment > 0)
                {
                    int allocated = 0;

                    for (int i = 0; i < targetItems.Count; i++)
                    {
                        var item = targetItems[i];

                        int share = i == targetItems.Count - 1
                            ? totalAdjustment - allocated
                            : (int)Math.Floor((decimal)totalAdjustment * item.PayLineAmount / goodsTotal);

                        if (i != targetItems.Count - 1)
                            allocated += share;

                        item.PayLineAmount -= share;

                        if (item.PayLineAmount < 0)
                            item.PayLineAmount = 0;
                    }
                }

                payData.Items = NormalizePayItems(payData.Items);
                payData.PayableAmount = payData.Items.Sum(x => x.PayLineAmount);

                var expectedPayableAmount = (int)Math.Round(
                    order.ProductAmount + order.ShippingFee,
                    MidpointRounding.AwayFromZero
                );

                if (payData.PayableAmount != expectedPayableAmount)
                {
                    throw new Exception(
                        $"付款金額不一致，訂單應付金額：{expectedPayableAmount}，付款明細金額：{payData.PayableAmount}"
                    );
                }

                response.Object = payData;
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }

            return response;
        }
        public async Task<ResponseMessageDto> GetForRefundAsync(long ohid)
        {
            var response = new ResponseMessageDto();

            try
            {
                var websiteId = await loginUserData.GetCommonWebsiteId();

                var canRefundStates = new List<OrderStatusEnum>
                {
                    OrderStatusEnum.已付款,
                    OrderStatusEnum.已出貨,
                    OrderStatusEnum.已完成
                };

                var order = await db.Order_Headers
                    .AsNoTracking()
                    .Where(o =>
                        o.Id == ohid &&
                        o.FK_WebsiteId == websiteId &&
                        !o.IsTemp &&
                        canRefundStates.Contains(o.State))
                    .Select(o => new
                    {
                        o.Id,
                        OrderNo = o.Id.ToString("D9"),
                        o.TransactionId,
                        o.Subtotal,
                        o.Freight,
                        o.refundTransactionId
                    })
                    .FirstOrDefaultAsync();

                if (order == null)
                    throw new Exception("查無可退款訂單資料或訂單狀態不允許退款");

                if (string.IsNullOrWhiteSpace(order.TransactionId))
                    throw new Exception("訂單缺少交易編號，無法退刷");

                if (!string.IsNullOrWhiteSpace(order.refundTransactionId))
                    throw new Exception("該筆訂單已有退款紀錄，請勿重複退刷");

                var refundAmount = ToPaymentAmount(order.Subtotal + order.Freight);

                if (refundAmount <= 0)
                    throw new Exception("退款金額不可小於等於 0");

                response.Object = new RefundOrderData
                {
                    OrderId = order.Id,
                    OrderNo = order.OrderNo,
                    TransactionId = order.TransactionId,
                    RefundAmount = refundAmount
                };

                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }

            return response;
        }
        private static int ToPaymentAmount(decimal amount)
        {
            return (int)Math.Round(amount, MidpointRounding.AwayFromZero);
        }
        private List<PayOrderItem> NormalizePayItems(List<PayOrderItem> items)
        {
            List<PayOrderItem> result = new List<PayOrderItem>();

            foreach (var item in items)
            {
                if (item.Quantity <= 0)
                    throw new Exception($"品項 {item.Name} 的數量不可小於等於 0");

                if (item.PayLineAmount < 0)
                    throw new Exception($"品項 {item.Name} 的支付金額不可小於 0");

                // 運費或單件商品，直接處理
                if (item.Quantity == 1)
                {
                    item.PayUnitPrice = item.PayLineAmount;
                    result.Add(item);
                    continue;
                }

                int basePrice = item.PayLineAmount / item.Quantity;
                int remainder = item.PayLineAmount % item.Quantity;

                // 可整除，維持一筆
                if (remainder == 0)
                {
                    item.PayUnitPrice = basePrice;
                    result.Add(item);
                    continue;
                }

                // 不可整除，拆成兩筆
                int lowQty = item.Quantity - remainder;
                int highQty = remainder;

                if (lowQty > 0)
                {
                    result.Add(new PayOrderItem
                    {
                        ItemId = item.ItemId,
                        Name = item.Name,
                        Quantity = lowQty,
                        OriginalUnitPrice = item.OriginalUnitPrice,
                        OriginalLineAmount = item.OriginalUnitPrice * lowQty,
                        PayUnitPrice = basePrice,
                        PayLineAmount = basePrice * lowQty,
                        IsShipping = item.IsShipping,
                        ImageUrl = item.ImageUrl
                    });
                }

                if (highQty > 0)
                {
                    result.Add(new PayOrderItem
                    {
                        ItemId = item.ItemId,
                        Name = item.Name,
                        Quantity = highQty,
                        OriginalUnitPrice = item.OriginalUnitPrice,
                        OriginalLineAmount = item.OriginalUnitPrice * highQty,
                        PayUnitPrice = basePrice + 1,
                        PayLineAmount = (basePrice + 1) * highQty,
                        IsShipping = item.IsShipping,
                        ImageUrl = item.ImageUrl
                    });
                }
            }

            return result;
        }
        private async Task<bool> CheckThirdPartyDataExits()
        {
            try
            {
                var WebsiteId = await loginUserData.GetCommonWebsiteId();

                var thirdPartyKeypairValues = await (from tpkv in db.ThirdPartyKeypairValues
                                                     join tpk in db.ThirdPartyKeypairs on tpkv.FK_ThirdPartyKeypairId equals tpk.Id
                                                     join tp in db.ThirdParties on tpk.FK_TPid equals tp.Id
                                                     where tp.Title == "綠界物流"
                                                     where tpkv.FK_WebsiteId == WebsiteId
                                                     select new KeyValueDto() { Key = tpk.Code, Value = tpkv.Value }).ToListAsync();

                if (!thirdPartyKeypairValues.Any()) throw new Exception("商家未確實設置綠界物流資料");

                var thirdPartyDict = thirdPartyKeypairValues.ToDictionary(e => e.Key, e => e.Value);

                var requiredKeys = new[] { "MerchantID", "HashKey", "HashIV" };

                if (requiredKeys.Any(key => string.IsNullOrWhiteSpace(thirdPartyDict.GetValueOrDefault(key)))) throw new Exception("商家未確實設置綠界物流資料");

                return true;
            }
            catch (Exception ex)
            {
                return false;
            }
        }
    }
}
