using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.Shared.Common
{
    public sealed record LlmsTxtLink(string Title, string Url, string? Note = null);

    public sealed record LlmsTxtSection(string Title, IReadOnlyList<LlmsTxtLink> Links);

    public sealed class LlmsTxtContent
    {
        public string SiteName { get; set; } = string.Empty;
        public string? Summary { get; set; }
        /// <summary>摘要下方的條列重點（網址、聯絡方式、運費、退貨）。</summary>
        public List<string> Facts { get; set; } = new();
        public List<LlmsTxtSection> Sections { get; set; } = new();
    }

    /// <summary>
    /// 產生 /llms.txt（llmstxt.org 格式的 Markdown）：H1 站名、引言摘要、重點條列，再以 H2 分段列出連結。
    /// 只放導覽用的頁面、品牌與文章，不逐一列出商品（商品請看 sitemap.xml）。
    /// </summary>
    public static class LlmsTxtRules
    {
        public const int MaxSummaryLength = 300;
        public const int MaxNoteLength = 120;
        public const int MaxLinksPerSection = 200;

        public static string Compose(LlmsTxtContent content)
        {
            var builder = new StringBuilder();
            var siteName = OneLine(content.SiteName, 150);
            builder.Append("# ").Append(string.IsNullOrEmpty(siteName) ? "Website" : siteName).Append('\n');

            var summary = OneLine(content.Summary, MaxSummaryLength);
            if (!string.IsNullOrEmpty(summary))
                builder.Append('\n').Append("> ").Append(summary).Append('\n');

            var facts = content.Facts.Select(f => OneLine(f, MaxSummaryLength)).Where(f => f.Length > 0).ToList();
            if (facts.Count > 0)
            {
                builder.Append('\n');
                foreach (var fact in facts) builder.Append("- ").Append(fact).Append('\n');
            }

            foreach (var section in content.Sections)
            {
                var links = section.Links
                    .Where(l => !string.IsNullOrWhiteSpace(l.Url) && !string.IsNullOrWhiteSpace(l.Title))
                    .GroupBy(l => l.Url, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .Take(MaxLinksPerSection)
                    .ToList();
                if (links.Count == 0) continue;

                builder.Append('\n').Append("## ").Append(OneLine(section.Title, 100)).Append('\n').Append('\n');
                foreach (var link in links)
                {
                    var title = OneLine(link.Title, 150);
                    builder.Append("- [").Append(EscapeLinkText(title)).Append("](")
                        .Append(link.Url.Trim().Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29")).Append(')');
                    var note = OneLine(link.Note, MaxNoteLength);
                    if (!string.IsNullOrEmpty(note) && !string.Equals(note, title, StringComparison.Ordinal))
                        builder.Append(": ").Append(note);
                    builder.Append('\n');
                }
            }

            return builder.ToString();
        }

        /// <summary>去除 HTML 標籤與換行，合併空白，超過長度以「…」截斷。</summary>
        public static string OneLine(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var text = Regex.Replace(value, "<[^>]*>", " ");
            text = WebUtility.HtmlDecode(text);
            text = Regex.Replace(text, @"\s+", " ").Trim();
            if (text.Length > maxLength) text = text.Substring(0, Math.Max(0, maxLength - 1)).TrimEnd() + "…";
            return text;
        }

        private static string EscapeLinkText(string value)
            => value.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]");
    }
}
