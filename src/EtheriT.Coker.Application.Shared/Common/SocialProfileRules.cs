using System;
using System.Collections.Generic;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 官方社群連結（SEO 設定 → 官方社群）。一行一個網址，輸出為首頁 Organization 的 sameAs，
    /// 讓搜尋引擎與 AI 確認這些帳號和網站是同一個品牌。
    /// </summary>
    public static class SocialProfileRules
    {
        public const long SettingGroupId = 12;
        public const string SettingKey = "SocialProfiles";
        public const int MaximumLinks = 20;

        private static readonly char[] Separators = { '\r', '\n', ' ', '\t', ',', '，', '、', ';', '；' };

        /// <summary>儲存前整理：補 https://、去重複；有不是網址的內容時回傳錯誤訊息。</summary>
        public static (List<string> Links, string? Error) Normalize(string? raw)
        {
            var links = new List<string>();
            foreach (var token in Tokens(raw))
            {
                var url = ToUrl(token);
                if (url == null) return (links, $"「{token}」不是網址");
                if (!links.Contains(url, StringComparer.OrdinalIgnoreCase)) links.Add(url);
            }
            if (links.Count > MaximumLinks) return (links, $"最多 {MaximumLinks} 個連結");
            return (links, null);
        }

        /// <summary>前台輸出：略過無效內容，不讓舊資料造成錯誤。</summary>
        public static List<string> Parse(string? raw)
        {
            var links = new List<string>();
            foreach (var token in Tokens(raw))
            {
                var url = ToUrl(token);
                if (url != null && !links.Contains(url, StringComparer.OrdinalIgnoreCase)) links.Add(url);
                if (links.Count >= MaximumLinks) break;
            }
            return links;
        }

        public static string Join(IEnumerable<string> links) => string.Join("\n", links);

        private static IEnumerable<string> Tokens(string? raw)
            => (raw ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private static string? ToUrl(string token)
        {
            var value = token.Trim().TrimEnd('/', '.', '。');
            if (value.Length == 0) return null;
            if (value.StartsWith("//", StringComparison.Ordinal)) value = "https:" + value;
            else if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return null;
            // 必須是網域（有點、不是 IP 或 localhost）
            if (uri.HostNameType != UriHostNameType.Dns || !uri.Host.Contains('.')) return null;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return null;
            return uri.AbsoluteUri.TrimEnd('/');
        }
    }
}
