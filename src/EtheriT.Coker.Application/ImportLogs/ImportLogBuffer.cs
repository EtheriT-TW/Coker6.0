using EtheriT.Coker.Application.Shared.Dto.enumType;

namespace EtheriT.Coker.Application.ImportLogs;

public sealed record ImportLogEntry(ImportLogLevelEnum Level, string Stage, string? Subject, string? PageUrl,
    string Message, string? Detail);

// 匯入途中先把問題收在這裡，再由 ImportLogService 寫進資料庫。
public sealed class ImportLogBuffer
{
    // 單次匯入最多記幾筆，避免舊站大量失效圖片洗版；整批失敗不受限。
    private const int MaxEntries = 500;
    private List<ImportLogEntry> pending = [];
    private int total;

    // 寫進匯入紀錄的筆數，匯入完成畫面只顯示這兩個數字，和紀錄頁一致。
    public int Warnings { get; private set; }
    public int Errors { get; private set; }

    private string stage = "";
    private Uri? pageUrl;
    private string? pageTitle;

    // 換階段時清掉目前頁面，避免把上一階段的頁面記到下一階段。
    public string Stage
    {
        get => stage;
        set
        {
            stage = value;
            LeavePage();
        }
    }

    // 開始處理舊站某一頁，之後的問題都算在這一頁。
    public void EnterPage(Uri? url, string? title = null)
    {
        pageUrl = url;
        pageTitle = title;
    }

    public void LeavePage() => EnterPage(null);

    // 只有這一次記在指定頁面，記完還原；沒給名稱就沿用目前頁面的名稱。
    public void At(Uri? url, string? title, Action log)
    {
        var (previousUrl, previousTitle) = (pageUrl, pageTitle);
        EnterPage(url, title ?? pageTitle);
        try
        {
            log();
        }
        finally
        {
            EnterPage(previousUrl, previousTitle);
        }
    }

    public void Warning(string message, object? detail = null, string? subject = null)
        => Add(ImportLogLevelEnum.Warning, message, detail, subject);

    public void Error(string message, object? detail = null, string? subject = null)
        => Add(ImportLogLevelEnum.Error, message, detail, subject);

    public void Fatal(string message, object? detail = null)
        => Add(ImportLogLevelEnum.Fatal, message, detail, null);

    public const string StartStage = "開始匯入";
    public const string ResultStage = "匯入結果";

    // 一般紀錄，不算異常，也不受筆數上限限制。
    public void Info(string stageName, string message)
        => pending.Add(new(ImportLogLevelEnum.Info, stageName, null, null, message, null));

    internal IReadOnlyList<ImportLogEntry> Drain()
    {
        var drained = pending;
        pending = [];
        return drained;
    }

    private void Add(ImportLogLevelEnum level, string message, object? detail, string? subject)
    {
        if (level != ImportLogLevelEnum.Fatal && ++total > MaxEntries)
        {
            if (total == MaxEntries + 1)
            {
                pending.Add(new(ImportLogLevelEnum.Warning, stage, null, null, $"問題超過 {MaxEntries} 筆，之後的不再記錄。", null));
                Warnings++;
            }
            return;
        }
        if (level == ImportLogLevelEnum.Warning) Warnings++;
        else if (level == ImportLogLevelEnum.Error) Errors++;
        // 畫面會做成連結，只收 http／https。
        var url = pageUrl is { IsAbsoluteUri: true, Scheme: "http" or "https" } ? pageUrl.AbsoluteUri : null;
        pending.Add(new(level, stage, subject ?? pageTitle, url, message, detail?.ToString()));
    }
}
