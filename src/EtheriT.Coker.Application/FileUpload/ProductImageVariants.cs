using ImageMagick;
using Microsoft.AspNetCore.Http;

namespace EtheriT.Coker.Application;

// Same original / display / thumbnail order as FileListManager.compressImage.
public sealed class ProductImageVariants : IDisposable
{
    private readonly List<Stream> streams = [];
    public IList<IFormFile> Files { get; } = new List<IFormFile>();
    public static (int Width, uint Quality) DisplayPolicy(int width) => width < 500 ? (500, 50u) : width < 1000 ? (800, 70u) : (1000, 80u);
    public static async Task<ProductImageVariants> CreateAsync(IFormFile original)
    {
        using var input = original.OpenReadStream();
        if (!AnimatedRasterImage.IsAnimated(input)) return Create(original);
        using var animation = await AnimatedRasterImage.ReadAsync(input);
        var result = new ProductImageVariants();
        try
        {
            result.Files.Add(original);
            var policy = DisplayPolicy((int)animation.Frames[0].Width);
            foreach (var edge in new[] { policy.Width, 300 })
            {
                var output = await animation.EncodeAsync(edge, false);
                var stream = new MemoryStream(output.Bytes);
                result.streams.Add(stream);
                result.Files.Add(new FormFile(stream, 0, stream.Length, "files",
                    Path.GetFileNameWithoutExtension(original.FileName) + output.Extension)
                { Headers = new HeaderDictionary(), ContentType = output.ContentType });
            }
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public static ProductImageVariants Create(IFormFile original)
    {
        var result = new ProductImageVariants();
        try
        {
            if (original.ContentType is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/avif")) throw new InvalidOperationException("商品圖片格式不支援。");
            using var input = original.OpenReadStream();
            if (AnimatedRasterImage.IsAnimated(input))
                throw new InvalidOperationException("動畫圖片需使用多影格尺寸處理流程。");
            using var image = new MagickImage(input);
            if ((ulong)image.Width * image.Height > 16000000) throw new InvalidOperationException("商品圖片最多1600萬像素。");
            image.AutoOrient();
            result.Files.Add(original);
            var policy = DisplayPolicy((int)image.Width);
            result.Add(image, original, policy.Width, policy.Quality);
            result.Add(image, original, 300, 90);
            return result;
        }
        catch { result.Dispose(); throw; }
    }
    private void Add(MagickImage source, IFormFile original, int width, uint quality)
    {
        using var variant = source.Clone();
        variant.Resize((uint)width, 0);
        variant.Quality = quality;
        var stream = new MemoryStream(variant.ToByteArray()); streams.Add(stream);
        Files.Add(new FormFile(stream, 0, stream.Length, "files", original.FileName) { Headers = new HeaderDictionary(), ContentType = original.ContentType });
    }
    public void Dispose() { foreach (var stream in streams) stream.Dispose(); }
}
