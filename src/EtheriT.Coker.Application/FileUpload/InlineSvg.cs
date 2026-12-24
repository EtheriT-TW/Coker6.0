using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace EtheriT.Coker.Application;

// SVG 可以夾帶程式碼與外部連結。存成檔案前只留下繪圖用的標籤與屬性。
internal static class InlineSvg
{
    private const int MaxDepth = 100;
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal)
    {
        "svg", "g", "defs", "symbol", "use", "title", "desc", "style", "switch", "image",
        "path", "rect", "circle", "ellipse", "line", "polyline", "polygon",
        "text", "tspan", "textPath", "linearGradient", "radialGradient", "stop",
        "clipPath", "mask", "pattern", "marker", "filter",
        "feBlend", "feColorMatrix", "feComponentTransfer", "feComposite", "feConvolveMatrix",
        "feDiffuseLighting", "feDisplacementMap", "feDistantLight", "feDropShadow", "feFlood",
        "feFuncA", "feFuncB", "feFuncG", "feFuncR", "feGaussianBlur", "feImage", "feMerge", "feMergeNode",
        "feMorphology", "feOffset", "fePointLight", "feSpecularLighting", "feSpotLight", "feTile", "feTurbulence",
        "animate", "animateTransform", "animateMotion", "mpath"
    };

    // GrapesJS 替沒有圖片的 <img> 補上的兩種佔位圖（一般、讀取失敗）。
    private static readonly string[] EditorPlaceholderPaths =
    {
        "M8.5 13.5l2.5 3 3.5-4.5 4.5 6H5m16 1V5a2 2 0 0 0-2-2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2z",
        "M2.28 3L1 4.27l2 2V19c0 1.1.9 2 2 2h12.73l2 2L21 21.72 2.28 3m2.55 0L21 19.17V5a2 2 0 0 0-2-2H4.83M8.5 13.5l2.5 3 1-1.25L14.73 18H5l3.5-4.5z"
    };

    public static bool IsEditorPlaceholder(byte[] bytes)
    {
        if (bytes.Length > 1000) return false;
        var text = Encoding.UTF8.GetString(bytes);
        return EditorPlaceholderPaths.Any(path => text.Contains(path, StringComparison.Ordinal));
    }

    // 回傳 null 代表不是可讀取的 SVG。
    public static byte[]? Clean(byte[] bytes)
    {
        try
        {
            // 不處理 DTD 與外部實體；部分 SVG 省略 xlink 宣告，瀏覽器仍可顯示，這裡一併接受。
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            };
            var names = new XmlNamespaceManager(new NameTable());
            names.AddNamespace("xlink", XLink.NamespaceName);
            using var text = new StreamReader(new MemoryStream(bytes, writable: false), Encoding.UTF8);
            using var reader = XmlReader.Create(text, settings, new XmlParserContext(names.NameTable, names, null, XmlSpace.None));
            var root = XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root;
            if (root == null || root.Name.LocalName != "svg" || !IsSvgNamespace(root)) return null;

            var cleaned = CleanElement(root, 0);
            if (cleaned == null) return null;
            cleaned.SetAttributeValue(XNamespace.Xmlns + "xlink", XLink.NamespaceName);
            return new UTF8Encoding(false).GetBytes(cleaned.ToString(SaveOptions.DisableFormatting));
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool IsSvgNamespace(XElement element) =>
        element.Name.Namespace == Svg || element.Name.Namespace == XNamespace.None;

    private static XElement? CleanElement(XElement source, int depth)
    {
        var name = source.Name.LocalName;
        if (!IsSvgNamespace(source) || !Elements.Contains(name)) return null;
        if (depth > MaxDepth) throw new InvalidOperationException("SVG 結構過深。");
        // 動畫可以在載入後改寫連結或事件，只允許改繪圖屬性。
        if (source.Attribute("attributeName")?.Value.Trim() is { } target
            && (target.Contains("href", StringComparison.OrdinalIgnoreCase)
                || target.StartsWith("on", StringComparison.OrdinalIgnoreCase))) return null;

        var result = new XElement(Svg + name);
        foreach (var attribute in source.Attributes())
            if (IsSafeAttribute(name, attribute)) result.Add(new XAttribute(attribute.Name, attribute.Value));

        if (name == "style")
        {
            if (IsSafeCss(source.Value)) result.Value = source.Value;
            return result;
        }
        foreach (var node in source.Nodes())
        {
            if (node is XText text) result.Add(new XText(text.Value));
            else if (node is XElement child && CleanElement(child, depth + 1) is { } cleaned) result.Add(cleaned);
        }
        return result;
    }

    private static bool IsSafeAttribute(string element, XAttribute attribute)
    {
        if (attribute.IsNamespaceDeclaration) return false;
        var name = attribute.Name;
        if (name.LocalName == "href" && (name.Namespace == XNamespace.None || name.Namespace == XLink))
        {
            var value = attribute.Value.Trim();
            return value.StartsWith('#') || (element is "image" or "feImage"
                && Regex.IsMatch(value, "^data:image/(png|jpe?g|gif|webp);base64,", RegexOptions.IgnoreCase));
        }
        if (name.Namespace == XNamespace.Xml) return name.LocalName is "space" or "lang";
        return name.Namespace == XNamespace.None
            && !name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)
            && IsSafeCss(attribute.Value);
    }

    // 只允許 url(#id) 這類指向圖檔內部的引用。跳脫字元可以藏住關鍵字，一律不收。
    private static bool IsSafeCss(string value) =>
        !value.Contains('\\')
        && !Regex.IsMatch(value, @"@import|javascript\s*:|expression\s*\(|image-set\s*\(|url\s*\(\s*(?![\s""']*#)", RegexOptions.IgnoreCase);
}
