using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application;

// 商品圖／規格圖的顯示名稱：主檔名可由使用者修改，副檔名固定沿用原始檔案。
internal static class ProductImageName
{
    public const int MaxLength = 200;

    // 沒改過時顯示的檔名；Excel 匯入的 OriginalFileName 是路徑或網址，只取最後一段。
    public static string Default(string? originalFileName)
    {
        var name = Clean(originalFileName);
        if (name.Contains('/') || name.Contains('\\'))
            name = name.Split('?', '#')[0].TrimEnd('/', '\\').Split('/', '\\')[^1];
        return name.Length == 0 ? "file" : name;
    }

    // 使用者改過的名稱；沒改過回傳 null。
    public static string? Custom(string? name, string? originalFileName, string? mediaLink)
    {
        var value = Clean(name);
        if (value.Length == 0 || value.Contains('/') || value.Contains('\\')) return null;
        if (value == Clean(originalFileName) || value == Default(originalFileName) || value == Clean(mediaLink)) return null;
        return value;
    }

    public static string? Alt(string? name, string? originalFileName, string? mediaLink)
    {
        var custom = Custom(name, originalFileName, mediaLink);
        if (custom == null) return null;
        var alt = RemoveExtension(custom, Extension(originalFileName));
        return alt.Length == 0 ? null : alt;
    }

    // 要寫進 FileBind.Name 的值；空白或等於預設檔名就還原成 OriginalFileName。
    public static string ToStored(string? input, string originalFileName)
    {
        var extension = Extension(originalFileName);
        var main = RemoveExtension((input ?? "").Trim(), extension);
        if (main.Length == 0) return originalFileName;
        if (main.Contains('/') || main.Contains('\\')) throw new ArgumentException("圖片名稱不可包含 / 或 \\");

        var stored = main + extension;
        if (stored.Length > MaxLength) throw new ArgumentException($"圖片名稱含副檔名最多 {MaxLength} 字");
        return stored == Default(originalFileName) ? originalFileName : stored;
    }

    private static string Extension(string? originalFileName) =>
        Regex.Match(Default(originalFileName), @"\.[A-Za-z0-9]{1,10}$").Value;

    private static string RemoveExtension(string name, string extension) =>
        (extension.Length > 0 && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            ? name[..^extension.Length] : name).Trim();

    // 舊資料的檔名後面可能帶上傳元件產生的「:upload…」。
    private static string Clean(string? value) =>
        Regex.Replace((value ?? "").Trim(), @":/?upload[:/].*$", "", RegexOptions.IgnoreCase);
}
