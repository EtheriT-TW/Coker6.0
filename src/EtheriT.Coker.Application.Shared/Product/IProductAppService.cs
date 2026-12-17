using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.Product;
using EtheriT.Coker.Application.Shared.Dto.Role;
using EtheriT.Coker.Application.Shared.Dto.Tag;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EtheriT.Coker.Application.Shared.Product
{
    public interface IProductAppService
    {
        public Task<ResponseMessageDto> ProductAddUp(ProdAddUpDto dto);
        public Task<ResponseMessageDto> StockAddUp(long Pid, List<ProductStockDto> dto);
        public Task<ResponseMessageDto> StockBatchSet(List<StockBatchSetDto> dto);
        public Task<ResponseMessageDto> PriceAddUp(List<ProductPriceDto> dto);
        public Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions, string? pids, string? tagIds, bool excludeUnavailable = false, string? brand = null);
        public Task<JsonResult> SaleQuantityStaging(DataSourceLoadOptions loadOptions);
        public Task<ProdGetDataDto> GetProdDataOne(long Id);
        public Task<List<ProductStockDto>> GetStockDataAll(long PId);
        public Task<JsonResult> GetRolesAll();
        public Task<List<ProductPriceDto>> GetPriceDataAll(long PSId);
        public Task<List<ProductPriceDto>> GetPriceByStock(List<long> PSIds);
        public Task<ProdGetMainDisplayDto> GetMainDisplayOne(long Id);
        public Task<List<DirectoryReleInfoDto>> GetDirectoryReleInfo(DirectoryReleInfoInputDto dto);
        public Task<ProdGetOneDto> GetDisplayOne(long id);
        public Task<List<ProductStockDto>> GetDisplayStock(long id);
        public Task<ProdGetDisplayDto> GetDisplaySimple(long id);
        public Task<ProductRecommendationsDto?> GetRecommendations(long id, int count = 10);
        public Task<CartRecommendationsDto> GetCartRecommendations(int count = 10);
        public Task<JsonResult> GetRandomDIsplay(long webid, int num);
        public Task<ProdGetHistoryDisplayAllDto> GetHistoryDisplay(int page);
        public Task<ResponseMessageDto> ProdDelete(long Id);
        public Task<ResponseMessageDto> StockDelete(long Id);
        public Task<ResponseMessageDto> PriceDelete(long Id);
        public Task<ResponseMessageDto> SetCoverImage(ProdSetCoverImageDto dto);
        public Task<ResponseMessageDto> ClickLog(long FK_Pid);
        public Task<byte[]> ExportProductData();
        public Task<byte[]> ExportProductData(long websiteId, System.Action<int, string>? reportProgress);
        public Task<byte[]> ExportProductData(long websiteId, string exportVersion, System.Action<int, string>? reportProgress);
        public Task<GetProdContenDto> GetConten(SearchIDDto dto);
        public Task<ResponseMessageDto> ImportConten(ProdSaveContenDto dto);
        public Task<ResponseMessageDto> SaveConten(ProdSaveContenDto dto);
        public Task<ResponseMessageDto> HasAnyItemNo();
        public Task<GetFrontContenOutputDto> GetFrontConten(ProdGetFrontContenInputDto dto);
        public Task<ProductSeoDataDto?> GetSeoData(ProdGetFrontContenInputDto dto, bool orderLowToHigh);
        public Task<List<TagGetSelectedDto>> GetProductListTags();
        public Task<EtheriT.Coker.Application.Shared.Common.ProductBrandSettingDto> GetProductBrandSetting();

    }
}
