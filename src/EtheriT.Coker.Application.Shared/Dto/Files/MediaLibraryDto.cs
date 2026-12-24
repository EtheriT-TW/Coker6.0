namespace EtheriT.Coker.Application.Dto.Files
{
    public class MediaLibraryQueryDto
    {
        /// <summary>image、video、media（圖片與影片）、file（圖片與影片以外的檔案）。</summary>
        public string? Kind { get; set; }
        /// <summary>原始檔名、編碼後的檔名、資料夾路徑，或檔案的完整網址。</summary>
        public string? Keyword { get; set; }
        /// <summary>網站 upload 目錄內的資料夾，包含子資料夾；空白為全部。</summary>
        public string? Folder { get; set; }
        /// <summary>用在哪裡的分類代碼，例如 product；unused 為尚未使用。空白為全部。</summary>
        public string? Usage { get; set; }
        /// <summary>是否一併回傳使用處分類與資料夾清單。</summary>
        public bool IncludeFolders { get; set; }
        /// <summary>只列出指定的內容類型，以逗號分隔，例如 image/jpeg,image/png。</summary>
        public string? Formats { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 24;
    }

    public class MediaLibraryPageDto
    {
        public List<MediaLibraryItemDto> Items { get; set; } = new();
        public int Page { get; set; }
        public int PageCount { get; set; }
        public int Total { get; set; }
        /// <summary>實際套用的資料夾；用路徑搜尋時會換成該路徑所在的資料夾。</summary>
        public string Folder { get; set; } = "";
        /// <summary>實際套用的使用處分類；用路徑搜尋時為空白。</summary>
        public string Usage { get; set; } = "";
        /// <summary>目前分類或資料夾的顯示名稱。</summary>
        public string Title { get; set; } = "";
        /// <summary>關鍵字是資料夾路徑，已直接切換到該資料夾。</summary>
        public bool IsFolderPath { get; set; }
        public List<MediaLibraryUsageDto>? Usages { get; set; }
        /// <summary>系統上傳資料夾以外的資料夾，名稱照原樣顯示。</summary>
        public List<MediaLibraryFolderDto>? Folders { get; set; }
    }

    public class MediaLibraryUsageDto
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    public class MediaLibraryFolderDto
    {
        public string Path { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>檔案數，包含子資料夾。</summary>
        public int Count { get; set; }
    }

    public class MediaLibraryItemDto
    {
        public long Id { get; set; }
        /// <summary>上傳時的原始檔名。</summary>
        public string Name { get; set; } = "";
        /// <summary>前台網址看到的編碼後檔名。</summary>
        public string StoredName { get; set; } = "";
        public string ContentType { get; set; } = "";
        public long Size { get; set; }
        /// <summary>含網站目錄的網址路徑。</summary>
        public string Path { get; set; } = "";
        /// <summary>網站 upload 目錄內的相對路徑，供縮圖 API 使用。</summary>
        public string RelativePath { get; set; } = "";
        public DateTime? CreationTime { get; set; }
        /// <summary>目前有幾筆資料或內容使用這個檔案。</summary>
        public int UsageCount { get; set; }
        /// <summary>使用處的分類名稱，例如商品、文章。</summary>
        public List<string> UsageNames { get; set; } = new();
    }

    public class MediaLibraryBindDto
    {
        public long FileUploadId { get; set; }
        public int Type { get; set; }
        public long Sid { get; set; }
        public int SerNo { get; set; }
        public string? FileName { get; set; }
        public string? AreaKey { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool IsEncryption { get; set; }
    }
}
