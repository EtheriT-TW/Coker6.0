using EtheriT.Coker.Application.Shared.Dto.Directory;

namespace EtheriT.Coker.Application.Shared.Dto.Product
{
    /// <summary>購物車推薦商品的來源，數字越小優先序越高。</summary>
    public enum CartRecommendationSourceEnum
    {
        點擊未加購 = 1,
        近兩筆訂單 = 2,
        在意標籤 = 3,
    }

    public class CartRecommendationsDto
    {
        public List<CartRecommendationItemDto> Items { get; set; } = new();
    }

    public class CartRecommendationItemDto
    {
        public long Id { get; set; }
        public string Title { get; set; } = "";
        public string Link { get; set; } = "";
        public CartRecommendationSourceEnum Source { get; set; }
        public DirectoryReleInfoDto? Product { get; set; }
    }
}
