using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto.Files;

namespace EtheriT.Coker.Application;

public partial class FileUploadAppService
{
    private const int InlineImageMaxBytes = 10 * 1024 * 1024;
    private const int InlineImagesMaxBytes = 25 * 1024 * 1024;
    private const int InlineImageMaxCount = 50;
    private const string InlineImagePrefix = "data:image/";

    // 前台不可出現內嵌圖片：HTML 與 CSS 內的內嵌圖片都存成本站檔案，再換成網址。
    // Called only after the owning content service has checked write permission.
    // No remote URL or browser-local blob is downloaded by this conversion.
    public async Task<(string Html, string Css)> NormalizeInlineImagesAsync(string? html, string? css)
    {
        html ??= "";
        css ??= "";
        var batch = new InlineImageBatch();

        // 呼叫端可能傳入已編碼的 HTML，處理後維持原本的編碼狀態。
        var encoded = !html.Contains('<') && html.Contains("&lt;", StringComparison.OrdinalIgnoreCase);
        var markup = encoded ? WebUtility.HtmlDecode(html) : html;
        HtmlDocument? doc = null;
        if (markup.Contains("data:", StringComparison.OrdinalIgnoreCase)
            || markup.Contains("blob:", StringComparison.OrdinalIgnoreCase))
        {
            doc = new HtmlDocument();
            doc.LoadHtml(markup);
            CollectInlineHtmlImages(doc, batch);
        }
        var htmlChanges = batch.Replacements.Count;
        var newCss = css;
        CollectInlineCssImages(css, batch, null, keepQuotes: true, value => newCss = value);
        if (batch.Replacements.Count == 0) return (html, css);

        if (batch.Images.Values.Any(image => image.IsSvg) && !fileAllow.Ext.Contains("image/svg+xml"))
            throw new InvalidOperationException("網站未開放 SVG 圖片。請改用 PNG。");

        // Validate ALL inputs before creating files; identical image bytes share one
        // site-scoped content name, including across retries and repeated saves.
        var paths = await SaveInlineImagesAsync(batch.Images);
        foreach (var replace in batch.Replacements) replace(paths);
        if (htmlChanges > 0)
        {
            html = doc!.DocumentNode.OuterHtml;
            if (encoded) html = WebUtility.HtmlEncode(html);
        }
        return (html, newCss);
    }

    private sealed class InlineImageBatch
    {
        public List<Action<IReadOnlyDictionary<string, string>>> Replacements { get; } = new();
        public Dictionary<string, (byte[] Bytes, bool IsSvg)> Images { get; } = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);
        private long totalBytes;
        private int count;

        // 回傳圖片代號，存檔後用代號換成網址。
        public string Add(string source, string where)
        {
            if (sources.TryGetValue(source, out var key))
            {
                if (key != StringHandler.EmptyImagePath) CountImage();
                return key;
            }
            var (bytes, isSvg) = DecodeInlineImage(source, where);
            if (isSvg && InlineSvg.IsEditorPlaceholder(bytes))
            {
                // 空圖片全站共用同一個檔案，不另存。
                sources.Add(source, StringHandler.EmptyImagePath);
                return StringHandler.EmptyImagePath;
            }
            CountImage();
            if (isSvg)
                bytes = InlineSvg.Clean(bytes)
                    ?? throw new InvalidOperationException($"{where}的 SVG 內容有誤，無法讀取。請重新匯出，或改用 PNG。");
            key = Convert.ToHexString(SHA256.HashData(bytes));
            if (Images.TryAdd(key, (bytes, isSvg)))
            {
                totalBytes += bytes.Length;
                if (totalBytes > InlineImagesMaxBytes)
                    throw new InvalidOperationException("內嵌圖片合計超過 25 MB。請先上傳圖片，再放入內容。");
            }
            sources.Add(source, key);
            return key;
        }

        private void CountImage()
        {
            if (++count > InlineImageMaxCount)
                throw new InvalidOperationException("內嵌圖片超過 50 張。請先上傳圖片，再放入內容。");
        }
    }

    private static void CollectInlineHtmlImages(HtmlDocument doc, InlineImageBatch batch)
    {
        var index = 0;
        foreach (var node in doc.DocumentNode.Descendants())
        {
            if (node.Name.Equals("style", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var text in node.ChildNodes.OfType<HtmlTextNode>())
                    CollectInlineCssImages(text.Text, batch, null, keepQuotes: true, value => text.Text = value);
                continue;
            }
            foreach (var attribute in node.Attributes)
            {
                var name = attribute.Name.ToLowerInvariant();
                var source = HtmlEntity.DeEntitize(attribute.Value ?? "").Trim();
                var isSourceSet = name is "srcset" or "imagesrcset";
                if ((name == "src" || isSourceSet) && source.Contains("blob:", StringComparison.OrdinalIgnoreCase)
                    && (isSourceSet || source.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException(
                        $"{DescribeHtmlImage(node, ++index)}是瀏覽器暫存圖片，無法存檔。請重新上傳圖片。");

                if (name == "style")
                {
                    if (source.Contains(InlineImagePrefix, StringComparison.OrdinalIgnoreCase))
                        CollectInlineCssImages(source, batch, DescribeHtmlImage(node, index + 1), keepQuotes: false,
                            value => SetAttribute(attribute, value));
                }
                else if (isSourceSet)
                {
                    if (source.Contains("data:", StringComparison.OrdinalIgnoreCase))
                        CollectSourceSetImages(attribute, source, batch, DescribeHtmlImage(node, ++index));
                }
                else if (source.StartsWith(name == "src" ? "data:" : InlineImagePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    var key = batch.Add(source, DescribeHtmlImage(node, ++index));
                    batch.Replacements.Add(paths => attribute.Value = PathOf(paths, key));
                }
            }
        }
    }

    private static void CollectSourceSetImages(HtmlAttribute attribute, string source, InlineImageBatch batch, string where)
    {
        // 網址到空白為止；data: 內容本身含逗號，不能用逗號切開。
        var segments = new List<(int Start, int Length, string Key)>();
        foreach (Match match in Regex.Matches(source, @"(?<=^|[\s,])data:\S+", RegexOptions.IgnoreCase))
        {
            var value = match.Value.TrimEnd(',');
            segments.Add((match.Index, value.Length, batch.Add(value, where)));
        }
        if (segments.Count > 0)
            batch.Replacements.Add(paths => SetAttribute(attribute, ReplaceSegments(source, segments, paths)));
    }

    // where 為 null 時，用圖片所在的 CSS 選取器說明位置。
    private static void CollectInlineCssImages(string css, InlineImageBatch batch, string? where, bool keepQuotes, Action<string> apply)
    {
        var segments = new List<(int Start, int Length, string Key)>();
        var position = 0;
        while ((position = css.IndexOf(InlineImagePrefix, position, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var before = position - 1;
            while (before >= 0 && char.IsWhiteSpace(css[before])) before--;
            var opening = before < 0 ? '\0' : css[before];
            if (opening is not ('"' or '\'' or '('))
            {
                position += InlineImagePrefix.Length;
                continue;
            }
            var closing = opening == '(' ? ')' : opening;
            var end = position;
            while (end < css.Length && css[end] != closing) end += css[end] == '\\' ? 2 : 1;
            if (end >= css.Length) break;

            var source = UnescapeCss(css[position..end]).Trim();
            var key = batch.Add(source, where ?? DescribeCssImage(css, position));
            // HTML 屬性內不留引號，避免內容再次解碼時截斷屬性。
            if (keepQuotes || opening == '(') segments.Add((position, end - position, key));
            else segments.Add((before, end - before + 1, key));
            position = end + 1;
        }
        if (segments.Count > 0)
            batch.Replacements.Add(paths => apply(ReplaceSegments(css, segments, paths)));
    }

    private static string ReplaceSegments(string text, List<(int Start, int Length, string Key)> segments,
        IReadOnlyDictionary<string, string> paths)
    {
        var output = new StringBuilder();
        var position = 0;
        foreach (var (start, length, key) in segments)
        {
            output.Append(text, position, start - position).Append(PathOf(paths, key));
            position = start + length;
        }
        return output.Append(text, position, text.Length - position).ToString();
    }

    private static string PathOf(IReadOnlyDictionary<string, string> paths, string key) =>
        key == StringHandler.EmptyImagePath ? key : paths[key];

    private static void SetAttribute(HtmlAttribute attribute, string value)
    {
        attribute.QuoteType = AttributeValueQuote.DoubleQuote;
        attribute.Value = value.Replace("&", "&amp;").Replace("\"", "&quot;");
    }

    private static string UnescapeCss(string value) => !value.Contains('\\') ? value
        : Regex.Replace(value, @"\\(?:(\r\n|[\n\r\f])|([0-9a-fA-F]{1,6})\s?|(.))", match =>
        {
            if (match.Groups[1].Success) return "";
            if (match.Groups[3].Success) return match.Groups[3].Value;
            var code = int.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Rune.IsValid(code) ? new Rune(code).ToString() : "\uFFFD";
        });

    private static string DescribeHtmlImage(HtmlNode node, int index)
    {
        var alt = ShortLabel(HtmlEntity.DeEntitize(node.GetAttributeValue("alt", "")));
        return alt.Length > 0 ? $"第 {index} 張內嵌圖片「{alt}」" : $"第 {index} 張內嵌圖片";
    }

    private static string DescribeCssImage(string css, int position)
    {
        var open = css.LastIndexOf('{', position);
        var start = open <= 0 ? -1 : css.LastIndexOfAny(new[] { '{', '}', ';' }, open - 1);
        var selector = open <= 0 ? "" : Regex.Replace(css[(start + 1)..open], @"/\*.*?\*/", "", RegexOptions.Singleline);
        selector = ShortLabel(selector);
        return selector.Length > 0 ? $"樣式「{selector}」的內嵌圖片" : "樣式中的內嵌圖片";
    }

    // 訊息會直接顯示在提示視窗，去掉可能被當成 HTML 的字元。
    private static string ShortLabel(string value)
    {
        var text = Regex.Replace(Regex.Replace(value, "[<>&\"'`]", ""), @"\s+", " ").Trim();
        return text.Length <= 40 ? text : text[..(char.IsHighSurrogate(text[39]) ? 39 : 40)] + "…";
    }

    private async Task<Dictionary<string, string>> SaveInlineImagesAsync(Dictionary<string, (byte[] Bytes, bool IsSvg)> images)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        if (images.Count == 0) return paths;
        var websiteId = await loginUserData.GetWebsiteId();
        var orgName = await loginUserData.GetWebsiteOrgName();
        foreach (var (key, image) in images)
        {
            var sourcePath = "inline-image:" + key;
            var sourceKey = CreateCanvasImageSourceKey(websiteId, sourcePath);
            var gate = AtomicFileLocks.GetOrAdd($"canvas-image-import:{websiteId}:{sourceKey:N}", _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                var fileStem = "inline-image-" + key.ToLowerInvariant();
                var saved = await FindInlineImageByContentAsync(websiteId, orgName, fileStem, sourcePath)
                    ?? await FindExistingCanvasImportAsync(websiteId, orgName, sourcePath, sourceKey);
                if (saved == null)
                {
                    using var stream = new MemoryStream(image.Bytes, writable: false);
                    // A recycled image may be reinserted later. Give a new upload its own
                    // identity; deduplication uses the content name, not a reused GuidKey.
                    saved = image.IsSvg
                        ? await SaveCanvasFileAsync(stream, $"{fileStem}.svg", "image/svg+xml", sourcePath, sourceKey, usePerUploadSourceKey: true)
                        : await SaveCanvasImageAsync(stream, fileStem, sourcePath, sourceKey, usePerUploadSourceKey: true);
                }
                paths.Add(key, saved.Path!);
            }
            finally { gate.Release(); }
        }
        return paths;
    }

    private async Task<FileItemDto?> FindInlineImageByContentAsync(long websiteId, string orgName, string fileStem, string sourcePath)
    {
        var prefix = fileStem + ".";
        var files = await db.FileUploads.AsNoTracking()
            .Where(file => file.FK_WebsiteId == websiteId && !file.IsDeleted
                && file.ContentType.StartsWith("image/") && file.OriginalFileName.StartsWith(prefix))
            .OrderByDescending(file => file.Id).ToListAsync();
        foreach (var file in files)
        {
            // A user-supplied filename is not proof that its bytes match this digest.
            if (file.GuidKey != CreateCanvasImageSourceKey(websiteId, sourcePath + "#upload:" + file.Id)) continue;
            if (string.IsNullOrWhiteSpace(file.DownloadFileName)) continue;
            var physical = uploadPathResolver.GetPhysicalPathFromDownloadFileName(orgName, file.DownloadFileName);
            if (File.Exists(physical))
                return new FileItemDto { Id = file.Id, Guid = file.GuidKey,
                    Name = file.OriginalFileName, Path = ApplyOrgToUploadPath(file.DownloadFileName, orgName) };
        }
        return null;
    }

    private static (byte[] Bytes, bool IsSvg) DecodeInlineImage(string source, string where)
    {
        var comma = source.IndexOf(',');
        if (comma < 0 || comma > 128)
            throw new InvalidOperationException($"{where}內容不完整。請重新上傳圖片。");
        var header = source[5..comma].Split(';');
        var mime = header[0].Trim().ToLowerInvariant();
        var isSvg = mime == "image/svg+xml";
        if (!isSvg && mime is not ("image/png" or "image/jpeg" or "image/jpg" or "image/gif" or "image/webp" or "image/bmp"))
            throw new InvalidOperationException($"{where}使用 {InlineFormatName(mime)} 格式，不支援。請改用 PNG 或 JPG 圖片。");
        var encoded = source[(comma + 1)..];
        // Percent escapes can expand each Base64 byte to three characters.
        if (encoded.Length > ((InlineImageMaxBytes + 2L) / 3 * 4 + 1024) * 3)
            throw new InvalidOperationException($"{where}超過 10 MB。請縮小後重新上傳。");
        byte[] bytes;
        try
        {
            if (header.Skip(1).Any(value => value.Equals("base64", StringComparison.OrdinalIgnoreCase)))
            {
                var base64 = Uri.UnescapeDataString(encoded);
                if (base64.Length > (InlineImageMaxBytes + 2L) / 3 * 4 + 1024)
                    throw new InvalidOperationException($"{where}超過 10 MB。請縮小後重新上傳。");
                bytes = Convert.FromBase64String(base64);
            }
            else
            {
                // Decode data:image/...,%89PNG... as raw octets, never UTF-8 text.
                using var decoded = new MemoryStream();
                for (var i = 0; i < encoded.Length; i++)
                {
                    if (encoded[i] == '%')
                    {
                        if (i + 2 >= encoded.Length) throw new FormatException();
                        decoded.WriteByte(Convert.ToByte(encoded.Substring(i + 1, 2), 16));
                        i += 2;
                    }
                    else if (encoded[i] <= 127) decoded.WriteByte((byte)encoded[i]);
                    else if (isSvg && Rune.TryGetRuneAt(encoded, i, out var rune))
                    {
                        // 未編碼的 SVG 可直接含有中文等文字。
                        decoded.Write(Encoding.UTF8.GetBytes(rune.ToString()));
                        i += rune.Utf16SequenceLength - 1;
                    }
                    else throw new FormatException();
                    if (decoded.Length > InlineImageMaxBytes)
                        throw new InvalidOperationException($"{where}超過 10 MB。請縮小後重新上傳。");
                }
                bytes = decoded.ToArray();
            }
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            throw new InvalidOperationException($"{where}內容損壞。請重新上傳圖片。");
        }
        if (bytes.Length == 0 || bytes.Length > InlineImageMaxBytes)
            throw new InvalidOperationException($"{where}沒有內容，或超過 10 MB。請重新上傳圖片。");

        if (isSvg) return (bytes, true);

        // Check raster signatures before ImageMagick sees the bytes, preventing
        // SVG/XML or other document formats from invoking a different decoder.
        var actualMime = bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? "image/png"
            : bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255 ? "image/jpeg"
            : bytes.Length >= 6 && (System.Text.Encoding.ASCII.GetString(bytes, 0, 6) is "GIF87a" or "GIF89a") ? "image/gif"
            : bytes.Length >= 12 && System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP" ? "image/webp"
            : bytes.Length >= 2 && bytes[0] == 66 && bytes[1] == 77 ? "image/bmp" : "";
        if (actualMime != (mime == "image/jpg" ? "image/jpeg" : mime))
            throw new InvalidOperationException($"{where}標示為 {InlineFormatName(mime)}，實際內容不符。請重新上傳圖片。");
        try
        {
            var info = new MagickImageInfo(bytes);
            if (info.Width == 0 || info.Height == 0 || (ulong)info.Width * info.Height > 40000000)
                throw new InvalidOperationException($"{where}尺寸過大。請縮小後重新上傳。");
        }
        catch (MagickException)
        {
            throw new InvalidOperationException($"{where}內容損壞。請重新上傳圖片。");
        }
        return (bytes, false);
    }

    private static string InlineFormatName(string mime)
    {
        var name = Regex.Replace(mime[(mime.IndexOf('/') + 1)..], "^(x-|vnd\\.)|[^a-z0-9.+-]", "").ToUpperInvariant();
        return name switch
        {
            "" => "不明",
            "ICON" or "MICROSOFT.ICON" => "ICO",
            _ => name.Length <= 20 ? name : name[..20]
        };
    }
}
