
namespace EtheriT.Coker.Application.Shared.Dto.Files
{
    public class FileGetProdDisplayDto
    {
        public long Id { get; set; }
        public int FileType { get; set; }
        public string Name { get; set; }
        // 以下兩欄只有一般圖片才有值；Alt 只在使用者改過名稱時回傳
        public string? OriginalName { get; set; }
        public string? Alt { get; set; }
        public List<string> Link { get; set; }
        public List<long> FrameIds { get; set; } = new List<long>();
        public int AmountX { get; set; }
        public int SerNo { get; set; }
    }
}
