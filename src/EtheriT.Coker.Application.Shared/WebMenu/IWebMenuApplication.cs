using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Application
{
    public interface IWebMenuApplication
    {
        public Task<MenuEditorTreeDto> GetAll();
        public Task<SiteMapDto> GetDisplayAll(long WebsiteID, bool mainMenuOnly = false);
        public Task<SiteMapDto> GetSiteMap();
        public Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions, long? mid = null);
        public Task<MenuGetAllListDto> GetSelectData(long Mid);
        public Task<MenuEditorDetailDto> GetEditorDetail(long id);
        public Task<MenuItemDto> GetDisplayOne(DataIdWebsiteIdDto dto);
        public Task<ResponseMessageDto> CreateOrEdit(MenuItemDto dto);
        public Task<GetMenuContenDto> GetConten(SearchIDDto dto);
        public Task<GetFrontContenOutputDto> GetParentConten(GetFrontContenInputDto dto);
        public Task<GetFrontContenOutputDto> GetFrontConten(GetFrontContenInputDto dto);
        public Task<List<GetMenuBreadDto>> GetMenuBread(long Id);
        /// <summary>商品主分類頁的麵包屑（首頁 → 上層 → 分類頁）；找不到分類時回傳 null。</summary>
        public Task<List<GetMenuBreadDto>?> GetProductCategoryBread(long siteId, long prodId);
        /// <summary>舊路由名稱改名後，選單目前的路由名稱；沒有改名紀錄或選單已刪除、下架時回傳 null。</summary>
        public Task<string?> ResolveRenamedRouteAsync(long siteId, string? oldRouterName);
        public Task<ResponseMessageDto> saveConten(MenuSaveContenDto dto);
        public Task<ResponseMessageDto> importConten(MenuSaveContenDto dto);
        public Task<ResponseMessageDto> Delete(DataDelectDto dto);
        public Task<ResponseMessageDto> updateSerNo(UpdateSerNoListDto dto);
        public Task<ResponseMessageDto> SetVisible(SetVisibleDto dto);
        public PageTypeDto GetPageTypeList();
        public Task CheckDisplayAll(long WebsiteID);
        public Task insertMenus(List<SelectDto> menus);
        public Task<bool> checkHasShoppingCar(long WebsiteID);
		public Task<bool> checkHasMember(long WebsiteID);
        public Task<long> GetRootId(string name);
        public Task<List<JumpRuleDto>> GetJumpRulesAsync();
    }
}
