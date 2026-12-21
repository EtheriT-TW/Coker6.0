using System.Collections.Concurrent;

namespace EtheriT.Coker.Application;

/// <summary>
/// 上傳後伺服器端處理進度（主要是動畫 GIF/WebP/AVIF 的逐格處理）。
/// 進度以 AsyncLocal 跟著單一上傳請求往下傳，前端用 progressId 輪詢查詢。
/// 只存在單一站台記憶體中；多台負載平衡時，輪詢可能查不到，前端會退回只顯示等待秒數。
/// </summary>
public sealed class UploadProcessingProgress : IDisposable
{
    private static readonly AsyncLocal<UploadProcessingProgress?> Ambient = new();
    private static readonly ConcurrentDictionary<string, UploadProcessingProgress> Registry = new();
    private static readonly TimeSpan KeepAfterFinish = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    private const int MaxEntries = 1000;

    private readonly object sync = new();
    private readonly string key;
    private readonly UploadProcessingProgress? previous;
    private int fileIndex;
    private int fileCount;
    private string? fileName;
    private string? step;
    private string stage = "等待伺服器處理";
    private int current;
    private int total;
    private bool finished;
    private DateTime updatedAtUtc = DateTime.UtcNow;
    private readonly DateTime createdAtUtc = DateTime.UtcNow;

    private UploadProcessingProgress(string key)
    {
        this.key = key;
        previous = Ambient.Value;
    }

    /// <summary>目前請求的進度回報器；沒有 progressId 的上傳為 null，所有回報都會被忽略。</summary>
    public static UploadProcessingProgress? Current => Ambient.Value;

    public static bool IsValidId(string? progressId) =>
        !string.IsNullOrWhiteSpace(progressId) && progressId.Length is >= 8 and <= 64 &&
        progressId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');

    private static string Key(long userId, string progressId) => $"{userId}:{progressId}";

    /// <summary>開始追蹤一個上傳請求；Dispose 時標記完成，資料保留兩分鐘供最後一次輪詢。</summary>
    public static UploadProcessingProgress? Begin(long userId, string? progressId)
    {
        if (!IsValidId(progressId)) return null;
        Cleanup();
        var progress = new UploadProcessingProgress(Key(userId, progressId!));
        Registry[progress.key] = progress;
        Ambient.Value = progress;
        return progress;
    }

    public static Snapshot? Find(long userId, string? progressId)
    {
        if (!IsValidId(progressId)) return null;
        return Registry.TryGetValue(Key(userId, progressId!), out var progress) ? progress.ToSnapshot() : null;
    }

    public sealed record Snapshot(
        int FileIndex, int FileCount, string? FileName, string? Step,
        string Stage, int Current, int Total, bool Finished, double SecondsSinceUpdate);

    /// <summary>多檔上傳時切換到第 index（從 0 起算）個檔案。</summary>
    public void BeginFile(int index, int count, string? name)
    {
        lock (sync)
        {
            fileIndex = index;
            fileCount = count;
            fileName = name;
            step = null;
            Set("處理中", 0, 0);
        }
    }

    /// <summary>同一個檔案要產生多個版本時（例如圖庫的大圖／中圖／縮圖）標示目前版本。</summary>
    public void SetStep(string? value)
    {
        lock (sync) { step = value; updatedAtUtc = DateTime.UtcNow; }
    }

    /// <summary>回報目前階段；total 為 0 代表無法得知進度數量，前端只顯示文字。</summary>
    public void Report(string stageText, int done = 0, int count = 0)
    {
        lock (sync) Set(stageText, done, count);
    }

    private void Set(string stageText, int done, int count)
    {
        stage = stageText;
        total = Math.Max(0, count);
        current = Math.Clamp(done, 0, total);
        updatedAtUtc = DateTime.UtcNow;
    }

    private Snapshot ToSnapshot()
    {
        lock (sync)
            return new Snapshot(fileIndex, fileCount, fileName, step, stage, current, total, finished,
                Math.Round((DateTime.UtcNow - updatedAtUtc).TotalSeconds, 1));
    }

    private static void Cleanup()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in Registry)
        {
            var progress = pair.Value;
            bool expired;
            lock (progress.sync)
                expired = now - progress.createdAtUtc > MaxAge ||
                    (progress.finished && now - progress.updatedAtUtc > KeepAfterFinish);
            if (expired) Registry.TryRemove(pair);
        }
        if (Registry.Count < MaxEntries) return;
        foreach (var pair in Registry.OrderBy(p => p.Value.createdAtUtc).Take(Registry.Count - MaxEntries + 1))
            Registry.TryRemove(pair);
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (finished) return;
            finished = true;
            Set("完成", 0, 0);
        }
        if (ReferenceEquals(Ambient.Value, this)) Ambient.Value = previous;
    }
}
