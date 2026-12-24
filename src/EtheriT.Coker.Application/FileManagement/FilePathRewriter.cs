using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.FileManagement;

/// <summary>檔案或資料夾的一次路徑變更；路徑都相對於網站的上傳目錄，以 / 分隔且不含開頭的 /。</summary>
internal sealed record FilePathRule(string OldPath, string NewPath, bool IsDirectory)
{
    internal bool Matches(string path) => IsDirectory
        ? path.StartsWith(OldPath + "/", StringComparison.OrdinalIgnoreCase)
        : path.Equals(OldPath, StringComparison.OrdinalIgnoreCase);

    internal string Apply(string path) => NewPath + path[OldPath.Length..];
}

/// <summary>
/// 把文字中的站內檔案路徑換成新路徑。內容可能是 HTML、CSS 或 JSON，路徑會以網址編碼、HTML 編碼或
/// JSON 跳脫的形式出現：先還原成一般文字比對，再依原本的寫法換掉對應的原文，其他文字不變。
/// </summary>
internal sealed class FilePathRewriter
{
    private static readonly Regex JsonEscape = new(@"\\+u(?<hex>[0-9a-fA-F]{4})|\\+/", RegexOptions.Compiled);
    private static readonly Regex HtmlEntity = new(@"&(?:#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z][A-Za-z0-9]{1,31});", RegexOptions.Compiled);
    private static readonly Regex PercentRun = new(@"(?:%[0-9a-fA-F]{2})+", RegexOptions.Compiled);

    private readonly HashSet<string> hosts;
    private readonly List<(FilePathRule Rule, Regex Pattern)> patterns;

    /// <param name="siteHosts">本站使用的網域；其他網域的相同路徑不是本站檔案，不會變更。</param>
    /// <param name="otherPaths">本站其他檔案的路徑，避免把檔名開頭相同的另一個檔案換掉。</param>
    internal FilePathRewriter(string orgName, IEnumerable<string> siteHosts, IEnumerable<FilePathRule> rules,
        IEnumerable<string>? otherPaths = null)
    {
        hosts = siteHosts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var others = otherPaths?.ToArray() ?? [];
        patterns = rules.Select(rule =>
        {
            var end = "(?=/)";
            if (!rule.IsDirectory)
            {
                var longer = others.Where(path => path.Length > rule.OldPath.Length
                        && path.StartsWith(rule.OldPath, StringComparison.OrdinalIgnoreCase))
                    .Select(path => Regex.Escape(path[rule.OldPath.Length..])).Distinct().ToArray();
                end = @"(?![A-Za-z0-9_\-]|\.[A-Za-z0-9])" + (longer.Length > 0 ? $"(?!{string.Join('|', longer)})" : "");
            }
            return (rule, new Regex(
                @"(?:(?:https?:)?//(?<host>[^/\s""'<>()]+)|(?<![A-Za-z0-9_\-:/]))/upload/"
                + $"(?<org>{Regex.Escape(orgName)}/)?(?<path>{Regex.Escape(rule.OldPath)}){end}",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }).ToList();
    }

    internal (string Text, int Count) Rewrite(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("upload", StringComparison.OrdinalIgnoreCase))
            return (text ?? "", 0);
        var decoded = Decode(text);
        var changes = new List<(int From, int To, string Value)>();
        foreach (var (rule, pattern) in patterns)
        {
            foreach (Match match in pattern.Matches(decoded.Text))
            {
                if (match.Groups["host"].Success && !match.Groups["org"].Success
                    && !hosts.Contains(match.Groups["host"].Value.Split(':')[0]))
                    continue;
                var path = match.Groups["path"];
                var raw = text[decoded.Start[match.Index]..decoded.End[match.Index + match.Length - 1]];
                // 整個欄位就是一個路徑時照原樣存放；放在內容中的路徑要避開會截斷網址的字元。
                var plain = match.Index == 0 && !match.Groups["host"].Success && !raw.Contains('%') && text.IndexOfAny(['<', '>', '"', '\'', '{', '\n']) < 0;
                var value = plain ? rule.NewPath : Encode(rule.NewPath, raw);
                changes.Add((decoded.Start[path.Index], decoded.End[path.Index + path.Length - 1], value));
            }
        }
        var output = new StringBuilder(text.Length);
        var copied = 0;
        var count = 0;
        foreach (var change in changes.OrderBy(item => item.From))
        {
            if (change.From < copied) continue;
            output.Append(text, copied, change.From - copied).Append(change.Value);
            copied = change.To;
            count++;
        }
        return count == 0 ? (text, 0) : (output.Append(text, copied, text.Length - copied).ToString(), count);
    }

    private static string Encode(string path, string raw)
    {
        var escapeAll = raw.Contains('%');
        var separator = raw.Contains("%2F", StringComparison.OrdinalIgnoreCase) ? "%2F" : "/";
        return string.Join(separator, path.Split('/').Select(segment => escapeAll
            ? Uri.EscapeDataString(segment)
            : string.Concat(segment.Select(value => char.IsWhiteSpace(value) || "\"'()<>#?%&\\,;".Contains(value)
                ? string.Concat(Encoding.UTF8.GetBytes([value]).Select(item => $"%{item:X2}"))
                : value.ToString()))));
    }

    // Start／End 記錄每個還原後的字元對應原文的哪一段。
    private sealed record Decoded(string Text, int[] Start, int[] End);

    private static Decoded Decode(string text)
    {
        var decoded = new Decoded(text, Enumerable.Range(0, text.Length).ToArray(), Enumerable.Range(1, text.Length).ToArray());
        decoded = Replace(decoded, JsonEscape, match => match.Groups["hex"].Success
            ? ((char)Convert.ToInt32(match.Groups["hex"].Value, 16)).ToString() : "/");
        // 屬性裡的 HTML 可能編碼兩次。
        decoded = Replace(decoded, HtmlEntity, match => WebUtility.HtmlDecode(match.Value));
        decoded = Replace(decoded, HtmlEntity, match => WebUtility.HtmlDecode(match.Value));
        return DecodePercent(decoded);
    }

    private static Decoded Replace(Decoded source, Regex pattern, Func<Match, string> convert)
    {
        var matches = pattern.Matches(source.Text);
        if (matches.Count == 0) return source;
        var builder = new Builder(source);
        foreach (Match match in matches)
        {
            builder.CopyTo(match.Index);
            builder.Add(convert(match), match.Index, match.Length);
        }
        return builder.Finish();
    }

    private static Decoded DecodePercent(Decoded source)
    {
        var matches = PercentRun.Matches(source.Text);
        if (matches.Count == 0) return source;
        var builder = new Builder(source);
        foreach (Match match in matches)
        {
            builder.CopyTo(match.Index);
            var bytes = Convert.FromHexString(match.Value.Replace("%", ""));
            for (var offset = 0; offset < bytes.Length;)
            {
                var valid = Rune.DecodeFromUtf8(bytes.AsSpan(offset), out var rune, out var used) == System.Buffers.OperationStatus.Done;
                var index = match.Index + offset * 3;
                // 不是 UTF-8 的位元組保留原文。
                if (valid) builder.Add(rune.ToString(), index, used * 3);
                else builder.CopyTo(index + used * 3);
                offset += used;
            }
        }
        return builder.Finish();
    }

    private sealed class Builder(Decoded source)
    {
        private readonly StringBuilder text = new(source.Text.Length);
        private readonly List<int> start = new(source.Text.Length);
        private readonly List<int> end = new(source.Text.Length);
        private int position;

        internal void CopyTo(int index)
        {
            text.Append(source.Text, position, index - position);
            for (; position < index; position++)
            {
                start.Add(source.Start[position]);
                end.Add(source.End[position]);
            }
        }

        internal void Add(string value, int index, int length)
        {
            text.Append(value);
            for (var i = 0; i < value.Length; i++)
            {
                start.Add(source.Start[index]);
                end.Add(source.End[index + length - 1]);
            }
            position = index + length;
        }

        internal Decoded Finish()
        {
            CopyTo(source.Text.Length);
            return new(text.ToString(), start.ToArray(), end.ToArray());
        }
    }
}
