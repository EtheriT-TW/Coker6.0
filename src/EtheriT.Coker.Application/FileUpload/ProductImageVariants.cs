using ImageMagick;
using Microsoft.AspNetCore.Http;

namespace EtheriT.Coker.Application;

// Same original / display / thumbnail order as FileListManager.compressImage.
public sealed class ProductImageVariants : IDisposable
{
    private readonly List<Stream> streams = [];
    public IList<IFormFile> Files { get; } = new List<IFormFile>();
    public static (int Width, uint Quality) DisplayPolicy(int width) => width < 500 ? (500, 50u) : width < 1000 ? (800, 70u) : (1000, 80u);
    public static ProductImageVariants Create(IFormFile original)
    {
        var result = new ProductImageVariants();
        try
        {
            if (original.ContentType is not ("image/png" or "image/jpeg" or "image/webp")) throw new InvalidOperationException("商品圖片格式不支援。");
            using var input = original.OpenReadStream();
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
