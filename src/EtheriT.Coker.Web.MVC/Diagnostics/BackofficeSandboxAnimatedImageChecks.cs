using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AnimatedImages(BackofficeSandbox box)
    {
        // Real codecs/services, but only the sandbox's memory database and temporary files.
        box.Services.GetRequiredService<IOptions<VirtualDirectory>>().Value.FileAllow.Ext =
            new() { "image/png", "image/gif", "image/webp", "image/avif" };
        var service = box.Services.GetRequiredService<IFileUploadAppService>();
        var paths = box.Services.GetRequiredService<IUploadPathResolver>();
        var bytes = AnimationFixture(4200, 20);
        using var source = new MagickImageCollection(bytes);
        source.Coalesce();

        using var stream = new MemoryStream(bytes);
        var form = new FormFile(stream, 0, stream.Length, "files", "animation.gif")
        { Headers = new HeaderDictionary(), ContentType = "image/gif" };
        var uploaded = await service.uploadTempFiles(new List<IFormFile> { form });
        Require(uploaded.Success && uploaded.Files.Count == 1, "Animated upload failed.");
        var stored = await box.Db.FileUploads.AsNoTracking().SingleAsync(f => f.Id == uploaded.Files[0].Id);
        var physical = paths.GetPhysicalPathFromDownloadFileName("diagnostics", stored.DownloadFileName!);
        Require(stored.ContentType == "image/avif" && physical.EndsWith(".avif"), "GIF was not encoded as animated AVIF.");
        AssertAnimation(physical, source, 4096);

        // Re-uploading an animated AVIF must not enter the existing single-frame AVIF shortcut.
        await using (var avif = File.OpenRead(physical))
        {
            var again = await service.uploadTempFiles(new List<IFormFile>
            {
                new FormFile(avif, 0, avif.Length, "files", "again.avif")
                { Headers = new HeaderDictionary(), ContentType = "image/avif" }
            });
            Require(again.Success && again.Files.Count == 1, "Animated AVIF re-upload failed.");
            AssertAnimation(paths.GetPhysicalPathFromDownloadFileName("diagnostics", again.Files[0].Path!), source, 4096);
        }

        stream.Position = 0;
        var gallery = await service.uploadGalleryFiles(new List<IFormFile> { form });
        Require(gallery.Success && gallery.Files.Count == 1, "Animated gallery upload failed.");
        var item = gallery.Files[0];
        Require(!string.IsNullOrEmpty(item.MediumPath), "Gallery medium variant missing.");
        var largePath = paths.GetPhysicalPathFromDownloadFileName("diagnostics", item.Path!);
        var mediumPath = paths.GetPhysicalPathFromDownloadFileName("diagnostics", item.MediumPath!);
        AssertAnimation(largePath, source, 2048);
        AssertAnimation(mediumPath, source, 1600);
        using (var thumb = new MagickImage(paths.GetPhysicalPathFromDownloadFileName("diagnostics", item.ThumbnailPath!)))
            Require(thumb.Width <= 640, "Gallery thumbnail exceeds its size limit.");
        var ensured = await service.ensureGalleryImages(new[] { item.Path! });
        Require(ensured.Success && ensured.Files.Single().Id == item.Id, "Compliant animated gallery was recreated.");
        // Simulate an old static medium: ensure must regenerate the display animation.
        using (var still = source[0].Clone()) await still.WriteAsync(mediumPath, MagickFormat.Avif);
        var repaired = await service.ensureGalleryImages(new[] { item.Path! });
        Require(repaired.Success && repaired.Files.Single().Id != item.Id, "Static gallery medium was accepted for animated content.");
        AssertAnimation(paths.GetPhysicalPathFromDownloadFileName("diagnostics", repaired.Files.Single().MediumPath!), source, 1600);
        Require(!(await service.ensureGalleryImages(new[] { "/upload/other-site/htmlConten/foreign.gif" })).Success,
            "Foreign gallery source was accepted.");

        stream.Position = 0;
        var unconverted = await service.uploadMediaFiles(new List<IFormFile> { form },
            (int)FileBindTypeEnum.網站Logo, 999000001, 0, "Website", false);
        Require(unconverted.Success && unconverted.Files.Count == 3, "Server image variants missing.");
        for (var i = 0; i < unconverted.Files.Count; i++)
            AssertAnimation(paths.GetPhysicalPathFromDownloadFileName("diagnostics", unconverted.Files[i].Path!),
                source, new[] { 4096, 1000, 300 }[i]);

        var tinyBytes = AnimationFixture(16, 2, pad: false);
        using (var tiny = new MemoryStream(tinyBytes))
        using (var animation = await AnimatedRasterImage.ReadAsync(tiny))
        {
            var output = await animation.EncodeAsync(4096, true);
            Require(output.Extension == ".gif" && output.Bytes.SequenceEqual(tinyBytes),
                "A larger AVIF must retain the original GIF bytes.");
        }

        // A finite repeat count and zero-delay GIF cannot be safely mapped by this AVIF writer.
        foreach (var finite in new[] { true, false })
        {
            var original = AnimationFixture(16, 2, finite ? 3u : 0u, !finite);
            using var input = new MemoryStream(original);
            using var animation = await AnimatedRasterImage.ReadAsync(input);
            var preserved = await animation.EncodeAsync(4096, true);
            Require(preserved.Extension == ".gif" && preserved.Bytes.SequenceEqual(original),
                "Finite loops or zero delay must retain the original animation.");
            var resized = await animation.EncodeAsync(8, false);
            using var decoded = new MagickImageCollection(resized.Bytes);
            Require(decoded.Count == 2 && decoded[0].Width == 8 && decoded[0].AnimationIterations == (finite ? 3u : 0u),
                "Resizing changed a GIF repeat count or removed frames.");
            decoded.Coalesce();
            for (var i = 0; i < decoded.Count; i++)
            {
                using var expected = animation.Frames[i].Clone();
                expected.Resize(decoded[i].Width, decoded[i].Height);
                Require(expected.Compare(decoded[i], ErrorMetric.RootMeanSquared) < 0.08,
                    "GIF fallback changed partial-frame transparency or disposal.");
            }
        }

        using (var overLimit = new MemoryStream(AnimationFixture(2, 201)))
        {
            var rejected = false;
            try { using var unexpected = await AnimatedRasterImage.ReadAsync(overLimit); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Excessive animation frames were accepted.");
        }
        using (var corrupt = new MemoryStream(new byte[] { 1, 2, 3 }))
        {
            var invalid = await service.uploadGalleryFiles(new List<IFormFile>
            { new FormFile(corrupt, 0, 3, "files", "broken.gif") { Headers = new HeaderDictionary(), ContentType = "image/gif" } });
            Require(!invalid.Success && invalid.ErrorFiles.Count == 1, "Corrupt animation was reported as successful.");
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["WebConfig:SiteId"] = "999000001" }).Build();
        var download = new ImageDownloadAppService(box.Db, paths, config, NullLogger<ImageDownloadAppService>.Instance);
        var result = await download.PrepareAsync(uploaded.Files[0].Path, CancellationToken.None);
        Require(result.Success && result.PhysicalPath == physical && result.ContentType == "image/avif"
            && result.FileName.EndsWith(".avif"), "Downloading an animation used a static conversion.");
        using (var webp = new MemoryStream())
        {
            await source.WriteAsync(webp, MagickFormat.WebP);
            var webpPath = paths.GetPhysicalPath("diagnostics", "animated-download.webp");
            await File.WriteAllBytesAsync(webpPath, webp.ToArray());
            var downloaded = await download.PrepareAsync("/upload/animated-download.webp", CancellationToken.None);
            Require(downloaded.Success && downloaded.PhysicalPath == webpPath && downloaded.ContentType == "image/webp",
                "Downloading animated WebP lost its animation.");
        }
        var staticPath = paths.GetPhysicalPath("diagnostics", "static-download.avif");
        using (var still = new MagickImage(MagickColors.White, 16, 16)) await still.WriteAsync(staticPath);
        var staticDownload = await download.PrepareAsync("/upload/static-download.avif", CancellationToken.None);
        Require(staticDownload.Success && staticDownload.ContentType == "image/jpeg", "Static download behavior changed.");
        Require(!(await download.PrepareAsync("/upload/../escape.avif", CancellationToken.None)).Success,
            "Download accepted a traversal path.");
    }

    private static byte[] AnimationFixture(uint width, int count, uint iterations = 0, bool zeroDelay = false, bool pad = true)
    {
        using var frames = new MagickImageCollection();
        for (var i = 0; i < count; i++)
        {
            // Partial transparent frames exercise offset/disposal reconstruction.
            var frame = new MagickImage(i == 0 ? MagickColors.Transparent : i % 2 == 0 ? MagickColors.Red : MagickColors.Blue,
                i == 0 ? width : Math.Min(width, 8u), 4);
            frame.Page = new MagickGeometry(i == 0 ? 0 : i % (int)Math.Max(1, width - Math.Min(width, 8u) + 1), 0, width, 4);
            frame.AnimationDelay = zeroDelay ? 0u : (uint)(5 + i % 3 * 5);
            frame.AnimationTicksPerSecond = 100;
            frame.AnimationIterations = iterations;
            frame.GifDisposeMethod = i % 2 == 0 ? GifDisposeMethod.Background : GifDisposeMethod.Previous;
            frames.Add(frame);
        }
        // Padding after GIF's trailer makes a deterministic worthwhile compression case.
        var bytes = frames.ToByteArray(MagickFormat.Gif);
        return pad ? bytes.Concat(new byte[65536]).ToArray() : bytes;
    }

    private static void AssertAnimation(string path, MagickImageCollection source, int maxEdge)
    {
        using var actual = new MagickImageCollection(path);
        Require(actual.Count == source.Count && actual.Count > 1, "Animation frames were lost.");
        actual.Coalesce();
        for (var i = 0; i < actual.Count; i++)
        {
            Require(actual[i].Width <= maxEdge && actual[i].Height <= maxEdge, "Animation exceeds the resolution limit.");
            var time = actual[i].AnimationDelay * 1000d / Math.Max(1, actual[i].AnimationTicksPerSecond);
            var expectedTime = source[i].AnimationDelay * 1000d / Math.Max(1, source[i].AnimationTicksPerSecond);
            Require(Math.Abs(time - expectedTime) <= 1, "Frame timing changed.");
            using var expected = source[i].Clone();
            expected.Resize(actual[i].Width, actual[i].Height);
            Require(expected.Compare(actual[i], ErrorMetric.RootMeanSquared) < 0.08,
                "Coalesced animation appearance or transparency changed.");
        }
    }
}
