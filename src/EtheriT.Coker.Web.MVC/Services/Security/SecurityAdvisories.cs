using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Shared.Common;

namespace EtheriT.Coker.Web.MVC.Services.Security;

public sealed record SecurityAdvisory(string Cve, string Title, string Product, string Severity,
    string Url, DateTime UpdatedAtUtc, string Revision);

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
    {
        if (product.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase))
        {
            // Match the release, not merely "Windows". Build / KB applicability remains explicitly unverified.
            var release = Regex.Match(product, @"Windows (?:Server )?\d{2,4}(?: R2)?", RegexOptions.IgnoreCase).Value;
            return release.Length > 0 && inventory.OsName.Contains(release, StringComparison.OrdinalIgnoreCase);
        }
        if (product.Contains(".NET Framework", StringComparison.OrdinalIgnoreCase))
            return inventory.Products.Any(x => x.Name == ".NET Framework");
        if (product.StartsWith(".NET ", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith(".NET Core ", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith("ASP.NET Core ", StringComparison.OrdinalIgnoreCase))
        {
            var release = Regex.Match(product, @"\b(\d+)\.\d+").Groups[1].Value;
            return release.Length > 0 && inventory.Products.Any(x =>
                x.Name is "Microsoft.NETCore.App" or "Microsoft.AspNetCore.App"
                && x.Version.StartsWith(release + ".", StringComparison.Ordinal));
        }
        return false;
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
                    result.Add(new(cve, Text(v.GetProperty("Title")), product, severity,
                        "https://msrc.microsoft.com/update-guide/vulnerability/" + cve, updated,
                        Hash(cve + product + severity + remediation + v.GetProperty("Title").GetRawText())));
                }
            }
        }
        return result.GroupBy(x => new { x.Cve, x.Product }).Select(x => x.OrderByDescending(a =>
            a.Severity switch { "Critical" => 4, "High" => 3, "Medium" => 2, "Low" => 1, _ => 0 }).First()).ToArray();
    }

    public static IReadOnlyList<SecurityAdvisory> ParseOsv(string json, SecurityProduct package)
    {
        using var document = JsonDocument.Parse(json);
        return Items(document.RootElement, "vulns").Select(v =>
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
