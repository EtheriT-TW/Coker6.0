namespace EtheriT.Coker.Application.Shared.Dto.Announcement
{
    /// <summary>通知按鈕與列表頁用：只有標題與日期。</summary>
    public class SystemAnnouncementSummaryDto
    {
        public long Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime PublishDate { get; set; }
    }

    /// <summary>詳細頁用：含 HTML 內容。</summary>
    public class SystemAnnouncementDetailDto : SystemAnnouncementSummaryDto
    {
        public string Content { get; set; } = string.Empty;
    }

    /// <summary>列表頁分頁結果。Page 已經被拉回有效範圍內。</summary>
    public class SystemAnnouncementPageDto
    {
        public List<SystemAnnouncementSummaryDto> Items { get; set; } = new();
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    }
}
