
namespace EtheriT.Coker.Application.Shared.Dto.Files
{
    public class FileDataChangeDto
    {
        public long Id { get; set; }
        public long SId { get; set; }
        // FileBindTypeEnum；沒傳時視為文章檔案
        public int? Type { get; set; }
        public int? SerNo { get; set; }
        public string? FileName { get; set; }
        public bool? IsVisible { get; set; }
        public string? AreaKey { get; set; }
    }
}
