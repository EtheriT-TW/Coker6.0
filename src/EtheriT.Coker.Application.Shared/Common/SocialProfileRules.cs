using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 官方社群連結（SEO 設定 → 官方社群），每個平台一個設定鍵，未來串接時可依平台延伸。
    /// 輸出為首頁 Organization 的 sameAs，讓搜尋引擎與 AI 確認這些帳號和網站是同一個品牌。
    /// </summary>
    public static class SocialProfileRules
    {
        public const long SettingGroupId = 12;
        /// <summary>其他平台：多筆「名稱＋網址」，以 JSON 陣列存在同一個設定，網址不限網域。</summary>
        public const string OthersKey = "SocialOthers";
        public const int MaximumOthers = 10;
        public const int OtherNameMaxLength = 30;

        public sealed record OtherProfile(string Name, string Url);

        private static readonly Platform OtherPlatform = new("", "其他平台", Array.Empty<string>());
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public sealed record Platform(string Key, string Name, string[] Hosts);

        /// <summary>順序即設定頁與 sameAs 的輸出順序。新增平台時同步 StoreSetSeed。</summary>
        public static readonly IReadOnlyList<Platform> Platforms = new[]
        {
            new Platform("SocialFacebook", "Facebook", new[] { "facebook.com", "fb.com", "fb.me" }),
            new Platform("SocialInstagram", "Instagram", new[] { "instagram.com" }),
            new Platform("SocialYouTube", "YouTube", new[] { "youtube.com", "youtu.be" }),
            new Platform("SocialLine", "LINE", new[] { "line.me", "lin.ee" }),
            new Platform("SocialX", "X", new[] { "x.com", "twitter.com" }),
            new Platform("SocialTikTok", "TikTok", new[] { "tiktok.com" }),
            new Platform("SocialThreads", "Threads", new[] { "threads.net", "threads.com" }),
            new Platform("SocialLinkedIn", "LinkedIn", new[] { "linkedin.com" })
        };

        /// <summary>儲存前整理其他平台：去掉空列，補 https://；回傳要存的 JSON（沒有資料時為空字串）。</summary>
        public static (string Json, string? Error) NormalizeOthers(string? raw)
        {
            var rows = ReadOthers(raw, out var readable);
            if (!readable) return (string.Empty, "其他平台資料格式錯誤");
            var result = new List<OtherProfile>();
            foreach (var row in rows)
            {
                var name = (row.Name ?? string.Empty).Trim();
                var url = (row.Url ?? string.Empty).Trim();
                if (name.Length == 0 && url.Length == 0) continue;
                if (name.Length == 0) return (string.Empty, "請填平台名稱");
                if (name.Length > OtherNameMaxLength) return (string.Empty, $"平台名稱最多 {OtherNameMaxLength} 字");
                if (url.Length == 0) return (string.Empty, $"請填 {name} 網址");
                var normalized = ToUrl(OtherPlatform, url);
                if (normalized == null) return (string.Empty, $"請填 {name} 網址");
                result.Add(new OtherProfile(name, normalized));
            }
            if (result.Count > MaximumOthers) return (string.Empty, $"其他平台最多 {MaximumOthers} 個");
            return (result.Count == 0 ? string.Empty : JsonSerializer.Serialize(result, JsonOptions), null);
        }

        /// <summary>讀取已存的其他平台；格式錯誤或無效網址略過。</summary>
        public static List<OtherProfile> ParseOthers(string? raw)
            => ReadOthers(raw, out _)
                .Select(row => (Name: (row.Name ?? string.Empty).Trim(), Url: ToUrl(OtherPlatform, row.Url)))
                .Where(row => row.Name.Length > 0 && row.Url != null)
                .Take(MaximumOthers)
                .Select(row => new OtherProfile(row.Name, row.Url!))
                .ToList();

        private sealed class OtherRow
        {
            public string? Name { get; set; }
            public string? Url { get; set; }
        }

        private static List<OtherRow> ReadOthers(string? raw, out bool readable)
        {
            readable = true;
            if (string.IsNullOrWhiteSpace(raw)) return new List<OtherRow>();
            try
            {
                return JsonSerializer.Deserialize<List<OtherRow>>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? new List<OtherRow>();
            }
            catch (JsonException)
            {
                readable = false;
                return new List<OtherRow>();
            }
        }

        public static Platform? Find(string? key)
            => Platforms.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal));

        /// <summary>儲存前整理：補 https://；不是該平台的網址時回傳錯誤訊息。空值回傳空字串。</summary>
        public static (string Url, string? Error) Normalize(Platform platform, string? raw)
        {
            var value = (raw ?? string.Empty).Trim();
            if (value.Length == 0) return (string.Empty, null);
            var url = ToUrl(platform, value);
            return url == null ? (value, $"請填 {platform.Name} 網址") : (url, null);
        }

        /// <summary>前台輸出：依平台順序取有效網址，略過無效的舊資料。</summary>
        public static List<string> Parse(Func<string, string?> valueOf)
        {
            var links = new List<string>();
            foreach (var platform in Platforms)
            {
                var url = ToUrl(platform, valueOf(platform.Key));
                if (url != null && !links.Contains(url, StringComparer.OrdinalIgnoreCase)) links.Add(url);
            }
            foreach (var other in ParseOthers(valueOf(OthersKey)))
            {
                if (!links.Contains(other.Url, StringComparer.OrdinalIgnoreCase)) links.Add(other.Url);
            }
            return links;
        }

        private static string? ToUrl(Platform platform, string? raw)
        {
            var value = (raw ?? string.Empty).Trim();
            if (value.Length == 0 || value.Any(char.IsWhiteSpace)) return null;
            if (value.StartsWith("//", StringComparison.Ordinal)) value = "https:" + value;
            else if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return null;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return null;
            var host = uri.Host.ToLowerInvariant();
            if (uri.HostNameType != UriHostNameType.Dns || !host.Contains('.')) return null;
            if (platform.Hosts.Length > 0 && !platform.Hosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal))) return null;
            // 只有網域沒有帳號路徑時不算官方帳號。
            if (platform.Hosts.Length > 0 && uri.AbsolutePath.Trim('/').Length == 0 && string.IsNullOrEmpty(uri.Query)) return null;
            return uri.AbsoluteUri.TrimEnd('/');
        }
    }
}
