using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Win32;
using EtheriT.Coker.Application.Shared.Common;

namespace EtheriT.Coker.Provisioning.Worker;

public sealed class SecurityInventoryCollector(ILogger<SecurityInventoryCollector> logger)
{
    private SecurityInventory? cached;
    private DateTime next;

    public SecurityInventory Collect(IReadOnlyList<IisApplicationPoolMetrics>? pools = null)
    {
        if (cached != null && DateTime.UtcNow < next) return cached;
        var products = new List<SecurityProduct>();
        var errors = new List<string>();
        string os = RuntimeInformation.OSDescription, build = Environment.OSVersion.Version.ToString();
        string? installationType = null, displayVersion = null;
        bool? rebootPending = null;
        int? pendingUpdates = null;
        DateTime? updateSearchAt = null;
        var osComplete = !OperatingSystem.IsWindows();
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                os = key?.GetValue("ProductName")?.ToString() ?? os;
                build = $"{key?.GetValue("CurrentBuildNumber")}.{key?.GetValue("UBR")}";
                // Windows 11 keeps ProductName "Windows 10 ..." in the registry; build 22000+ is Windows 11.
                if (os.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(key?.GetValue("CurrentBuildNumber")?.ToString(), out var osBuild) && osBuild >= 22000)
                    os = "Windows 11" + os["Windows 10".Length..];
                installationType = key?.GetValue("InstallationType")?.ToString();
                displayVersion = (key?.GetValue("DisplayVersion") ?? key?.GetValue("ReleaseId"))?.ToString();
                (pendingUpdates, updateSearchAt) = ReadWindowsUpdate();
                using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
                using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
                rebootPending = cbs != null || wu != null;
                osComplete = key != null && !string.IsNullOrWhiteSpace(installationType)
                    && key.GetValue("CurrentBuildNumber") != null && key.GetValue("UBR") != null;
                using var framework = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
                if (framework?.GetValue("Version") is string version)
                    products.Add(new(".NET Framework", version, "Installed"));
            }
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { AppContext.BaseDirectory };
            var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "inetsrv", "config", "applicationHost.config");
            if (File.Exists(config))
            {
                var states = (pools ?? []).SelectMany(x => x.SiteBindings ?? []).GroupBy(x => x.SiteName, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(x => x.Key, x => x.Select(s => s.State).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
                        ? x.First().State : "Unknown", StringComparer.OrdinalIgnoreCase);
                var scope = SecurityInventoryScope.Select(XDocument.Load(config), states);
                roots.UnionWith(scope.Roots);
                errors.AddRange(scope.Warnings);
            }
            foreach (var baseDir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Distinct())
            {
                var shared = Path.Combine(baseDir, "dotnet", "shared");
                if (!Directory.Exists(shared)) continue;
                foreach (var family in Directory.GetDirectories(shared))
                    foreach (var version in Directory.GetDirectories(family))
                        products.Add(new(Path.GetFileName(family), Path.GetFileName(version), "Installed"));
            }
            foreach (var root in roots)
            {
                if (!Directory.Exists(root))
                {
                    errors.Add("部分啟用應用程式根目錄不存在或無法讀取");
                    logger.LogWarning("Security inventory application root is unavailable: {Root}", root);
                    continue;
                }
                try
                {
                    // Only deployed application manifests, never source trees or configuration secrets.
                    foreach (var file in Directory.EnumerateFiles(root, "*.runtimeconfig.json"))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(file));
                        var options = doc.RootElement.GetProperty("runtimeOptions");
                        if (options.TryGetProperty("framework", out var f)) AddFramework(f, "ApplicationManifest");
                        foreach (var field in new[] { "frameworks", "includedFrameworks" })
                            if (options.TryGetProperty(field, out var fs)) foreach (var item in fs.EnumerateArray())
                                AddFramework(item, field == "includedFrameworks" ? "BundledRuntime" : "ApplicationManifest");
                    }
                    foreach (var file in Directory.EnumerateFiles(root, "*.deps.json"))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(file));
                        if (!doc.RootElement.TryGetProperty("libraries", out var libraries)) continue;
                        foreach (var lib in libraries.EnumerateObject())
                        {
                            if (!lib.Value.TryGetProperty("type", out var type) || type.GetString() != "package") continue;
                            var split = lib.Name.LastIndexOf('/');
                            if (split > 0) products.Add(new(lib.Name[..split], lib.Name[(split + 1)..], "NuGet"));
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Add("部分應用程式版本清單讀取失敗");
                    logger.LogWarning("Security inventory manifest read failed: {Root}, {ErrorType}", root, ex.GetType().Name);
                }
            }
            // Actual loaded CLR, including self-contained applications; do not claim requested framework = loaded runtime.
            foreach (var process in Process.GetProcesses())
            {
                using (process)
                {
                    if (process.ProcessName is not ("dotnet" or "w3wp") && process.Id != Environment.ProcessId) continue;
                    try
                    {
                        foreach (ProcessModule module in process.Modules)
                            if (module.ModuleName.Equals("coreclr.dll", StringComparison.OrdinalIgnoreCase)
                                || module.ModuleName.Equals("clr.dll", StringComparison.OrdinalIgnoreCase))
                                products.Add(new(module.ModuleName == "clr.dll" ? ".NET Framework" : "Microsoft.NETCore.App",
                                    module.FileVersionInfo.ProductVersion?.Split('+')[0] ?? "Unknown", "Loaded"));
                    }
                    catch { errors.Add("部分執行中程序的 Runtime 無法讀取"); }
                }
            }
        }
        catch { errors.Add("主機版本盤點未完整完成"); }
        if (!osComplete) errors.Add("主機作業系統資訊未完整取得");
        next = DateTime.UtcNow.Add(errors.Count == 0 ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(5));
        var distinct = products.Distinct().ToArray();
        if (distinct.Length > 2000) errors.Add("盤點超過可回報上限，尚未完整收錄");
        cached = new(DateTime.UtcNow, os, build, distinct.Take(2000).ToArray(),
            errors.Count == 0 ? null : string.Join("；", errors.Distinct()),
            OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsLinux() ? "Linux" : OperatingSystem.IsMacOS() ? "MacOS" : "Unknown",
            RuntimeInformation.OSArchitecture.ToString(), installationType, rebootPending, errors.Count == 0,
            osComplete, osComplete && errors.Count == 0, displayVersion, pendingUpdates, updateSearchAt);
        return cached;

        (int?, DateTime?) ReadWindowsUpdate()
        {
            try
            {
                // Offline search only reads the result of the last Windows Update scan; it never downloads or installs.
                dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
                dynamic searcher = session.CreateUpdateSearcher();
                searcher.Online = false;
                int count = searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Software'").Updates.Count;
                dynamic auto = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.AutoUpdate")!)!;
                object last = auto.Results.LastSearchSuccessDate;
                // WUA reports this date in UTC.
                return (count, last is DateTime date && date.Year > 2000 ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : null);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Windows Update status unavailable: {ErrorType}", ex.GetType().Name);
                return (null, null);
            }
        }

        void AddFramework(JsonElement f, string usage)
        {
            if (f.TryGetProperty("name", out var name) && f.TryGetProperty("version", out var version))
                products.Add(new(name.GetString() ?? "Unknown", version.GetString() ?? "Unknown", usage));
        }
    }
}
