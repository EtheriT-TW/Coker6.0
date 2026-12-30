using EtheriT.Coker.Application.Shared.Dto.enumType.Product;

namespace EtheriT.Coker.Application.Shared.Dto.Product
{
    /// <summary>
    /// 商品頁 SEO 使用的公開資料。價格固定取非會員現金價，不受目前登入角色影響。
    /// </summary>
    public class ProductSeoDataDto
    {
        public long Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? ItemNo { get; set; }
        /// <summary>商品簡介原文（逐行），供商品頁伺服器端預先輸出，讓不執行 JS 的爬蟲可讀。</summary>
        public string? Introduction { get; set; }
        /// <summary>商品規格說明原文（逐行），供商品頁伺服器端預先輸出。</summary>
        public string? Description { get; set; }
        public decimal? PublicPrice { get; set; }
        public bool IsAvailable { get; set; }
        public List<ProductSeoVariantDto> Variants { get; set; } = new();
        /// <summary>商品品牌（品牌標籤 → 網站預設品牌 → 無）。</summary>
        public EtheriT.Coker.Application.Shared.Common.ProductBrandInfo Brand { get; set; } = new();
        /// <summary>商品掛的標籤 Id，用來判斷商店設定的「不可退貨標籤」。</summary>
        public List<long> TagIds { get; set; } = new();
        /// <summary>商品綁定的運費方案 Id（運費設定「特殊」方案指定商品）。</summary>
        public List<long> LogisticsSettingIds { get; set; } = new();
    }

    public class ProductSeoVariantDto
    {
        public long StockId { get; set; }
        public string? SubItemNo { get; set; }
        public decimal PublicPrice { get; set; }
        public bool IsAvailable { get; set; }
        public string? ImageUrl { get; set; }
        public List<ProductSeoVariantOptionDto> Options { get; set; } = new();
    }

    public class ProductSeoVariantOptionDto
    {
        public string TypeName { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public SeoVariantPropertyEnum SeoVariantProperty { get; set; }
    }
}
