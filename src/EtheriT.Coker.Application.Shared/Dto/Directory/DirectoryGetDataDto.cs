
using EtheriT.Coker.Application.Shared.Dto.Tag;

namespace EtheriT.Coker.Application.Shared.Dto.Directory
{
    public class DirectoryGetDataDto
    {
        public long Id { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public int Type { get; set; }
        public long? FK_MId { get; set; }
        public int SortBy { get; set; }
        public bool Visible { get; set; }
        public string? ArticleTemplateKey { get; set; }
        public List<TagGetSelectedDto> TagDatas { get; set; } = new List<TagGetSelectedDto>();
        public List<TagGetSelectedDto> ReverseTagDatas { get; set; } = new List<TagGetSelectedDto>();
        /// <summary>SEO 用：商品目錄前台可見的前幾個商品名稱，供頁面沒寫描述時產生預設描述。</summary>
        public List<string> SampleItemTitles { get; set; } = new List<string>();
    }
}
