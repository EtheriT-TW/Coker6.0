using AutoMapper;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Application.Shared.Dto.enumType.ThirdParty;
using EtheriT.Coker.Application.Shared.Dto.Order;
using EtheriT.Coker.Application.Shared.Dto.ThirdParty.LinePayDto;
using EtheriT.Coker.Application.Shared.Order;
using EtheriT.Coker.Application.Shared.ThirdParty;
using EtheriT.Coker.Application.Webs.Dto;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static EtheriT.Coker.Application.Shared.Dto.ThirdParty.LinePayDto.LinePayRequestBodyDto;

namespace EtheriT.Coker.Application.ThirdParty
{
    public class LinePayAppService : ILinePayAppService
    {
        private readonly HttpClient ThirdPartyClient_Line;
        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly IConfiguration configuration;
        private readonly IOrderAppService orderAppService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IMapper mapper;
        private readonly LinePayDiagnostics diagnostics;
        private readonly LinePayApiClient api;
        public LinePayAppService(
            IHttpClientFactory httpClientFactory,
            CokerDbContext db,
            LoginUserData loginUserData,
            IConfiguration configuration,
            IOrderAppService orderAppService,
            IMapper mapper,
            IHttpContextAccessor httpContextAccessor,
            DbContextOptions<CokerDbContext> dbOptions,
            ILogger<LinePayAppService> logger
        )
        {
            ThirdPartyClient_Line = httpClientFactory.CreateClient("ThirdPartyClient_Line");
            this.db = db;
            this.loginUserData = loginUserData;
            this.configuration = configuration;
            this.orderAppService = orderAppService;
            this.mapper = mapper;
            this._httpContextAccessor = httpContextAccessor;
            diagnostics = new LinePayDiagnostics(dbOptions, logger);
            api = new LinePayApiClient(ThirdPartyClient_Line, diagnostics.WriteAsync);
        }
        public Task<ResponseMessageDto> LinePayRequest(long ohid) =>
            ObserveAsync("Request", ohid, null, null, flow => LinePayRequestCore(ohid, flow));
        public Task<IActionResult> LinePayConfirm(string transactionId, string orderId) =>
            ObserveCallbackAsync("ConfirmCallback", transactionId, orderId, flow => LinePayConfirmCore(transactionId, orderId, flow));
        public Task<ResponseMessageDto> LinePayConfirm(long ohid) =>
            ObserveAsync("ManualConfirm", ohid, null, null, flow => LinePayConfirmCore(ohid, flow));
        public Task<IActionResult> LinePayCancel(string transactionId, string orderId) =>
            ObserveCallbackAsync("CancelCallback", transactionId, orderId, flow => LinePayCancelCore(transactionId, orderId, flow));
        public Task<ResponseMessageDto> LinePayVoid(long ohid) =>
            ObserveAsync("Void", ohid, null, null, flow => LinePayVoidCore(ohid, flow));
        public Task<ResponseMessageDto> LinePayCheckPaymentStatus(long ohid) =>
            ObserveAsync("Check", ohid, null, null, flow => LinePayCheckPaymentStatusCore(ohid, flow));
        public Task<ResponseMessageDto> LinePayRefund(long ohid, int? refund) =>
            ObserveAsync("Refund", ohid, null, null, flow => LinePayRefundCore(ohid, refund, flow));
        public Task<ResponseMessageDto> LinePayRefundState(long ohid) =>
            ObserveAsync("PaymentDetails", ohid, null, null, flow => LinePayRefundStateCore(ohid, flow));
        public Task<ResponseMessageDto> LinePayPayCancelOrder(long ohid) =>
            ObserveAsync("CancelOrder", ohid, null, null, flow => LinePayPayCancelOrderCore(ohid, flow));

        private async Task<ResponseMessageDto> LinePayRequestCore(long ohid, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
            BindOrder(flow, ohdata);
            try
            {
                if (ohdata != null)
                {
                    LinePayRequestBodyDto RequestBody = await LinePayGetRequestBody(ohdata);

                    if (RequestBody != null)
                    {
                        flow.MerchantOrderId = RequestBody.orderId;
                        var RequestUri = "/v4/payments/request";
                        var linePayResponse = await SendAsync<LinePayRequestResponseDto>(flow, HttpMethod.Post, RequestUri, RequestBody);

                        if (linePayResponse.ReturnCode == "0000")
                        {
                            response.Success = true;
                            response.Message = linePayResponse.Info.PaymentUrl.Web;
                            ohdata.TransactionId = linePayResponse.Info.TransactionId;
                            if (ohdata.RepayTimes != null) ohdata.RepayDate = DateTime.Now;
                            ohdata.State = OrderStatusEnum.待確認;
                            flow.Phase = "SavingOrder";
                            db.SaveChanges();
                            flow.Phase = "OrderSaved";
                        }
                        else
                        {
                            response.Success = false;
                            response.Error = linePayResponse.ReturnCode;
                            response.Message = FormatError(linePayResponse);
                        }
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // Http 請求錯誤
                response.Message = $"Request failed: {ex.Message}";
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // 其他未知錯誤
                response.Message = $"Other Error: {ex.Message}";
            }
            if (!response.Success && ohdata != null && flow.ApiOutcome == "Rejected")
            {
                var temp_response = await ChangeOrderStateAsync(flow, ohdata.Id, (int)OrderStatusEnum.付款失敗);
                if (!temp_response.Success) response.Message += $"&{temp_response.Message}";
            }
            return response;
        }
        private async Task<IActionResult> LinePayConfirmCore(string transactionId, string orderId, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            LinePayConfirmResponseDto linePayResponse = new LinePayConfirmResponseDto();
            var WebsiteId = flow.SiteId;
            var Website = await db.Websites.Where(e => e.Id == WebsiteId).FirstOrDefaultAsync();
            var ohdata = await db.Order_Headers.Where(e => e.TransactionId == transactionId && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
            BindOrder(flow, ohdata);
            var ohidstr = "";
            try
            {
                if (ohdata != null)
                {
                    ohidstr = $"000000000{ohdata.Id}".Substring(ohdata.Id.ToString().Length);
                    if (ohdata.State == OrderStatusEnum.已付款)
                    {
                        await diagnostics.WriteAsync(flow, "AlreadyPaid");
                        return new LocalRedirectResult($"/{Website.OrgName}/ShoppingCar?{ohidstr}");
                    }
                    var paymentResult = await orderAppService.GetForPaymentAsync(ohdata.Id);
                    if (!paymentResult.Success)
                        throw new Exception(paymentResult.Message ?? "取得付款資料失敗");

                    var payData = paymentResult.Object as PayOrderData;
                    if (payData == null)
                        throw new Exception("付款資料格式錯誤");

                    var RequestUri = $"/v4/payments/{transactionId}/confirm";
                    LinePayConfirmRequestDto RequestBody = new LinePayConfirmRequestDto()
                    {
                        amount = payData.PayableAmount,
                        currency = "TWD",
                    };
                    linePayResponse = await SendAsync<LinePayConfirmResponseDto>(flow, HttpMethod.Post, RequestUri, RequestBody);

                    if (linePayResponse.ReturnCode == "0000")
                    {
                        ohdata.State = OrderStatusEnum.已付款;
                        flow.Phase = "SendingPaymentMail";
                        var send_mail = await orderAppService.PaySuccessMailSend(ohdata.Id, DateTime.Now);
                        await diagnostics.WriteAsync(flow, "PaymentMailResult", new { send_mail.Success }, !send_mail.Success);
                        flow.Phase = "SavingOrder";
                        db.SaveChanges();
                        flow.Phase = "OrderSaved";
                    }
                    else
                    {
                        response.Success = false;
                        await ChangeOrderStateAsync(flow,
                            ohdata.Id,
                            (int)OrderStatusEnum.付款失敗);
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                // Http 請求錯誤
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                // 其他未知錯誤
            }
            return new LocalRedirectResult($"/{Website.OrgName}/ShoppingCar?{ohidstr}");
        }
        private async Task<ResponseMessageDto> LinePayConfirmCore(long ohid, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            LinePayConfirmResponseDto linePayResponse = new LinePayConfirmResponseDto();
            var WebsiteId = flow.SiteId;
            var Website = await db.Websites.Where(e => e.Id == WebsiteId).FirstOrDefaultAsync();
            try
            {
                var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
                BindOrder(flow, ohdata);

                if (ohdata != null)
                {
                    if (ohdata.State == OrderStatusEnum.已付款)
                    {
                        await diagnostics.WriteAsync(flow, "AlreadyPaid");
                        return new ResponseMessageDto { Success = true, Message = "訂單已付款。" };
                    }
                    var paymentResult = await orderAppService.GetForPaymentAsync(ohdata.Id);
                    if (!paymentResult.Success)
                        throw new Exception(paymentResult.Message ?? "取得付款資料失敗");

                    var payData = paymentResult.Object as PayOrderData;
                    if (payData == null)
                        throw new Exception("付款資料格式錯誤");

                    var RequestUri = $"/v4/payments/{ohdata.TransactionId}/confirm";
                    LinePayConfirmRequestDto RequestBody = new LinePayConfirmRequestDto()
                    {
                        amount = payData.PayableAmount,
                        currency = "TWD",
                    };
                    response = new ResponseMessageDto();
                    linePayResponse = await SendAsync<LinePayConfirmResponseDto>(flow, HttpMethod.Post, RequestUri, RequestBody);

                    if (linePayResponse.ReturnCode == "0000")
                    {
                        ohdata.State = OrderStatusEnum.已付款;
                        flow.Phase = "SavingOrder";
                        db.SaveChanges();
                        flow.Phase = "OrderSaved";
                        response.Success = true;
                    }
                    else
                    {
                        var stateResponse = await ChangeOrderStateAsync(flow,
                            ohdata.Id,
                            (int)OrderStatusEnum.付款失敗);
                        if (!stateResponse.Success)
                            throw new Exception(stateResponse.Message ?? stateResponse.Error ?? "訂單付款失敗狀態更新失敗。");

                        response.Error = linePayResponse.ReturnCode;
                        response.Message = FormatError(linePayResponse);
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                response.Error = "Http Request Error";
                response.Message = ex.Message;
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                response.Error = "Other Error";
                response.Message = ex.Message;
            }
            return response;
        }
        private async Task<IActionResult> LinePayCancelCore(string transactionId, string orderId, LinePayOperation flow)
        {
            var WebsiteId = flow.SiteId;
            var Website = await db.Websites.Where(e => e.Id == WebsiteId).FirstOrDefaultAsync();
            var ohdata = await db.Order_Headers.Where(e => e.TransactionId == transactionId && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
            BindOrder(flow, ohdata);
            var ohidstr = "";
            try
            {
                if (ohdata != null)
                {
                    ohidstr = $"000000000{ohdata.Id}".Substring(ohdata.Id.ToString().Length);
                    ResponseMessageDto linePayResponse = await LinePayCheckPaymentStatusCore(ohdata.Id, flow);
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                // Http 請求錯誤
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                // 其他未知錯誤
            }
            return new LocalRedirectResult($"/{Website.OrgName}/ShoppingCar?{ohidstr}");
        }
        private async Task<ResponseMessageDto> LinePayVoidCore(long ohid, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
                BindOrder(flow, ohdata);

                if (ohdata != null && ohdata.State == OrderStatusEnum.待付款)
                {
                    object? RequestBody = null;

                    if (!string.IsNullOrWhiteSpace(ohdata.TransactionId))
                    {
                        var RequestUri = $"/v4/payments/authorizations/{ohdata.TransactionId}/void";

                        response = new ResponseMessageDto();
                        var linePayResponse = await SendAsync<LinePayResponseDto>(flow, HttpMethod.Post, RequestUri, RequestBody);

                        if (linePayResponse.ReturnCode == "0000")
                        {
                            response = await ChangeOrderStateAsync(flow,
                                ohdata.Id,
                                (int)OrderStatusEnum.已取消);
                        }
                        response.Error = linePayResponse.ReturnCode;
                        response.Message = FormatError(linePayResponse);
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // Http 請求錯誤
                response.Message = $"Request failed: {ex.Message}";
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // 其他未知錯誤
                response.Message = $"Other Error: {ex.Message}";
            }
            return response;
        }
        private async Task<ResponseMessageDto> LinePayCheckPaymentStatusCore(long ohid, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            LinePayResponseDto linePayResponse = new LinePayResponseDto();
            try
            {
                if (ohid > 0)
                {
                    var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
                    BindOrder(flow, ohdata);

                    if (ohdata != null)
                    {
                        var RequestUri = $"/v4/payments/requests/{ohdata.TransactionId}/check";
                        response = new ResponseMessageDto();
                        linePayResponse = await SendAsync<LinePayResponseDto>(flow, HttpMethod.Get, RequestUri);
                        response.Error = linePayResponse.ReturnCode;
                        switch (linePayResponse.ReturnCode)
                        {
                            case "0000":
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.待確認);
                                break;
                            case "0110":
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.待付款);
                                break;
                            case "0121":
                                response = await ChangeOrderStateAsync(flow, ohdata.Id, (int)OrderStatusEnum.已取消);
                                break;
                            case "0122":
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.付款失敗);
                                break;
                            case "0123":
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.已付款);
                                break;
                            default:
                                response.Success = false;
                                break;
                        }
                        if (response.Success)
                        {
                            response.Message = $"{(int)ohdata.State},{linePayResponse.ReturnMessage}";
                        }
                        else
                        {
                            response.Message = linePayResponse.ReturnCode == "1150"
                                ? "LINE Pay 查無此交易，請確認交易建立時與目前使用相同的 Sandbox/正式環境及 Channel。"
                                : FormatError(linePayResponse);
                        }
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // Http 請求錯誤
                response.Error = "Request failed";
                response.Message = $"{0},{ex.Message}";
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                response.Error = "Other Error";
                response.Message = $"{0},{ex.Message}";
            }
            return response;
        }
        private async Task<ResponseMessageDto> LinePayRefundCore(long ohid, int? refund, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
                BindOrder(flow, ohdata);

                if (ohdata != null)
                {
                    var RequestBody = refund.HasValue ? new { refundAmount = refund.Value } : (object)new { };

                    if (RequestBody != null)
                    {
                        var RequestUri = $"/v4/payments/{ohdata.TransactionId}/refund";
                        response = new ResponseMessageDto();
                        var linePayResponse = await SendAsync<LinePayRefundResponseDto>(flow, HttpMethod.Post, RequestUri, RequestBody);

                        if (linePayResponse.ReturnCode == "0000")
                        {
                            ohdata.refundTransactionId = linePayResponse.info.refundTransactionId;
                            ohdata.refundTransactionDate = linePayResponse.info.refundTransactionDate != null ? DateTime.Parse(linePayResponse.info.refundTransactionDate).ToLocalTime() : null;

                            var stateResponse = await ChangeOrderStateAsync(flow,
                                ohdata.Id,
                                (int)OrderStatusEnum.已取消);
                            if (!stateResponse.Success)
                                throw new Exception(stateResponse.Message ?? stateResponse.Error ?? "LINE Pay 退款成功，但訂單取消狀態更新失敗。");

                            response.Success = true;
                            response.Message = $"Message: {linePayResponse.ReturnMessage}; RefundId: {linePayResponse.info.refundTransactionId}; Date: {linePayResponse.info.refundTransactionDate}";
                        }
                        else
                        {
                            response.Message = FormatError(linePayResponse);
                        }
                        response.Error = linePayResponse.ReturnCode;
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // Http 請求錯誤
                response.Message = $"Request failed: {ex.Message}";
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // 其他未知錯誤
                response.Message = $"Other Error: {ex.Message}";
            }
            return response;
        }
        private async Task<ResponseMessageDto> LinePayRefundStateCore(long ohid, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var RequestUri = $"/v4/payments";
                var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
                BindOrder(flow, ohdata);
                if (ohdata != null)
                {
                    string queryString = $"transactionId={ohdata.TransactionId}";
                    response = new ResponseMessageDto();
                    var linePayResponse = await SendAsync<LinePayRefundCheckResponseDto>(flow, HttpMethod.Get, RequestUri, queryString: queryString);

                    if (linePayResponse.ReturnCode == "0000")
                    {
                        if (linePayResponse.info?.FirstOrDefault()?.refundList?.Count > 0)
                        {
                            response.Success = true;
                            response.Message = $"退款編號{linePayResponse.info[0].refundList[0].refundTransactionId}已於{linePayResponse.info[0].refundList[0].refundTransactionDate.ToString("yyyy/MM/dd")}退款，退款金額為{(linePayResponse.info[0].refundList[0].refundAmount * -1).ToString("$#,##0")}";
                        }
                        else response.Message = "該筆訂單不存在退款資訊";
                    }
                    else response.Message = FormatError(linePayResponse);
                    response.Error = linePayResponse.ReturnCode;
                }
                else throw new Exception("查無訂單資訊");
            }
            catch (HttpRequestException ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // Http 請求錯誤
                response.Message = $"Request failed: {ex.Message}";
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                // 其他未知錯誤
                response.Message = $"Other Error: {ex.Message}";
            }
            return response;
        }
        private async Task<ResponseMessageDto> LinePayPayCancelOrderCore(long ohid, LinePayOperation flow)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var ohdata = await db.Order_Headers.Where(e => e.Id == ohid && e.FK_WebsiteId == flow.SiteId).FirstOrDefaultAsync();
                BindOrder(flow, ohdata);
                if (ohdata != null)
                {
                    if (string.IsNullOrWhiteSpace(ohdata.TransactionId))
                    {
                        response = await ChangeOrderStateAsync(flow,
                            ohdata.Id,
                            (int)OrderStatusEnum.已取消);
                        if (response.Success) response.Message = "訂單已取消。";
                    }
                    else
                    {
                        ResponseMessageDto temp_response = await LinePayCheckPaymentStatusCore(ohid, flow);
                        if (!temp_response.Success)
                            return temp_response;

                        response = temp_response;
                        switch (ohdata.State)
                        {
                            case OrderStatusEnum.待付款:
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.已取消);
                                if (response.Success) response.Message = "訂單已取消。";
                                break;
                            case OrderStatusEnum.待確認:
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.已取消);
                                if (response.Success) response.Message = "訂單已取消。";
                                break;
                            case OrderStatusEnum.已付款:
                                response = await LinePayRefundCore(ohdata.Id, null, flow);
                                if (response.Success) response.Message = "訂單已取消並送出退款申請。";
                                break;
                            case OrderStatusEnum.付款失敗:
                                response = await ChangeOrderStateAsync(flow,
                                    ohdata.Id,
                                    (int)OrderStatusEnum.已取消);
                                if (response.Success) response.Message = "訂單已取消。";
                                break;
                            case OrderStatusEnum.已取消:
                                response.Message = "訂單已取消。";
                                break;
                        }
                    }
                }
                else throw new Exception("查無訂單資訊");
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                response.Success = false;
                response.Error = "Other Error";
                response.Message = ex.Message;
            }
            return response;
        }
        private static string FormatError(LinePayResponseDto result) =>
            int.TryParse(result.ReturnCode, out var code) && Enum.IsDefined(typeof(LinePayErrorCodeEnum), code)
                ? $"{(LinePayErrorCodeEnum)code}({result.ReturnMessage})"
                : $"{result.ReturnCode}({result.ReturnMessage})";

        private void BindOrder(LinePayOperation flow, Order_Header? order)
        {
            if (order == null)
            {
                flow.FailureReason = "OrderNotFound";
                throw new InvalidOperationException("查無訂單資訊");
            }
            if (order.FK_WebsiteId != flow.SiteId)
            {
                flow.FailureReason = "OrderSiteMismatch";
                throw new InvalidOperationException("訂單不屬於目前站台");
            }
            flow.OrderId = order.Id;
            flow.TransactionId = order.TransactionId;
        }

        private async Task<ResponseMessageDto> ChangeOrderStateAsync(LinePayOperation flow, long orderId, int state)
        {
            flow.Phase = "SavingOrderState";
            var result = await orderAppService.OrderStateChange(orderId, state);
            await diagnostics.WriteAsync(flow, "OrderStateResult", new { State = state, result.Success }, !result.Success);
            flow.Phase = result.Success ? "OrderStateSaved" : "OrderStateFailed";
            return result;
        }

        private async Task<T> ObserveAsync<T>(string operation, long? orderId, string? transactionId,
            string? merchantOrderId, Func<LinePayOperation, Task<T>> action)
        {
            var flow = new LinePayOperation { Operation = operation, OrderId = orderId,
                TransactionId = transactionId, MerchantOrderId = merchantOrderId };
            try
            {
                flow.SiteId = configuration.GetValue<long>("WebConfig:SiteId");
                if (flow.SiteId == 0) flow.SiteId = await loginUserData.GetWebsiteId();
                await diagnostics.WriteAsync(flow, "FlowStarted");
                var result = await action(flow);
                if (result is ResponseMessageDto response)
                {
                    if (flow.ApiOutcome == "Unknown")
                    {
                        response.Success = false;
                        response.Error = "LINE_PAY_RESULT_UNKNOWN";
                        response.Message = $"交易結果尚未確認，請先查詢付款狀態，勿直接重複付款／退款。追蹤編號：{flow.TraceId}";
                    }
                    await diagnostics.WriteAsync(flow, "FlowCompleted", new { response.Success,
                        Error = LinePayDiagnostics.SafeText(response.Error) }, !response.Success);
                }
                else
                {
                    var completed = flow.Phase is not ("ProcessingFailed" or "OrderStateFailed")
                        && (flow.ApiOutcome is null or "Success" or "Status");
                    await diagnostics.WriteAsync(flow, "CallbackCompleted", new { Success = completed }, !completed);
                }
                return result;
            }
            catch (Exception ex)
            {
                await diagnostics.ExceptionAsync(flow, ex);
                flow.Phase = "ProcessingFailed";
                if (typeof(T) == typeof(ResponseMessageDto))
                    return (T)(object)new ResponseMessageDto { Success = false, Error = "LINE Pay 處理失敗",
                        Message = $"請提供追蹤編號 {flow.TraceId} 聯絡管理人員。" };
                throw;
            }
        }

        private Task<IActionResult> ObserveCallbackAsync(string operation, string transactionId, string orderId,
            Func<LinePayOperation, Task<IActionResult>> action) =>
            ObserveAsync(operation, null, transactionId, orderId, action);

        private async Task<T> SendAsync<T>(LinePayOperation flow, HttpMethod method, string apiPath,
            object? body = null, string queryString = "") where T : LinePayResponseDto
        {
            var keys = await (from value in db.ThirdPartyKeypairValues
                              join key in db.ThirdPartyKeypairs on value.FK_ThirdPartyKeypairId equals key.Id
                              join party in db.ThirdParties on key.FK_TPid equals party.Id
                              where party.Title == "LINE Pay" && value.FK_WebsiteId == flow.SiteId
                              select new { key.Title, value.Value }).ToListAsync();
            var channelId = keys.FirstOrDefault(x => x.Title == "Channel ID")?.Value;
            var secret = keys.FirstOrDefault(x => x.Title == "Channel Secret Key")?.Value;
            if (string.IsNullOrWhiteSpace(channelId) || string.IsNullOrWhiteSpace(secret))
            {
                flow.FailureReason = "MissingChannelCredentials";
                throw new InvalidOperationException("查無 LINE Pay 所需參數");
            }
            return await api.SendAsync<T>(flow, method, apiPath, body, queryString, channelId, secret);
        }

        private async Task<LinePayRequestBodyDto> LinePayGetRequestBody(Order_Header ohdata)
        {
            LinePayRequestBodyDto RequestBody = new LinePayRequestBodyDto();
            var WebsiteId = ohdata.FK_WebsiteId;
            var Website = await db.Websites.Where(e => e.Id == WebsiteId).FirstOrDefaultAsync();

            try
            {
                if (Website == null) throw new Exception("查無網站資料");

                var paymentResult = await orderAppService.GetForPaymentAsync(ohdata.Id);
                if (!paymentResult.Success)
                    throw new Exception(paymentResult.Message ?? "取得付款資料失敗");

                var payData = paymentResult.Object as PayOrderData;
                if (payData == null)
                    throw new Exception("付款資料格式錯誤");

                if (ohdata.TransactionId != null)
                {
                    if (ohdata.RepayTimes == null) ohdata.RepayTimes = 1;
                    else ohdata.RepayTimes += 1;

                    db.SaveChanges();

                    payData.OrderId = $"{payData.OrderId}-{ohdata.RepayTimes}";
                }

                RequestBody = mapper.Map<LinePayRequestBodyDto>(payData);

                var callbackBaseUrl = Website.DefaultUrl;

                var httpContext = _httpContextAccessor.HttpContext;

                if (httpContext != null &&
                    IsLoopbackHost(httpContext.Request.Host.Host))
                {
                    callbackBaseUrl =
                        $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";
                }

                RequestBody.redirectUrls = new LinePayRedirectUrlsDto
                {
                    confirmUrl = $"{callbackBaseUrl}/api/ThirdParty/LinePayConfirm",

                    cancelUrl = $"{callbackBaseUrl}/api/ThirdParty/LinePayCancel"
                };

                RequestBody.options = new LinePayOptionDto
                {
                    payment = new LinePayOptionDto.LinePayPaymentDto
                    {
                        capture = true
                    },
                    display = new LinePayOptionDto.LinePayDisplayDto
                    {
                        locale = "zh_TW",
                        checkConfirmUrlBrowser = false
                    }
                };
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"建立 LINE Pay RequestBody 失敗：{ex.Message}",
                    ex
                );
            }
            return RequestBody;
        }
        private static bool IsLoopbackHost(string host)
        {
            if (string.Equals(
                host,
                "localhost",
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return System.Net.IPAddress.TryParse(
                       host,
                       out var address)
                   && System.Net.IPAddress.IsLoopback(address);
        }
    }
}
