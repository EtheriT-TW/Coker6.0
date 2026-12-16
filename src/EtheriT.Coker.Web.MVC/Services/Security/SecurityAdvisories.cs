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
    // LatestInstalled: no official fix version, but nothing newer exists to install; a later release reopens it as UpdateAvailable.
    public bool IsClosed => Kind is "Fixed" or "NotApplicable" or "LatestInstalled";
}
// Official .NET release metadata (builds.dotnet.microsoft.com/dotnet/release-metadata/{channel}/releases.json).
public sealed record DotnetLine(string? LatestRuntime, string? LatestAspNet, string? SupportPhase, IReadOnlyList<DotnetRelease> Releases);
public sealed record DotnetRelease(string? Runtime, string? AspNet, IReadOnlySet<string> Cves, IReadOnlySet<string>? SdkVersions = null)
{
    public IReadOnlySet<string> Sdks => SdkVersions ?? new HashSet<string>();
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
            var hostRelease = HostWindowsRelease(inventory);
            if (hostRelease.Length == 0) return null;
            if (!release.Equals(hostRelease, StringComparison.OrdinalIgnoreCase)) return false;
            // "Windows 11 Version 22H2" only applies to a 22H2 host; agents report DisplayVersion (or ReleaseId on old Windows 10).
            var feature = Regex.Match(product, @"Windows (?:10|11) version (\w+)", RegexOptions.IgnoreCase).Groups[1].Value;
            if (feature.Length > 0 && !string.IsNullOrWhiteSpace(inventory.DisplayVersion)
                && !feature.Equals(inventory.DisplayVersion, StringComparison.OrdinalIgnoreCase)) return false;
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
        if (product.Contains(".NET Framework", StringComparison.OrdinalIgnoreCase))
            // "Microsoft Dynamics 365 ... on Microsoft .NET Framework 3.5 AND 4.8.1" is another product hosted on the Framework.
            return IsFrameworkProduct(product) ? FrameworkApplicable(product, inventory) : false;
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

    // Windows 11 still reports ProductName "Windows 10 ..." in the registry; builds 22000+ are Windows 11.
    private static string HostWindowsRelease(SecurityInventory inventory)
    {
        var release = WindowsRelease(inventory.OsName);
        return release.Equals("Windows 10", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(inventory.OsBuild.Split('.')[0], out var build) && build >= 22000 ? "Windows 11" : release;
    }

    internal static bool IsFrameworkProduct(string product) => Regex.IsMatch(product, @"^(?:Microsoft )?\.NET Framework", RegexOptions.IgnoreCase);

    // .NET Framework 4.x updates in place, so only the one installed 4.x line can be affected (4.6/4.7 rows do not apply to a 4.8 host).
    // 3.5 is not inventoried, so rows naming only other lines stay unknown instead of being counted as risk.
    private static bool? FrameworkApplicable(string product, SecurityInventory inventory)
    {
        var installed = inventory.Products.Where(x => x.Name == ".NET Framework" && x.Usage == "Installed")
            .Select(x => ParseVersion(x.Version)).OfType<Version>().FirstOrDefault(x => x.Major == 4);
        if (installed == null)
            return inventory.Products.Any(x => x.Name == ".NET Framework") ? true : inventory.PackageInventoryComplete ? false : null;
        var named = Regex.Matches(Regex.Split(product, @"\s+on\s+", RegexOptions.IgnoreCase)[0], @"\b(\d+)\.(\d+)(?:\.(\d+))?")
            .Select(x => (Major: int.Parse(x.Groups[1].Value), Minor: int.Parse(x.Groups[2].Value),
                Patch: x.Groups[3].Success ? int.Parse(x.Groups[3].Value) : 0)).ToArray();
        // 4.8 and 4.8.1 are separate MSRC products; 4.8.1 installs report release builds 9000+ (4.8.09032, 4.8.10008).
        var installed481 = installed.Minor == 8 && installed.Build >= 9000;
        if (named.Length == 0 || named.Any(x => x.Major == 4 && x.Minor == installed.Minor
            && (installed.Minor != 8 || (x.Patch == 1) == installed481))) return true;
        // "3.5 AND 4.7.2" is one combined package for 4.7.2 hosts; a 4.8 host gets its own "3.5 AND 4.8" row instead.
        return named.Any(x => x.Major == 4) ? false : null;
    }

    public static SecurityAssessment Assess(SecurityAdvisory advisory, SecurityInventory inventory,
        IReadOnlyDictionary<string, DotnetLine>? dotnet = null)
    {
        var applicable = Applicable(advisory.Product, inventory);
        if (applicable == false) return new("NotApplicable", "與目前作業系統、安裝型態、架構或產品版本不符");
        if (applicable == null) return new("Unknown", advisory.Product.Contains(".NET Framework", StringComparison.OrdinalIgnoreCase)
            ? "盤點不含 .NET Framework 3.5 等並存版本，無法確認是否適用" : "盤點缺少安裝型態或架構等必要資訊，需更新 Worker 後重新確認");
        var fixes = (advisory.Fixes ?? []).Select(x => ParseVersion(x.Version)).Where(x => x is { Build: >= 0 }).Cast<Version>().ToArray();
        if (advisory.Product.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase))
        {
            var current = ParseVersion(inventory.OsBuild);
            if (current is { Build: -1 }) current = new Version(10, 0, current.Major, current.Minor);
            var baseline = fixes.Where(x => current != null && x.Major == current.Major && x.Minor == current.Minor && x.Build == current.Build)
                .OrderBy(x => x).FirstOrDefault();
            // Each "Windows 10/11 Version xxHx" row is fixed on its own build branch; a row whose official fixes are all on
            // other branches is another feature release (e.g. 19045 rows on a 26300 host), not a missing patch.
            if (current != null && baseline == null && fixes.Length > 0
                && fixes.All(x => x.Major == current.Major && x.Minor == current.Minor && x.Build != current.Build))
                return new("NotApplicable", $"公告修補組建屬於其他版本分支（{string.Join("、", fixes.Select(x => x.Build).Distinct())}），與主機組建 {current.Build} 不同");
            if (current == null || baseline == null)
                return WindowsUpdateClear(inventory) ?? new("Unknown", "公告未提供可比對的同分支修補組建，保留待確認", true);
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
        // Every product line named before " on " counts ("3.5 AND 4.8.1" must match an installed 4.8, not only the first 3.5).
        var lines = Regex.Matches(Regex.Split(advisory.Product, @"\s+on\s+", RegexOptions.IgnoreCase)[0], @"\b\d+\.\d+")
            .Select(x => x.Value).Distinct().ToArray();
        var actual = inventory.Products.Where(x => x.Name == name && x.Usage is "Installed" or "Loaded" or "BundledRuntime"
            && (lines.Length == 0 || lines.Any(line => x.Version.StartsWith(line + ".", StringComparison.Ordinal)))).ToArray();
        if (actual.Length == 0) return new("Unknown", "尚無可確認的已安裝或實際載入版本，宣告版本不當成修補證據", false);
        // Windows-serviced .NET Framework rows often carry no FixedBuild; without an official baseline neither risk nor repair is proven.
        if (framework && fixes.Length == 0)
            return WindowsUpdateClear(inventory)
                ?? new("Unknown", "官方未提供 .NET Framework 修補版本，且尚無 Windows Update 已無待安裝更新的回報", false);
        if (framework)
        {
            // The registry Version (4.8.03761, 4.8.04161) is the release, not the patch level; only the loaded clr.dll moves with updates.
            actual = actual.Where(x => x.Usage == "Loaded").ToArray();
            if (actual.Length == 0)
                return WindowsUpdateClear(inventory) ?? new("Unknown", "尚無執行中載入的 .NET Framework 版本可比對修補，保留待確認", false);
        }
        string? latestNote = null;
        foreach (var product in actual)
        {
            var current = ParseVersion(product.Version);
            var baseline = fixes.Where(x => current != null && x.Major == current.Major && x.Minor == current.Minor
                && (!framework || x.Build >= 1000 && current.Build >= 1000)).OrderBy(x => x).FirstOrDefault();
            DotnetLine? info = null;
            if (!framework && current != null)
            {
                if (dotnet != null && dotnet.TryGetValue($"{current.Major}.{current.Minor}", out var line)) info = line;
                // The official release metadata names the runtime release that fixed each CVE; prefer it over MSRC.
                var fromMetadata = info?.Releases.Where(x => x.Cves.Contains(advisory.Cve))
                    .Select(x => ParseVersion((asp ? x.AspNet : x.Runtime) ?? "")).OfType<Version>()
                    .Where(x => x.Major == current.Major && x.Minor == current.Minor).OrderBy(x => x).FirstOrDefault();
                // MSRC FixedBuild for .NET is often an SDK version (10.0.116, 10.0.403); patch 100+ is an SDK feature band,
                // never a runtime patch, so translate it to the runtime that SDK shipped with before comparing.
                var sameLine = fixes.Where(x => x.Major == current.Major && x.Minor == current.Minor).ToArray();
                var fromMsrc = sameLine.Select(x => x.Build < 100 ? x : SdkRuntime(info, x, asp)).OfType<Version>().OrderBy(x => x).FirstOrDefault();
                baseline = fromMetadata ?? fromMsrc;
                if (baseline == null && sameLine.Any(x => x.Build >= 100) && info == null)
                    return new("Unknown", $"官方修補版本 {string.Join("、", sameLine.Select(x => x.ToString(3)))} 為 SDK 版本，需 .NET 官方版本資訊對照 Runtime，保留待確認", false);
            }
            if (!framework && baseline == null && current != null && info != null)
            {
                var latest = ParseVersion((asp ? info.LatestAspNet : info.LatestRuntime) ?? "");
                if (latest != null && current >= latest)
                {
                    latestNote ??= $"官方未列出此漏洞的修補版本；已安裝 {name} {current.Major}.{current.Minor} 最新版 {latest}"
                        + (info.SupportPhase == "eol" ? "（此版本線已停止支援，建議移除或升級）" : "") + "，微軟發布新版時會重新提醒";
                    continue;
                }
                if (latest != null)
                    return new("UpdateAvailable", $"官方未列出此漏洞的修補版本，但 {name} 已有較新版本 {latest}（目前 {product.Version}），建議更新", true);
            }
            if (current == null || baseline == null)
                return (framework ? WindowsUpdateClear(inventory) : null) ?? new("Unknown", "官方修補版本不足，保留待確認", true);
            if (current < baseline)
            {
                // A fix can ship in another assembly than clr.dll; an empty, fresh Windows Update scan outweighs the clr file version.
                if (framework && WindowsUpdateClear(inventory) != null)
                    return new("LatestInstalled", $"載入的 {name} {product.Version} 低於公告檔案版本 {baseline}，但 Windows Update 已無待安裝更新（修補可能位於其他檔案），有新更新時會重新提醒");
                return new("Affected", $"仍有 {name} {product.Version} 低於修補版本 {baseline}", true);
            }
        }
        return latestNote != null ? new("LatestInstalled", latestNote)
            : new("Fixed", "已盤點的相關已安裝、內含及載入 Runtime 均達官方修補版本");
    }

    private static Version? SdkRuntime(DotnetLine? info, Version sdk, bool asp)
    {
        var release = info?.Releases.FirstOrDefault(x => x.Sdks.Contains(sdk.ToString(3)));
        return release == null ? null : ParseVersion((asp ? release.AspNet : release.Runtime) ?? "");
    }

    public static DotnetLine ParseDotnetReleases(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("releases", out var releases) || releases.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException(".NET release metadata schema changed.");
        static string? ReleaseVersion(JsonElement release, string component) =>
            release.TryGetProperty(component, out var node) && node.ValueKind == JsonValueKind.Object
            && node.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String ? version.GetString() : null;
        string? RootText(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var list = releases.EnumerateArray().Select(x => new DotnetRelease(ReleaseVersion(x, "runtime"), ReleaseVersion(x, "aspnetcore-runtime"),
            Items(x, "cve-list").Select(c => c.TryGetProperty("cve-id", out var id) ? id.GetString() : null).OfType<string>()
                .ToHashSet(StringComparer.OrdinalIgnoreCase),
            Items(x, "sdks").Select(sdk => sdk.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null)
                .Append(ReleaseVersion(x, "sdk")).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase))).ToArray();
        var latestAsp = list.Select(x => ParseVersion(x.AspNet ?? "")).OfType<Version>().OrderByDescending(x => x).FirstOrDefault();
        return new(RootText("latest-runtime"), latestAsp?.ToString(3), RootText("support-phase"), list);
    }

    // Windows and in-box .NET Framework are serviced only by cumulative Windows updates. When MSRC gives no comparable
    // build, a recent Windows Update scan with nothing left to install (and no pending restart) is the deciding evidence.
    private static SecurityAssessment? WindowsUpdateClear(SecurityInventory inventory) =>
        inventory is { PendingUpdateCount: 0, RebootPending: false, UpdateSearchAtUtc: { } searched } && searched > DateTime.UtcNow.AddDays(-7)
            ? new("LatestInstalled", $"公告未提供可比對修補版本；Windows Update 於 {searched.AddHours(8):yyyy/MM/dd HH:mm} 檢查已無待安裝更新，已由累積更新涵蓋")
            : null;

    private static Version? ParseVersion(string value)
    {
        if (!Regex.IsMatch(value, @"^\d+\.\d+(?:\.\d+){0,2}$") || !Version.TryParse(value, out var version)) return null;
        return version.Build < 0 ? version : new Version(version.Major, version.Minor, version.Build, Math.Max(0, version.Revision));
    }

    public static IReadOnlyList<SecurityAdvisory> ParseMsrc(string json, DateTime updated)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        // Some legacy monthly documents (2010-2016) are published as stubs without any vulnerability content; that is
        // "nothing to compare", not a source failure, so it must not leave every scan permanently partial.
        if (!root.TryGetProperty("Vulnerability", out var vulnerabilities) || vulnerabilities.ValueKind == JsonValueKind.Null
            || vulnerabilities.ValueKind == JsonValueKind.Array && vulnerabilities.GetArrayLength() == 0) return [];
        if (!root.TryGetProperty("ProductTree", out var tree))
            throw new InvalidDataException("MSRC document schema changed: ProductTree is missing.");
        var products = new Dictionary<string, string>();
        ReadProducts(tree);
        if (products.Count == 0 || root.GetProperty("Vulnerability").ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"MSRC product tree is unavailable ({products.Count} products, Vulnerability is {root.GetProperty("Vulnerability").ValueKind}).");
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
