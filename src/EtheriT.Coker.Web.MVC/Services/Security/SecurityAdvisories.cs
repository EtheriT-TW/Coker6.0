using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Shared.Common;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed record SecurityAdvisory(string Cve, string Title, string Product, string Severity,
    string Url, DateTime UpdatedAtUtc, string Revision, IReadOnlyList<SecurityFix>? Fixes = null);
public sealed record SecurityFix(string Version, string? KnowledgeBase);
public sealed record SecurityAssessment(string Kind, string Reason, bool CanNotify = false)
{
    public bool IsClosed => Kind is "Fixed" or "NotApplicable";
}

public static class SecurityAdvisories
{
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static bool Notifiable(string severity) => severity is "Medium" or "High" or "Critical";
    public static DateTime UtcDate(JsonElement value) => DateTime.Parse(value.GetString()!, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    public static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? ""
        : value.ValueKind == JsonValueKind.Object && value.TryGetProperty("Value", out var text) ? text.GetString() ?? "" : "";
    public static IEnumerable<JsonElement> Items(JsonElement node, string name) =>
        node.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];

    public static bool Matches(string product, SecurityInventory inventory)
        => Applicable(product, inventory) == true;

    public static bool? Applicable(string product, SecurityInventory inventory)
    {
        var os = inventory.OsFamily ?? (inventory.OsName.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows" : "Unknown");
        var targetOs = product.Contains("Linux", StringComparison.OrdinalIgnoreCase) ? "Linux"
            : product.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) || product.Contains("macOS", StringComparison.OrdinalIgnoreCase) ? "MacOS"
            : product.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows" : null;
        if (targetOs != null && os == "Unknown") return null;
        if (targetOs != null && targetOs != os) return false;
        if (product.Contains("x64-based", StringComparison.OrdinalIgnoreCase) || product.Contains("32-bit", StringComparison.OrdinalIgnoreCase)
            || product.Contains("ARM64", StringComparison.OrdinalIgnoreCase))
        {
            if (inventory.Architecture == null) return null;
            var target = product.Contains("ARM64", StringComparison.OrdinalIgnoreCase) ? "Arm64"
                : product.Contains("32-bit", StringComparison.OrdinalIgnoreCase) ? "X86" : "X64";
            if (!target.Equals(inventory.Architecture, StringComparison.OrdinalIgnoreCase)) return false;
        }
        var release = WindowsRelease(product);
        if (release.Length > 0)
        {
            var hostRelease = WindowsRelease(inventory.OsName);
            if (hostRelease.Length == 0) return null;
            if (!release.Equals(hostRelease, StringComparison.OrdinalIgnoreCase)) return false;
            if (product.Contains("Server", StringComparison.OrdinalIgnoreCase))
            {
                if (inventory.InstallationType is not ("Server" or "Server Core")) return null;
                if (product.Contains("Server Core", StringComparison.OrdinalIgnoreCase) != (inventory.InstallationType == "Server Core")) return false;
                if (product.Contains("Azure Edition", StringComparison.OrdinalIgnoreCase)
                    && !inventory.OsName.Contains("Azure Edition", StringComparison.OrdinalIgnoreCase)) return false;
                if (product.Contains("Hotpatch", StringComparison.OrdinalIgnoreCase)) return null;
            }
        }
        if (product.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase)) return release.Length > 0 ? true : null;
        if ((inventory.RuntimeInventoryComplete ?? inventory.PackageInventoryComplete) == false) return null;
        if (product.Contains(".NET Framework", StringComparison.OrdinalIgnoreCase)) return FrameworkApplicable(product, inventory);
        if (product.StartsWith(".NET ", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith(".NET Core ", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith("ASP.NET Core ", StringComparison.OrdinalIgnoreCase))
        {
            var line = Regex.Match(product, @"\b\d+\.\d+").Value;
            var present = line.Length > 0 && inventory.Products.Any(x =>
                x.Name is "Microsoft.NETCore.App" or "Microsoft.AspNetCore.App"
                && x.Version.StartsWith(line + ".", StringComparison.Ordinal));
            return present ? true : inventory.PackageInventoryComplete ? false : null;
        }
        return null;
    }

    // MSRC names every Windows platform (Vista, XP, 7, 8.1, RT 8.1, 10, Server 2008 R2, "Server 2022, 23H2 Edition", "Server, version 1903"),
    // so a platform the pattern cannot name must not silently skip the host OS comparison.
    internal static string WindowsRelease(string text) => Regex.Match(text,
        @"Windows (?:Server(?: \d{4}(?: R2)?(?:, \w+ Edition)?|,? version \w+)|Vista|XP|RT(?: 8\.1)?|\d+(?:\.\d+)?)\b",
        RegexOptions.IgnoreCase).Value;

    // .NET Framework 4.x updates in place, so only the one installed 4.x line can be affected (4.6/4.7 rows do not apply to a 4.8 host).
    // 3.5 is not inventoried, so rows naming only other lines stay unknown instead of being counted as risk.
    private static bool? FrameworkApplicable(string product, SecurityInventory inventory)
    {
        var installed = inventory.Products.Where(x => x.Name == ".NET Framework" && x.Usage == "Installed")
            .Select(x => ParseVersion(x.Version)).OfType<Version>().FirstOrDefault(x => x.Major == 4);
        if (installed == null)
            return inventory.Products.Any(x => x.Name == ".NET Framework") ? true : inventory.PackageInventoryComplete ? false : null;
        var named = Regex.Matches(Regex.Split(product, @"\s+on\s+", RegexOptions.IgnoreCase)[0], @"\b(\d+)\.(\d+)")
            .Select(x => (Major: int.Parse(x.Groups[1].Value), Minor: int.Parse(x.Groups[2].Value))).ToArray();
        if (named.Length == 0 || named.Any(x => x.Major == 4 && x.Minor == installed.Minor)) return true;
        return named.All(x => x.Major == 4) ? false : null;
    }

    public static SecurityAssessment Assess(SecurityAdvisory advisory, SecurityInventory inventory)
    {
        var applicable = Applicable(advisory.Product, inventory);
        if (applicable == false) return new("NotApplicable", "與目前作業系統、安裝型態、架構或產品版本不符");
        if (applicable == null) return new("Unknown", "盤點缺少安裝型態或架構等必要資訊，需更新 Worker 後重新確認");
        var fixes = (advisory.Fixes ?? []).Select(x => ParseVersion(x.Version)).Where(x => x is { Build: >= 0 }).Cast<Version>().ToArray();
        if (advisory.Product.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase))
        {
            var current = ParseVersion(inventory.OsBuild);
            if (current is { Build: -1 }) current = new Version(10, 0, current.Major, current.Minor);
            var baseline = fixes.Where(x => current != null && x.Major == current.Major && x.Minor == current.Minor && x.Build == current.Build)
                .OrderBy(x => x).FirstOrDefault();
            if (current == null || baseline == null) return new("Unknown", "公告未提供可比對的同分支修補組建，保留待確認", true);
            if (current < baseline) return new("Affected", $"目前組建 {current} 低於修補組建 {baseline}", true);
            return inventory.RebootPending switch
            {
                false => new("Fixed", $"目前組建 {current} 已達修補組建 {baseline}，包含後續累積更新涵蓋的修正"),
                true => new("PendingRestart", $"目前組建 {current} 已達修補門檻，但主機仍待重新啟動", true),
                _ => new("Unknown", "版本已達修補門檻，但尚無待重啟資訊，需更新 Worker 後確認", false)
            };
        }
        var framework = advisory.Product.Contains(".NET Framework", StringComparison.OrdinalIgnoreCase);
        var asp = advisory.Product.Contains("ASP.NET", StringComparison.OrdinalIgnoreCase)
            || advisory.Title.Contains("ASP.NET", StringComparison.OrdinalIgnoreCase);
        var name = framework ? ".NET Framework" : asp ? "Microsoft.AspNetCore.App" : "Microsoft.NETCore.App";
        var line = Regex.Match(advisory.Product, @"\b\d+\.\d+").Value;
        var actual = inventory.Products.Where(x => x.Name == name && x.Usage is "Installed" or "Loaded" or "BundledRuntime"
            && (line.Length == 0 || x.Version.StartsWith(line + ".", StringComparison.Ordinal))).ToArray();
        if (actual.Length == 0) return new("Unknown", "尚無可確認的已安裝或實際載入版本，宣告版本不當成修補證據", false);
        foreach (var product in actual)
        {
            var current = ParseVersion(product.Version);
            var baseline = fixes.Where(x => current != null && x.Major == current.Major && x.Minor == current.Minor
                && (!framework || x.Build >= 1000 && current.Build >= 1000)).OrderBy(x => x).FirstOrDefault();
            if (current == null || baseline == null) return new("Unknown", "官方修補版本不足，保留待確認", true);
            if (current < baseline) return new("Affected", $"仍有 {name} {product.Version} 低於修補版本 {baseline}", true);
        }
        return new("Fixed", "已盤點的相關已安裝、內含及載入 Runtime 均達官方修補版本");
    }

    private static Version? ParseVersion(string value)
    {
        if (!Regex.IsMatch(value, @"^\d+\.\d+(?:\.\d+){0,2}$") || !Version.TryParse(value, out var version)) return null;
        return version.Build < 0 ? version : new Version(version.Major, version.Minor, version.Build, Math.Max(0, version.Revision));
    }

    public static IReadOnlyList<SecurityAdvisory> ParseMsrc(string json, DateTime updated)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("ProductTree", out var tree) || !root.TryGetProperty("Vulnerability", out _))
            throw new InvalidDataException("MSRC document schema changed.");
        var products = new Dictionary<string, string>();
        ReadProducts(tree);
        if (products.Count == 0 || root.GetProperty("Vulnerability").ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("MSRC product tree is unavailable.");
        void ReadProducts(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Array) { foreach (var item in node.EnumerateArray()) ReadProducts(item); }
            else if (node.ValueKind == JsonValueKind.Object)
            {
                if (node.TryGetProperty("ProductID", out var id) && id.ValueKind == JsonValueKind.String
                    && node.TryGetProperty("Value", out var name)) products[id.GetString()!] = name.GetString() ?? "";
                foreach (var property in node.EnumerateObject())
                    if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) ReadProducts(property.Value);
            }
        }
        var result = new List<SecurityAdvisory>();
        foreach (var v in Items(root, "Vulnerability"))
        {
            var cve = v.GetProperty("CVE").GetString() ?? "";
            if (!Regex.IsMatch(cve, @"^CVE-\d{4}-\d+$")) continue;
            var affected = Items(v, "ProductStatuses").Where(x => x.GetProperty("Type").GetInt32() == 3)
                .SelectMany(x => Items(x, "ProductID")).Select(x => x.GetString()).ToHashSet();
            foreach (var threat in Items(v, "Threats").Where(x => x.GetProperty("Type").GetInt32() == 3))
            {
                var severity = Text(threat.GetProperty("Description")) switch
                { "Critical" => "Critical", "Important" => "High", "Moderate" => "Medium", "Low" => "Low", _ => "Unknown" };
                foreach (var id in Items(threat, "ProductID").Select(x => x.GetString()))
                {
                    if (id == null || !affected.Contains(id) || !products.TryGetValue(id, out var product)) continue;
                    // Hash the per-product advisory, so unrelated CVEs changing in the same document do not re-notify.
                    var remediation = string.Join("|", Items(v, "Remediations").Where(x =>
                        !Items(x, "ProductID").Any() || Items(x, "ProductID").Any(p => p.GetString() == id)).Select(x => x.GetRawText()));
                    var fixes = Items(v, "Remediations").Where(x => Items(x, "ProductID").Any(p => p.GetString() == id)
                        && x.TryGetProperty("Type", out var type) && type.GetInt32() == 2 && x.TryGetProperty("FixedBuild", out _))
                        .Select(x => new SecurityFix(Text(x.GetProperty("FixedBuild")),
                            x.TryGetProperty("Description", out var kb) && Regex.IsMatch(Text(kb), @"^(?:KB)?\d{6,8}$") ? "KB" + Text(kb).Replace("KB", "") : null))
                        .Where(x => ParseVersion(x.Version) != null).Distinct().ToArray();
                    result.Add(new(cve, Text(v.GetProperty("Title")), product, severity,
                        "https://msrc.microsoft.com/update-guide/vulnerability/" + cve, updated,
                        Hash(cve + product + severity + remediation + v.GetProperty("Title").GetRawText()), fixes));
                }
            }
        }
        return result.GroupBy(x => new { x.Cve, x.Product }).Select(x => x.OrderByDescending(a =>
            a.Severity switch { "Critical" => 4, "High" => 3, "Medium" => 2, "Low" => 1, _ => 0 }).First()).ToArray();
    }

    public static IReadOnlyList<SecurityAdvisory> ParseOsv(string json, SecurityProduct package)
    {
        using var document = JsonDocument.Parse(json);
        return Items(document.RootElement, "vulns").Where(v => !v.TryGetProperty("withdrawn", out var withdrawn) || withdrawn.ValueKind == JsonValueKind.Null).Select(v =>
        {
            var id = v.GetProperty("id").GetString() ?? "";
            var severity = v.TryGetProperty("database_specific", out var db) && db.TryGetProperty("severity", out var s)
                ? s.GetString() switch { "CRITICAL" => "Critical", "HIGH" => "High", "MODERATE" or "MEDIUM" => "Medium", "LOW" => "Low", _ => "Unknown" }
                : "Unknown";
            var cve = Items(v, "aliases").Select(x => x.GetString()).FirstOrDefault(x => x?.StartsWith("CVE-", StringComparison.Ordinal) == true) ?? id;
            var date = v.TryGetProperty("modified", out var m) && DateTime.TryParse(m.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) ? d : DateTime.UnixEpoch;
            return new SecurityAdvisory(cve, v.TryGetProperty("summary", out var title) ? title.GetString() ?? id : id,
                package.Name + " " + package.Version, severity, "https://osv.dev/vulnerability/" + Uri.EscapeDataString(id), date,
                Hash(v.GetRawText()));
        }).ToArray();
    }
}
