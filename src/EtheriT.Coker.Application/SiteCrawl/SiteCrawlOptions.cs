namespace EtheriT.Coker.Application.SiteCrawl;

public sealed class SiteCrawlOptions
{
    public int MaxPages { get; set; }
    // 文章篇數上限（含掃描時已抓到的），0 = 不限；列表項目的詳細頁不算在 MaxPages 內，測試時可用這個縮短時間。
    public int MaxArticles { get; set; }
    public int MaxQueryVariantsPerPath { get; set; }
    public int MaxSeconds { get; set; }
    // chromium 用 Playwright 自帶的瀏覽器（主機需設 PLAYWRIGHT_BROWSERS_PATH 指向瀏覽器資料夾）；設成 msedge 才改用主機已安裝的 Edge。
    public string BrowserChannel { get; set; } = "chromium";
}
