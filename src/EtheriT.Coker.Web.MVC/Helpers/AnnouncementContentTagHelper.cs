using EtheriT.Coker.Application.Shared.Announcement;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace EtheriT.Coker.Web.MVC.Helpers;

/// <summary>
/// 在 iframe 顯示公告內容，公告自帶的 CSS 不會影響後台畫面。
/// 比照 Public 的 coker-safe-html：輸出前在伺服器端再清理一次，不直接信任資料庫內容。
/// </summary>
[HtmlTargetElement("announcement-content", TagStructure = TagStructure.WithoutEndTag)]
public sealed class AnnouncementContentTagHelper(IUrlHelperFactory urlHelperFactory) : TagHelper
{
    // 圖片只能來自本站（/announcement-files），不執行 script、不送出表單
    private const string ContentPolicy =
        "default-src 'none'; img-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; "
        + "font-src https://fonts.gstatic.com; form-action 'none'";

    // 與 Platform 的公告編輯頁（AnnouncementEditView.vue）相同，兩邊要一起改
    private const string BaseStyle =
        "body{margin:0;font-family:\"Work Sans\",\"Microsoft JhengHei\",sans-serif;font-size:.9375rem;font-weight:300;"
        + "line-height:1.5;color:#4e565a;background:#fff;overflow-wrap:anywhere}"
        + "img{max-width:100%;height:auto}table{display:block;max-width:100%;overflow-x:auto}";

    [HtmlAttributeName("html")]
    public string? Html { get; set; }

    [HtmlAttributeNotBound]
    [ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var safeHtml = AnnouncementHtml.Sanitize(Html ?? string.Empty).Content;
        var bootstrap = urlHelperFactory.GetUrlHelper(ViewContext).Content("~/lib/bootstrap/dist/css/bootstrap.min.css");
        // 連結一律開新分頁
        var document = $"""
            <!DOCTYPE html><html lang="zh-Hant"><head><meta charset="utf-8"><base target="_blank">
            <meta http-equiv="Content-Security-Policy" content="{ContentPolicy}">
            <link rel="stylesheet" href="{bootstrap}">
            <link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Work+Sans:wght@400;600;700&amp;display=swap">
            <style>{BaseStyle}</style></head><body>{safeHtml}</body></html>
            """;

        output.TagName = "iframe";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("title", "公告內容");
        // 沒有 allow-scripts；allow-same-origin 只用來讓 Announcement/Index.js 量測內容高度
        output.Attributes.SetAttribute("sandbox", "allow-same-origin allow-popups allow-popups-to-escape-sandbox");
        // 屬性值由 Razor 編碼，內容無法跳出 srcdoc
        output.Attributes.SetAttribute("srcdoc", document);
    }
}
