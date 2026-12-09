using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application.Shared.Dto.Product
{
    public class ProductSelectGetAllListDto: ProductGetAllListDto
    {
        public bool IsSelected { get; set; }
        public string TagNames { get; set; } = string.Empty;
        public int ProductStatus { get; set; }
        public string ProductStatusName { get; set; } = string.Empty;
        public string SaleStateName { get; set; } = string.Empty;
        public bool RemovedFromShelves { get; set; }
        public bool NoStockManagement { get; set; }
        public int? StockQuantity { get; set; }
        public int? AlertQuantity { get; set; }
        public string StockDisplay { get; set; } = string.Empty;
        /// <summary>後台商品列表品牌欄，例如「MOTUL（標籤）」「C8（預設）」「未設定」。</summary>
        public string BrandText { get; set; } = string.Empty;
        public int BrandSource { get; set; }
    }
}
