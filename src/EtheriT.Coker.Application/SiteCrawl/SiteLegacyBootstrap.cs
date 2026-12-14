using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace EtheriT.Coker.Application.SiteCrawl;

// 新站不搬舊站的 Bootstrap 2（使用者決定），舊 class 在新站沒有效果；匯入時補上對應的 Bootstrap 5 class（使用者 2026-12-07 要求）。
// 只加 class 不拿掉舊的：後面切簡述（.row-fluid 當邊界）和匯入的舊站自訂樣式都還會用到舊名稱。
// 頁籤、折疊、彈窗靠 data-* 與 JS 動作，不在這裡處理。
internal static partial class SiteLegacyBootstrap
{
    private const int FullWidth = 12;
    private const string PullRight = "pull-right";
    private const string PullLeft = "pull-left";
    private static readonly string[] RowClasses = ["row", "row-fluid", "thumbnails"];
    private static readonly HashSet<string> InlineTags =
        new(StringComparer.OrdinalIgnoreCase) { "span", "a", "i", "b", "strong", "em", "small", "font" };

    private static readonly Dictionary<string, string[]> ClassMap = new(StringComparer.Ordinal)
    {
        [PullLeft] = ["float-start"],
        [PullRight] = ["float-end"],
        ["text-left"] = ["text-start"],
        ["text-right"] = ["text-end"],
        ["text-error"] = ["text-danger"],
        ["btn-default"] = ["btn-outline-secondary"],
        ["btn-inverse"] = ["btn-dark"],
        ["btn-mini"] = ["btn-sm"],
        ["btn-small"] = ["btn-sm"],
        ["btn-xs"] = ["btn-sm"],
        ["btn-large"] = ["btn-lg"],
        ["btn-block"] = ["d-block", "w-100"],
        ["table-condensed"] = ["table-sm"],
        ["img-responsive"] = ["img-fluid"],
        ["img-rounded"] = ["rounded"],
        ["img-circle"] = ["rounded-circle"],
        ["img-polaroid"] = ["img-thumbnail"],
        ["alert-error"] = ["alert-danger"],
        ["label-success"] = ["badge", "text-bg-success"],
        ["label-warning"] = ["badge", "text-bg-warning"],
        ["label-important"] = ["badge", "text-bg-danger"],
        ["label-info"] = ["badge", "text-bg-info"],
        ["label-inverse"] = ["badge", "text-bg-dark"],
        ["badge-success"] = ["text-bg-success"],
        ["badge-warning"] = ["text-bg-warning"],
        ["badge-important"] = ["text-bg-danger"],
        ["badge-info"] = ["text-bg-info"],
        ["badge-inverse"] = ["text-bg-dark"]
    };

    // 只有清單才算 Bootstrap 的用法，其他標籤的同名 class 可能是舊站自訂的。
    private static readonly Dictionary<string, string> ListClassMap = new(StringComparer.Ordinal)
    {
        ["unstyled"] = "list-unstyled",
        ["inline"] = "list-inline"
    };

    // {0} 是重新顯示時的 display（block、inline、table-cell…）。舊站手機 767px 以下、桌機 980px 以上，對應 md、lg。
    private static readonly Dictionary<string, string[]> VisibilityMap = new(StringComparer.Ordinal)
    {
        ["hidden-phone"] = ["d-none", "d-md-{0}"],
        ["visible-phone"] = ["d-md-none"],
        ["hidden-tablet"] = ["d-md-none", "d-lg-{0}"],
        ["visible-tablet"] = ["d-none", "d-md-{0}", "d-lg-none"],
        ["hidden-desktop"] = ["d-lg-none"],
        ["visible-desktop"] = ["d-none", "d-lg-{0}"]
    };

    [GeneratedRegex("^span(?<size>[1-9]|1[0-2])$")]
    private static partial Regex SpanClass();

    [GeneratedRegex("^offset(?<size>[1-9]|1[01])$")]
    private static partial Regex OffsetClass();

    internal static void Convert(HtmlNode root)
    {
        var elements = root.DescendantsAndSelf().Where(node => node.NodeType == HtmlNodeType.Element).ToArray();
        foreach (var row in elements.Where(node => RowClasses.Any(node.HasClass))) ConvertRow(row);
        foreach (var column in elements.Where(node => node != root)) ConvertColumn(column);
        foreach (var element in elements) ConvertClasses(element);
    }

    // 兩欄以上的列補上 Bootstrap 5 格線：md 以上照舊站欄寬並排，md 以下一欄一列（和舊站 bootstrap-responsive 767px 以下相同）。
    private static void ConvertRow(HtmlNode row)
    {
        var columns = row.ChildNodes
            .Where(child => child.NodeType == HtmlNodeType.Element && SizeOf(child, SpanClass()) != null).ToArray();
        // 舊版 .row／.row-fluid 自帶清除浮動，裡面 pull-left 的圖片才不會壓到下一列；新版沒有，要補 clearfix。
        if (columns.Length < 2)
        {
            row.AddClass("clearfix");
            return;
        }
        row.AddClass("row");
        row.AddClass("g-2");
        if (row.HasClass("thumbnails")) row.AddClass("list-unstyled");
        foreach (var column in columns)
        {
            SetWidth(column, SizeOf(column, SpanClass())!.Value);
            // 格線欄位不吃 float，靠右的欄改用順序排到最後。
            if (column.HasClass(PullRight)) column.AddClass("order-md-last");
        }
    }

    // 不在格線列裡的單一欄位是舊站的文繞圖（例 dingyu9989 公司介紹：.span12 > .span7.pull-right 圖片＋文字），用浮動並排。
    private static void ConvertColumn(HtmlNode column)
    {
        if (SizeOf(column, OffsetClass()) is { } offset) column.AddClass($"offset-md-{offset}");
        if (SizeOf(column, SpanClass()) is not { } size || size == FullWidth) return;
        SetWidth(column, size);
        foreach (var image in column.Descendants("img")) image.AddClass("img-fluid");
        if (column.ParentNode.HasClass("row")) return;
        if (!column.HasClass(PullLeft) && !column.HasClass(PullRight)) column.AddClass("float-md-start");
        column.ParentNode.AddClass("clearfix");
    }

    private static void ConvertClasses(HtmlNode element)
    {
        foreach (var name in element.GetClasses().ToArray())
        {
            foreach (var added in ClassMap.GetValueOrDefault(name) ?? []) element.AddClass(added);
            foreach (var added in VisibilityMap.GetValueOrDefault(name) ?? [])
                element.AddClass(string.Format(added, DisplayOf(element)));
            if (element.Name is not ("ul" or "ol") || !ListClassMap.TryGetValue(name, out var list)) continue;
            element.AddClass(list);
            if (list == "list-inline")
                foreach (var item in element.Elements("li")) item.AddClass("list-inline-item");
        }
    }

    private static void SetWidth(HtmlNode column, int size)
    {
        column.AddClass("col-12");
        column.AddClass($"col-md-{size}");
    }

    private static string DisplayOf(HtmlNode element) => element.Name switch
    {
        "td" or "th" => "table-cell",
        "tr" => "table-row",
        "table" => "table",
        "img" or "button" => "inline-block",
        _ => InlineTags.Contains(element.Name) ? "inline" : "block"
    };

    private static int? SizeOf(HtmlNode node, Regex pattern)
    {
        foreach (var name in node.GetClasses())
        {
            var match = pattern.Match(name);
            if (match.Success) return int.Parse(match.Groups["size"].Value);
        }
        return null;
    }
}
