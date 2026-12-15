using System.Xml.Linq;

namespace EtheriT.Coker.Application.Shared.Common;

public sealed record SecurityApplicationScope(IReadOnlyList<string> Roots, IReadOnlyList<string> Warnings)
{
    public bool Complete => Warnings.Count == 0;
}

public static class SecurityInventoryScope
{
    public static SecurityApplicationScope Select(XDocument config, IReadOnlyDictionary<string, string> siteStates)
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var sites = config.Root?.Element("system.applicationHost")?.Element("sites");
        if (sites == null) return new([], ["無法解析 IIS 網站範圍，應用程式盤點尚未完整"]);
        foreach (var site in sites.Elements("site"))
        {
            var name = (string?)site.Attribute("name") ?? "";
            if (!siteStates.TryGetValue(name, out var state) || !state.Equals("Started", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(state, "Stopped", StringComparison.OrdinalIgnoreCase))
                    warnings.Add("部分網站即時狀態無法確認，應用程式盤點尚未完整");
                continue;
            }
            if (!site.Elements("application").Any()) warnings.Add("部分啟用網站未提供應用程式設定");
            foreach (var application in site.Elements("application"))
            {
                // An IIS application has its own '/' vdir. Auxiliary vdirs such as /.well-known are not app roots.
                var root = application.Elements("virtualDirectory").FirstOrDefault(x => (string?)x.Attribute("path") == "/");
                var path = (string?)root?.Attribute("physicalPath");
                if (string.IsNullOrWhiteSpace(path)) warnings.Add("部分啟用網站未提供應用程式根目錄");
                else roots.Add(Environment.ExpandEnvironmentVariables(path));
            }
        }
        return new(roots.ToArray(), warnings.Distinct().ToArray());
    }
}
