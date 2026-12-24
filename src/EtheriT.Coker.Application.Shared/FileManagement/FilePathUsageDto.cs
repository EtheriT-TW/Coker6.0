namespace EtheriT.Coker.Application.Shared.FileManagement
{
    /// <summary>準備搬移（Destination）或改名（NewName）的檔案與資料夾。</summary>
    public class FilePathUsageRequestDto
    {
        public List<FilePathItemDto> Items { get; set; } = new();
        public string? Destination { get; set; }
        public string? NewName { get; set; }
    }

    public class FilePathItemDto
    {
        public string Path { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
    }

    public class FilePathUsageDto
    {
        /// <summary>有值代表不能變更，並說明原因。</summary>
        public string? BlockedReason { get; set; }
        /// <summary>使用中的地方有幾處，同一筆資料只算一處。</summary>
        public int PlaceCount { get; set; }
        /// <summary>前幾處的名稱，例如「商品「機油」」。</summary>
        public List<string> Places { get; set; } = new();
    }
}
