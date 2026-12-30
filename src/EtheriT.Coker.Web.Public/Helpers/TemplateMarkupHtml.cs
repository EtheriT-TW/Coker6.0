using HtmlAgilityPack;

namespace EtheriT.Coker.Web.Public.Helpers;

/// <summary>
/// 目錄／輪播元件內給 JS 複製用的隱藏樣板（.templatecontent、.template_slide）。
/// 樣板裡的預設連結與圖片不是真的頁面，輸出時改成 data-tpl-*，爬蟲不會抓到失效網址；
/// 前台 JS 複製樣板前會還原（renderer.js / blocks.js / parts.js）。
/// </summary>
internal static class TemplateMarkupHtml
{
    private static readonly string[] TemplateClasses = ["templatecontent", "templatecontent-tag", "template_slide"];
    private static readonly string[] UrlAttributes = ["href", "src", "srcset", "poster"];
    public const string Prefix = "data-tpl-";

    public static void Prepare(HtmlNode root)
    {
        foreach (var template in root.Descendants().Where(IsTemplate).ToList())
        {
            // 外層樣板已處理過的內層樣板不重複處理。
            if (template.Ancestors().Any(IsTemplate)) continue;
            foreach (var node in template.Descendants().Where(node => node.NodeType == HtmlNodeType.Element))
            {
                foreach (var name in UrlAttributes)
                {
                    var attribute = node.Attributes[name];
                    if (attribute == null) continue;
                    node.SetAttributeValue(Prefix + name, attribute.Value);
                    node.Attributes.Remove(attribute);
                }
            }
        }
    }

    private static bool IsTemplate(HtmlNode node) =>
        node.NodeType == HtmlNodeType.Element &&
        node.GetClasses().Any(name => TemplateClasses.Contains(name, StringComparer.OrdinalIgnoreCase));
}
