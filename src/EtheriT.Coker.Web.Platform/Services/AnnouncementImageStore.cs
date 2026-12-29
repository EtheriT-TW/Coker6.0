using EtheriT.Coker.Application.Shared.Announcement;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Web.Platform.Services;

/// <summary>圖片不能儲存的原因；Message 直接顯示給使用者。</summary>
public sealed class AnnouncementImageException(string message) : Exception(message);

/// <summary>公告圖片存檔，資料夾由 VirtualDirectory:Announcements 設定。</summary>
public sealed partial class AnnouncementImageStore(IConfiguration configuration, ILogger<AnnouncementImageStore> logger)
{
    public const int MaxBytes = 10 * 1024 * 1024;
    private const string SupportedFormats = "JPG、PNG、GIF、WebP 或 AVIF";

    /// <summary>存成檔案並回傳相對網址。檔名用內容的雜湊值，同一張圖重複上傳只會有一個檔案。</summary>
    public async Task<string> SaveAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        if (bytes.Length > MaxBytes)
            throw new AnnouncementImageException($"圖片超過 {MaxBytes / 1024 / 1024} MB，請縮小後再上傳。");

        // 看檔案內容判斷格式，不相信副檔名與瀏覽器送來的類型
        var extension = DetectExtension(bytes)
            ?? throw new AnnouncementImageException($"不支援這個圖片格式，請改用 {SupportedFormats}。");

        var directory = AnnouncementFiles.GetDirectory(configuration)
            ?? throw new AnnouncementImageException("尚未設定公告圖片資料夾，請聯絡系統維護人員。");

        var fileName = Convert.ToHexStringLower(SHA256.HashData(bytes))[..32] + extension;
        var path = Path.Combine(directory, fileName);
        // 已有相同圖片時重新起算保留時間，避免還沒儲存就被每日清理刪掉
        if (!TryRenew(path))
        {
            Directory.CreateDirectory(directory);
            // 先寫暫存檔再改名，中途失敗才不會留下半張圖
            var temporaryPath = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken);
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        return $"{AnnouncementFiles.RequestPath}/{fileName}";
    }

    /// <summary>
    /// 把內嵌（data:）圖片存成檔案，並換成檔案網址；img 與 CSS 裡的都處理。
    /// 無法轉換的保留原樣，由 AnnouncementHtml 列為不能儲存的圖片。
    /// </summary>
    public async Task<string> StoreInlineImagesAsync(string html, CancellationToken cancellationToken)
    {
        var output = new StringBuilder();
        var position = 0;
        foreach (Match match in InlineImagePattern().Matches(html))
        {
            var bytes = Decode(match.Groups["data"].Value);
            if (bytes is null || DetectExtension(bytes) is null)
                continue;

            output.Append(html, position, match.Index - position);
            output.Append(await SaveAsync(bytes, cancellationToken));
            position = match.Index + match.Length;
        }

        return position == 0 ? html : output.Append(html, position, html.Length - position).ToString();
    }

    /// <summary>
    /// 讓內容用到的圖片重新起算保留時間。存檔前對舊內容與新內容各呼叫一次：
    /// 剛從公告移除的圖片仍會保留一段時間，之後反悔或貼到其他公告都不會破圖。
    /// </summary>
    public void Renew(string content)
    {
        if (AnnouncementFiles.GetDirectory(configuration) is not { } directory)
            return;

        foreach (var fileName in AnnouncementFiles.FindFileNames(content).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                TryRenew(Path.Combine(directory, fileName));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 只影響保留時間，不能因此擋下公告存檔
                logger.LogWarning(exception, "無法更新公告圖片的保留時間：{FileName}", fileName);
            }
        }
    }

    /// <summary>檔案不存在時回傳 false。</summary>
    private static bool TryRenew(string path)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static byte[]? Decode(string data)
    {
        try
        {
            return Convert.FromBase64String(Uri.UnescapeDataString(data));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? DetectExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ".jpg";
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ".png";
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) return ".gif";
        if (bytes.Length < 12) return null;
        if (bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return ".webp";
        if (bytes[4..12].SequenceEqual("ftypavif"u8) || bytes[4..12].SequenceEqual("ftypavis"u8)) return ".avif";
        return null;
    }

    [GeneratedRegex("data:image/[a-z0-9.+-]+(?:;[a-z0-9=_.-]+)*;base64,(?<data>(?:[a-z0-9+/=\\r\\n]|%[0-9a-f]{2})+)", RegexOptions.IgnoreCase)]
    private static partial Regex InlineImagePattern();
}
