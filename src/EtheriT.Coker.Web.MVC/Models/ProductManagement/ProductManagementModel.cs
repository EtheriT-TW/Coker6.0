using EtheriT.Coker.Application.Shared.Dto.enumType.Product;
using EtheriT.Coker.Application.Shared.Dto.Role;
using EtheriT.Coker.Application.Shared.Dto.Specification;

namespace EtheriT.Coker.Web.MVC.Models.ProductManagement
{
    public class ProductManagementModel
    {
        public List<SpecTypeListDto> SpecType { get; set; }
        public List<AddRoleDto>? Roles { get; set; }
        public List<ProdStatusEnum> ProdStatus { get; set; }
        public bool HasAnyItemNo { get; set; } = false;
        /// <summary>網站有勾選「品牌」的標籤，才顯示品牌過濾。</summary>
        public bool HasBrandTags { get; set; } = false;
        /// <summary>有品牌標籤或預設品牌，才顯示品牌欄位。</summary>
        public bool HasBrandSetting { get; set; } = false;
        public bool PriceOptional { get; set; } = false;
        public int PriceDecimalDigits { get; set; } = 0;
    }
}
