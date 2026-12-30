namespace EtheriT.Coker.Application.Shared.Dto.SharedTables;

public sealed class SharedTableSaveDto
{
    // 沒有值就是新增。
    public Guid? Key { get; set; }
    public string Title { get; set; } = "";
    public string Html { get; set; } = "";
    public string? Css { get; set; }
    public bool Publish { get; set; }
}

public sealed class SharedTableRenameDto
{
    public Guid Key { get; set; }
    public string Title { get; set; } = "";
}

public sealed class SharedTableKeyDto
{
    public Guid Key { get; set; }
}

public class SharedTableItemDto
{
    public Guid Key { get; set; }
    public string Title { get; set; } = "";
    public bool IsPublished { get; set; }
    public bool HasDraft { get; set; }
    public DateTime ModifiedTime { get; set; }
}

public sealed class SharedTableDto : SharedTableItemDto
{
    public string Html { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class SharedTableUsageDto
{
    public string Type { get; set; } = "";
    // 和畫布的 restoreHistory.source 相同，讓畫布認出目前這一頁。
    public string Source { get; set; } = "";
    public long Id { get; set; }
    public string Title { get; set; } = "";
    // false：只有頁面的草稿用到，前台還沒有顯示。
    public bool IsPublished { get; set; }
}
