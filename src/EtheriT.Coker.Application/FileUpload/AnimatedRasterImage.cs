using ImageMagick;

namespace EtheriT.Coker.Application;

/// <summary>Bounded multi-frame processing shared by uploads, variants and galleries.</summary>
public sealed class AnimatedRasterImage : IDisposable
{
    private const int MaxFrames = 200;
    private const int NormalizedTicksPerSecond = 1_000_000;
    private const ulong MaxCanvasPixels = 100_000_000;
    private static readonly SemaphoreSlim Gate = new(2, 2);
    private readonly byte[] source;
    private readonly MagickFormat sourceFormat;
    private readonly uint iterations;
    private readonly uint[] delays;
    private readonly uint width;
    private readonly uint height;
    private bool disposed;
    public MagickImageCollection Frames { get; }

    private AnimatedRasterImage(byte[] source, MagickImageCollection frames)
    {
        this.source = source;
        Frames = frames;
        sourceFormat = frames[0].Format;
        iterations = frames[0].AnimationIterations;
        frames.Coalesce();
        width = frames[0].Width;
        height = frames[0].Height;
        // AVIF uses the first frame's timescale for the entire track.
        delays = frames.Select(frame => checked((uint)Math.Max(0, Math.Round(
            frame.AnimationDelay * (double)NormalizedTicksPerSecond / Math.Max(1, frame.AnimationTicksPerSecond))))).ToArray();
        for (var i = 0; i < frames.Count; i++)
        {
            frames[i].AnimationTicksPerSecond = NormalizedTicksPerSecond;
            frames[i].AnimationDelay = delays[i];
        }
    }

    public static bool IsAnimated(Stream input)
    {
        var position = input.Position;
        try
        {
            using var metadata = new MagickImageCollection();
            metadata.Ping(input);
            return metadata.Count > 1 && metadata[0].Format is
                (MagickFormat.Gif or MagickFormat.WebP or MagickFormat.Avif);
        }
        finally { input.Position = position; }
    }

    public static bool IsAnimated(string path)
    {
        using var input = File.OpenRead(path);
        return IsAnimated(input);
    }

    public static bool HasMatchingAnimation(string sourcePath, string variantPath)
    {
        using var source = new MagickImageCollection();
        using var variant = new MagickImageCollection();
        source.Ping(sourcePath);
        variant.Ping(variantPath);
        if (source.Count != variant.Count || source[0].AnimationIterations != variant[0].AnimationIterations)
            return false;
        for (var i = 0; i < source.Count; i++)
        {
            var originalTime = source[i].AnimationDelay * 1000d / Math.Max(1, source[i].AnimationTicksPerSecond);
            var variantTime = variant[i].AnimationDelay * 1000d / Math.Max(1, variant[i].AnimationTicksPerSecond);
            if (Math.Abs(originalTime - variantTime) > 1) return false;
        }
        return true;
    }

    public static async Task<AnimatedRasterImage> ReadAsync(Stream input)
    {
        var progress = UploadProcessingProgress.Current;
        if (Gate.CurrentCount == 0)
            progress?.Report("排隊中：等待其他動畫圖片處理完成");
        await Gate.WaitAsync();
        MagickImageCollection? frames = null;
        try
        {
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            var bytes = buffer.ToArray();
            using (var metadata = new MagickImageCollection())
            {
                metadata.Ping(bytes);
                if (metadata.Count < 2 || metadata.Count > MaxFrames)
                    throw new InvalidOperationException("動畫圖片需為 2 至 200 個影格。");
                var canvasWidth = metadata.Max(f => Math.Max(f.Width, f.Page.Width));
                var canvasHeight = metadata.Max(f => Math.Max(f.Height, f.Page.Height));
                if ((ulong)canvasWidth * canvasHeight * (ulong)metadata.Count > MaxCanvasPixels)
                    throw new InvalidOperationException("動畫圖片總解析度過大，請先縮小尺寸或減少影格。");
                if (metadata.Sum(f => f.AnimationDelay / (double)Math.Max(1, f.AnimationTicksPerSecond)) > 120)
                    throw new InvalidOperationException("動畫圖片播放時間不得超過 120 秒。");
                progress?.Report($"讀取動畫影格（共 {metadata.Count} 張）", 0, metadata.Count);
            }
            frames = new MagickImageCollection(bytes);
            return new AnimatedRasterImage(bytes, frames);
        }
        catch
        {
            frames?.Dispose();
            Gate.Release();
            throw;
        }
    }

    public sealed record Output(byte[] Bytes, string Extension, string ContentType, uint Width, uint Height, bool WasResized);

    public async Task<Output> EncodeAsync(int maxEdge, bool compress, uint quality = 80)
    {
        var targetWidth = width;
        var targetHeight = height;
        if (Math.Max(width, height) > maxEdge)
        {
            var scale = maxEdge / (double)Math.Max(width, height);
            targetWidth = Math.Max(1u, (uint)Math.Round(width * scale));
            targetHeight = Math.Max(1u, (uint)Math.Round(height * scale));
        }
        var progress = UploadProcessingProgress.Current;
        var frameCount = Frames.Count;
        using var output = new MagickImageCollection();
        var frameIndex = 0;
        foreach (var frame in Frames)
        {
            progress?.Report("縮放影格", frameIndex++, frameCount);
            var copy = frame.Clone();
            output.Add(copy);
            copy.FilterType = FilterType.Lanczos;
            if (copy.Width != targetWidth || copy.Height != targetHeight)
                copy.Resize(targetWidth, targetHeight);
            copy.Page = new MagickGeometry(0, 0, targetWidth, targetHeight);
            // Each coalesced frame is a complete replacement, including transparent pixels.
            copy.BackgroundColor = MagickColors.Transparent;
            copy.GifDisposeMethod = GifDisposeMethod.Background;
            copy.AnimationIterations = iterations;
            copy.Quality = quality;
        }
        var resized = width != targetWidth || height != targetHeight;
        // 動畫壓縮輸出動畫 WebP（2026-12-18 由動畫 AVIF 改來）：
        // AVIF（libheif）把整段動畫集中在最後一次輸出才編碼，bg_03_ani.gif（1921×816、20 張）約需 104 秒，
        // 動畫 WebP 約 2.4 秒且檔案更小（451KB 對 552KB），各主流瀏覽器皆支援。
        // 有限循環與零延遲影格維持原本保守做法：保留原動畫格式。
        if (compress && iterations == 0 && delays.All(delay => delay > 0))
        {
            try
            {
                using var encoded = new MemoryStream();
                using (TrackEncoding(output, "WebP 壓縮影格", "WebP 完成輸出中", progress))
                    await output.WriteAsync(encoded, MagickFormat.WebP);
                var bytes = encoded.ToArray();
                progress?.Report("檢查壓縮結果", 0, 0);
                Validate(bytes, targetWidth, targetHeight, true);
                if (resized || bytes.Length < source.Length)
                    return new(bytes, ".webp", "image/webp", targetWidth, targetHeight, resized);
            }
            catch (MagickException) { /* Keep the animation if WebP cannot be encoded. */ }
            catch (InvalidDataException) { /* A static or mistimed result must never replace the animation. */ }
        }
        if (!resized)
            return Result(source, sourceFormat, targetWidth, targetHeight, false);

        // Resizing must not fall back to the oversized original or a single frame.
        using var fallback = new MemoryStream();
        using (TrackEncoding(output, $"重新輸出 {sourceFormat.ToString().ToUpperInvariant()} 影格", $"{sourceFormat.ToString().ToUpperInvariant()} 完成輸出中", progress))
            await output.WriteAsync(fallback, sourceFormat);
        var fallbackBytes = fallback.ToArray();
        progress?.Report("檢查輸出結果", 0, 0);
        Validate(fallbackBytes, targetWidth, targetHeight, true);
        return Result(fallbackBytes, sourceFormat, targetWidth, targetHeight, true);
    }

    /// <summary>
    /// ImageMagick 的編碼器每處理一個影格會對該影格觸發 Progress，用影格索引換算成「第 N / 總 M 張」。
    /// 有些編碼器（例如 AVIF／libheif）逐格事件只代表影格「已送進編碼器」，真正的壓縮集中在最後一次輸出，
    /// 因此送完倒數第二張後改顯示 finalStage（不顯示張數），避免畫面看起來卡在最後一張。
    /// </summary>
    private static IDisposable? TrackEncoding(MagickImageCollection output, string stage, string finalStage, UploadProcessingProgress? progress)
    {
        if (progress == null) return null;
        var count = output.Count;
        var done = 0;
        progress.Report(stage, 0, count);
        var handlers = new List<(IMagickImage<byte> Frame, EventHandler<ProgressEventArgs> Handler)>(count);
        for (var i = 0; i < count; i++)
        {
            var completed = i + 1;
            EventHandler<ProgressEventArgs> handler = (_, _) =>
            {
                // 只往前推進；同一影格的多次回報不會讓數字倒退。
                int seen;
                do
                {
                    seen = Volatile.Read(ref done);
                    if (completed <= seen) return;
                } while (Interlocked.CompareExchange(ref done, completed, seen) != seen);
                if (completed >= count - 1) progress.Report(finalStage);
                else progress.Report(stage, completed, count);
            };
            output[i].Progress += handler;
            handlers.Add((output[i], handler));
        }
        return new Unsubscribe(handlers);
    }

    private sealed class Unsubscribe(List<(IMagickImage<byte> Frame, EventHandler<ProgressEventArgs> Handler)> handlers) : IDisposable
    {
        public void Dispose()
        {
            foreach (var (frame, handler) in handlers) frame.Progress -= handler;
        }
    }

    private void Validate(byte[] bytes, uint expectedWidth, uint expectedHeight, bool checkIterations)
    {
        using var decoded = new MagickImageCollection(bytes);
        if (decoded.Count != Frames.Count || (checkIterations && decoded[0].AnimationIterations != iterations))
            throw new InvalidDataException("動畫圖片轉檔未保留完整影格或循環設定。");
        // WebP 動畫影格可能只存變動區塊，先還原成完整畫面再比對尺寸。
        decoded.Coalesce();
        for (var i = 0; i < decoded.Count; i++)
        {
            var frame = decoded[i];
            var milliseconds = frame.AnimationDelay * 1000d / Math.Max(1, frame.AnimationTicksPerSecond);
            var expectedMilliseconds = delays[i] * 1000d / NormalizedTicksPerSecond;
            if (frame.Width != expectedWidth || frame.Height != expectedHeight || Math.Abs(milliseconds - expectedMilliseconds) > 1)
                throw new InvalidDataException("動畫圖片轉檔後尺寸或播放時間不符。");
        }
    }

    private static Output Result(byte[] bytes, MagickFormat format, uint width, uint height, bool resized) => format switch
    {
        MagickFormat.Gif => new(bytes, ".gif", "image/gif", width, height, resized),
        MagickFormat.WebP => new(bytes, ".webp", "image/webp", width, height, resized),
        MagickFormat.Avif => new(bytes, ".avif", "image/avif", width, height, resized),
        _ => throw new InvalidOperationException("不支援的動畫圖片格式。")
    };

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Frames.Dispose();
        Gate.Release();
    }
}
