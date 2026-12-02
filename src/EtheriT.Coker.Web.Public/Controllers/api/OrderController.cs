using DevExpress.Xpo.DB.Helpers;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Application.Shared.Dto.Order;
using EtheriT.Coker.Application.Shared.Order;
using EtheriT.Coker.Application.Shared.ThirdParty;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;

namespace EtheriT.Coker.Web.Public.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    public class OrderController : Controller
    {
        private readonly IOrderAppService orderAppService;
        private readonly ILinePayAppService linePayAppService;
        private readonly IPChomePayAppService pchomePayAppService;
        private readonly IECPayAppService eCPayAppService;
        private readonly IConfiguration configuration;
        public OrderController(
            IOrderAppService orderAppService,
            ILinePayAppService linePayAppService,
            IPChomePayAppService pchomePayAppService,
            IECPayAppService eCPayAppService,
            IConfiguration configuration
        )
        {
            this.orderAppService = orderAppService;
            this.linePayAppService = linePayAppService;
            this.pchomePayAppService = pchomePayAppService;
            this.eCPayAppService = eCPayAppService;
            this.configuration = configuration;
        }

        [HttpPost]
        public async Task<ResponseMessageDto> CheckStock(List<OrderDetailAddDto> dto)
        {
            return await orderAppService.CheckStock(dto);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> AddHeader([FromBody] OrderHeaderAddDto dto)
        {
            return await orderAppService.AddHeader(dto);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> FrontUserUpdate(OrderHeaderAddDto dto)
        {
            return await orderAppService.FrontUserUpdate(dto);
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<OrderHeaderGetOneDto> GetHeaderOne(long id)
        {
            return await orderAppService.GetHeaderOne(id, checkFrontOwnership: true);
        }

        [HttpGet]
        public async Task<List<OrderDetailsGetAllDto>> GetOrderDetails(long id)
        {
            return await orderAppService.GetOrderDetails(id);
        }
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<List<OrderDisplayDto>> GetOrderDisplay(long ohid)
        {
            List<long> ohids = new List<long> { ohid };
            // Public order details must always be scoped to the current member or guest session.
            return await orderAppService.GetOrderDisplay(ohids, true);
        }
        [HttpGet]
        public async Task<ResponseMessageDto> Reorder(long ohid)
        {
            return await orderAppService.Reorder(ohid);
        }
        [HttpGet]
        public async Task<ResponseMessageDto> ReorderDisplay(long ohid)
        {
            return await orderAppService.ReorderDisplay(ohid);
        }
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<OrderDisplayDto> CheckOrder(long ohid)
        {
            return await orderAppService.CheckOrder(ohid);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> OrderRepay(OrderRepaySetDto data)
        {
            return await orderAppService.OrderRepay(data);
        }
        [HttpGet]
        public async Task<OrderDataGetAllDto> GetHistoryOrder(int page)
        {
            return await orderAppService.GetHistoryOrder(page);
        }

        [HttpPost]
        public async Task<List<EnumDictionaryDto>> GetPaymentTypeEnum()
        {
            return await orderAppService.GetPaymentTypeEnum();
        }

        [HttpGet]
        public async Task<ResponseMessageDto> CancelOrder(long ohid, int payment)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            var actualPayment = ResolvePayment(payment);

            switch (actualPayment)
            {
                case 2:
                    response = await pchomePayAppService.PChomePayCancelOrder(ohid);
                    break;
                case 3:
                    response = await linePayAppService.LinePayPayCancelOrder(ohid);
                    break;
                case 4:
                    response = await eCPayAppService.ECPayRefund(ohid);
                    break;
                default:
                    response = await orderAppService.UpdateStatus(new OrderUpdateStatusDto { Id = ohid, Status = OrderStatusEnum.已取消, Memo = null });
                    if (response.Success && response.Message == "已付款") response.Message = "訂單已取消，請主動聯繫客服處理退款。";
                    else if(response.Success) response.Message = "訂單已取消。";
                    break;
            }
            if (response.Message == "") response.Message = "支付方式不存在";
            return response;
        }
        private int ResolvePayment(int payment)
        {
            switch (payment)
            {
                case 4:
                    var url = configuration.GetValue<string>("ThirdParty:ECPay:PaymentUrl");

                    if (!string.IsNullOrWhiteSpace(url) && url.Contains("-stage"))
                    {
                        // 測試環境 → 不走退款
                        return 0; // 讓 switch 走 default
                    }
                    break;
            }

            return payment;
        }
        [HttpGet]

        public async Task<ResponseMessageDto> PaySuccessMailSend(long ohid, DateTime date)
        {
            return await orderAppService.PaySuccessMailSend(ohid, date);
        }
        [HttpGet]
        public async Task<ResponseMessageDto> PayFailMailSend(long ohid, DateTime date)
        {
            return await orderAppService.PayFailMailSend(ohid, date);
        }
    }
}
