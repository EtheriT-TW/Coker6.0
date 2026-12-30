using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Application.SharedTables;
using EtheriT.Coker.Web.Public.Services;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Web.Public.Helpers;

public sealed class PreparedHtmlContent(PageArtifactStore store, IHtmlProcessor processor,
    SharedTableReader sharedTables, IHttpContextAccessor contextAccessor)
{
    private static readonly IReadOnlyDictionary<Guid, string> NoTables = new Dictionary<Guid, string>();
    // 同一頁會分別讀取標題與內容，相同的表格只查一次。
    private readonly Dictionary<(long SiteId, string Keys), IReadOnlyDictionary<Guid, string>> loadedTables = [];
    // 只存佔位標記，當次頁面的麵包屑 markup 不存入產物。
    private const string BreadcrumbSlot = "<!--coker-prepared-breadcrumb-v1-->";
    public sealed class Result
    {
        public string Html { get; set; } = "";
        public int MainHeadingCount { get; set; }
    }

    public async Task<Result> GetAsync(string orgName, long siteId, string slot, string? html, string? parent,
        string wrapper = "", bool lazy = false, string? breadcrumb = null,
        bool rewriteUploads = false, string parentOrgNames = "", string generatedSuffix = "", string linkOrgName = "")
    {
        // 沒有引用「我的表格」的頁面不查詢，產物位置與內容都不變。
        var tables = await LoadTablesAsync(siteId, html, parent);
        var tableVersion = tables == null ? [] : tables.OrderBy(table => table.Key).Select(table => $"{table.Key:D}{table.Value}");
        Result Create()
        {
            var content = html ?? "";
            if (!string.IsNullOrWhiteSpace(generatedSuffix))
                content = processor.ExtractBodyInnerHtml(content) + generatedSuffix;
            if (!string.IsNullOrWhiteSpace(wrapper))
                content = $"<div class=\"{HtmlEncoder.Default.Encode(wrapper)}\">{content}</div>";
            var combined = MainHeadingHtml.PrepareDocument(processor, content, parent);
            var root = combined.BodyOnly
                ? combined.Document.DocumentNode.SelectSingleNode("//body")! : combined.Document.DocumentNode;
            if (tables != null) SharedTableContent.Inject(combined.Document, tables);
            var headings = root.Descendants("h1").Count(MainHeadingHtml.HasText);
            BreadcrumbBlockHtml.Inject(processor, combined.Document,
                string.IsNullOrWhiteSpace(breadcrumb) ? null : BreadcrumbSlot);
            // Stored form HTML may contain a bare CAPTCHA URL. Only NewCaptcha should
            // load the image, after assigning the challenge id and hidden form field.
            foreach (var image in root.Descendants("img"))
            {
                foreach (var attribute in new[] { "src", "data-src" })
                {
                    var source = image.GetAttributeValue(attribute, "").Trim();
                    if (source.TrimEnd('?').Equals("/api/Captcha/index", StringComparison.OrdinalIgnoreCase) ||
                        source.TrimEnd('?').Equals("api/Captcha/index", StringComparison.OrdinalIgnoreCase))
                        image.Attributes.Remove(attribute);
                }
            }
            // 隱藏樣板的假連結／圖片改成 data-tpl-*，避免被爬成 404。
            TemplateMarkupHtml.Prepare(root);
            // 沒有斜線／協定的手動連結補成完整網址，避免在深層頁面變成 404。
            BareLinkHtml.Prepare(root, linkOrgName);
            if (lazy) ContentImageLoadingHtml.Prepare(processor, combined.Document);
            content = combined.BodyOnly ? root.InnerHtml : root.OuterHtml;
            if (rewriteUploads && !string.IsNullOrWhiteSpace(orgName))
                content = Regex.Replace(content,
                    $"(?<attr>src|href|data-pdf-url)=([\"'])/upload/(?!{Regex.Escape(parentOrgNames)})",
                    $"${{attr}}=$2/upload/{orgName}/", RegexOptions.IgnoreCase);
            return new Result { Html = content, MainHeadingCount = headings };
        }

        // GeneratedHtmlSuffix 可能是即時產生的目錄／表單；不落盤，也不共用不同請求結果。
        var result = !string.IsNullOrWhiteSpace(generatedSuffix)
            ? Create()
            : await store.GetAsync(orgName, siteId,
                $"render/captcha-init-v2/tpl-v1/link-v1/{slot}/{wrapper}/{lazy}/{!string.IsNullOrWhiteSpace(breadcrumb)}/{rewriteUploads}{(tables == null ? "" : "/tables")}",
                [html, parent, orgName, parentOrgNames, linkOrgName, .. tableVersion], () => Task.FromResult(Create()),
                cached => cached.Html != null && cached.MainHeadingCount >= 0);
        return new Result
        {
            Html = UseNonce(result.Html.Replace(BreadcrumbSlot, breadcrumb ?? "", StringComparison.Ordinal)),
            MainHeadingCount = result.MainHeadingCount
        };
    }

    /// <summary>不經過頁面產物的內容（商品頁沿用的父選單）也要填入表格。</summary>
    public async Task<string> FillTablesAsync(long siteId, string html)
    {
        var tables = await LoadTablesAsync(siteId, html);
        if (tables == null) return html;
        var document = processor.LoadHtml(html);
        SharedTableContent.Inject(document, tables);
        return UseNonce(document.DocumentNode.OuterHtml);
    }

    private async Task<IReadOnlyDictionary<Guid, string>?> LoadTablesAsync(long siteId, params string?[] contents)
    {
        if (!contents.Any(content => content?.Contains(SharedTableContent.KeyAttribute, StringComparison.OrdinalIgnoreCase) == true))
            return null;
        var keys = SharedTableContent.Keys(contents);
        if (keys.Count == 0) return NoTables;
        var cacheKey = (siteId, string.Join(',', keys));
        if (!loadedTables.TryGetValue(cacheKey, out var tables))
            loadedTables[cacheKey] = tables = await sharedTables.GetPublishedAsync(siteId, keys);
        return tables;
    }

    private string UseNonce(string html)
    {
        if (!html.Contains(SharedTableReader.StyleSlot, StringComparison.Ordinal)) return html;
        var nonce = contextAccessor.HttpContext?.Items["CSPNonce"] as string;
        return html.Replace(SharedTableReader.StyleSlot,
            string.IsNullOrEmpty(nonce) ? "<style>" : $"<style nonce=\"{nonce}\">", StringComparison.Ordinal);
    }
}
