namespace EtheriT.Coker.Application.Dto.Files
{
    public class UnusedImagesInputDto
    {
        public List<Guid> Keys { get; set; } = new();

        // 只知道網址、沒有代號的圖片，例如從媒體庫選入或寫在內容裡的圖片。
        public List<string> Paths { get; set; } = new();

        // false 只查詢哪些圖片沒有使用；true 才移到資源回收桶。
        public bool Recycle { get; set; }
    }
}
