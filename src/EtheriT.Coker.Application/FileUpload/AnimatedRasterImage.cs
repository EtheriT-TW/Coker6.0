using ImageMagick;
using ImageMagick.Formats;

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

    public async Task<Output> EncodeAsync(int maxEdge, bool compressAvif, uint quality = 80)
    {
        var targetWidth = width;
        var targetHeight = height;
        if (Math.Max(width, height) > maxEdge)
        {
            var scale = maxEdge / (double)Math.Max(width, height);
            targetWidth = Math.Max(1u, (uint)Math.Round(width * scale));
            targetHeight = Math.Max(1u, (uint)Math.Round(height * scale));
        }
        using var output = new MagickImageCollection();
        foreach (var frame in Frames)
        {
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
        // This ImageMagick AVIF writer does not serialize a finite repeat count.
        // Preserve finite-loop GIF/WebP in its original format instead.
        if (compressAvif && iterations == 0 && delays.All(delay => delay > 0))
        {
            try
            {
                foreach (var frame in output)
                    frame.Settings.SetDefines(new HeicWriteDefines { Chroma = HeicChroma.Chroma444, Speed = 6 });
                using var encoded = new MemoryStream();
                await output.WriteAsync(encoded, MagickFormat.Avif);
                var bytes = encoded.ToArray();
                Validate(bytes, targetWidth, targetHeight, false);
                if (resized || bytes.Length < source.Length)
                    return new(bytes, ".avif", "image/avif", targetWidth, targetHeight, resized);
            }
            catch (MagickException) { /* Keep the animation if AVIF cannot be encoded. */ }
            catch (InvalidDataException) { /* A static or mistimed result must never replace the animation. */ }
        }
        if (!resized)
            return Result(source, sourceFormat, targetWidth, targetHeight, false);

        // Resizing must not fall back to the oversized original or a single frame.
        using var fallback = new MemoryStream();
        await output.WriteAsync(fallback, sourceFormat);
        var fallbackBytes = fallback.ToArray();
        Validate(fallbackBytes, targetWidth, targetHeight, true);
        return Result(fallbackBytes, sourceFormat, targetWidth, targetHeight, true);
    }

    private void Validate(byte[] bytes, uint expectedWidth, uint expectedHeight, bool checkIterations)
    {
        using var decoded = new MagickImageCollection(bytes);
        if (decoded.Count != Frames.Count || (checkIterations && decoded[0].AnimationIterations != iterations))
            throw new InvalidDataException("動畫圖片轉檔未保留完整影格或循環設定。");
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
