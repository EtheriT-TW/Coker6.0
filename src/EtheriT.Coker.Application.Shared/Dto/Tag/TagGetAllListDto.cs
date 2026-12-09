
namespace EtheriT.Coker.Application.Shared.Dto.Tag
{
    public class TagGetAllListDto
    {
        public bool IsSelected { get; set; }
        public long Id { get; set; }
        public string Title { get; set; }
        public string? TagGroupTitle { get; set; }
        public string? SiteNameTitle { get; set; }
        public bool IsBrand { get; set; }
        public string? BrandName { get; set; }
    }
}
