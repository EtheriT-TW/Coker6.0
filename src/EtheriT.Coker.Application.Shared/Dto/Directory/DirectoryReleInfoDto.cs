using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType.Product;
using EtheriT.Coker.Application.Shared.Dto.Product;
using EtheriT.Coker.Application.Shared.Dto.Tag;

namespace EtheriT.Coker.Application.Shared.Dto.Directory
{
    public class DirectoryReleInfoDto
    {
        public long Id { get; set; }
        public long? FId { get; set; }
        public DirectoryTypeEnum type { get; set; }
        public string? MainImage { get; set; }
        /// <summary>廣告媒體類型：1 圖片、2 影片、3 YouTube。</summary>
        public int? MediaType { get; set; }
        public string? Link { get; set; }
        /// <summary>文章設有外部連結，前台要開新分頁。</summary>
        public bool IsExternalLink { get; set; }
        public DateTime? NodeDate { get; set; }
        public DateTime? EventStartDate { get; set; }
        public DateTime? EventEndDate { get; set; }
        public DateTime? StartTime { get; set; }
        public DateTime? EndTime { get; set; }
        public DateTime? LastModificationTime { get; set; }
        public int SerNo { get; set; }
        public string? Title { get; set; }
        public bool HasPendingImportReview { get; set; }
        public string? Subtitle { get; set; }
        public string? Address { get; set; }
        public double? Longitude { get; set; }
        public double? Latitude { get; set; }
        public string? Location { get; set; }
        public string? Dirname { get; set; }
        public string? Introduction { get; set; }
        public string? Description { get; set; }
        public string? OrgName { get; set; }
        public string? PriceDisplayText { get; set; }
        public string? Price { get; set; }
        public string? OriPrice { get; set; }
        public string? Bonus { get; set; }
        public string? SuggestPrice { get; set; }
        public string? BaseRoleName { get; set; }   // "非會員" 或 第一級角色名稱
        public string? CurrentRoleName { get; set; }      // 當前角色名稱
        public bool IsMemberPrice { get; set; }
        public bool IsTimePrice { get; set; }
        public bool HasBonusPrice { get; set; }
        public string? ItemNo { get; set; }
        public int? ClickTimes { get; set; }
        public int? ExposureTimes { get; set; }
        public ProdStatusEnum Status { get; set; }
        public string StatusName { get; set; } = string.Empty;
        public bool Visible { get; set; }
        public bool Available { get; set; }
        public bool? CanPurchase { get; set; }
        public bool CanEdit { get; set; } = true;
        public List<ProductMarketingLabelDto> MarketingLabels { get; set; } = new();
        public List<TagGetSelectedDto>? tags { get; set; }

    }
}
