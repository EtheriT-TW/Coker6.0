using System.Globalization;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

internal static partial class AiOfficialPriceParser
{
    [GeneratedRegex(@"^[a-z0-9][a-z0-9.\-]{0,149}$", RegexOptions.CultureInvariant)]
    private static partial Regex ModelId();
    [GeneratedRegex(@"^\$(\d+(?:\.\d{1,8})?)$", RegexOptions.CultureInvariant)]
    private static partial Regex Dollar();
    [GeneratedRegex(@"^\$(\d+(?:\.\d{1,8})?)(?:\s*\((?:text(?:\s*/\s*(?:image|video))*|including thinking tokens)\))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GeminiDollar();
    [GeneratedRegex(@"<sup>.*?</sup>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Footnote();
    [GeneratedRegex(@"\[([^\]]+)\]\([^\)]+\)", RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    internal static IEnumerable<AiOfficialPrice> OpenAi(string document)
    {
        var standard = Section(document, "### Standard pricing data", "### ");
        if (document.Contains("Prices per 1M tokens", StringComparison.OrdinalIgnoreCase) is false) yield break;
        string[] shortHeader = ["Model", "Short context input", "Short context output", "Short context cached input", "Short context 30m write"];
        string[] simpleHeader = ["Model", "Input", "Output", "Cached input"];
        var mode = 0;
        foreach (var row in Rows(standard))
        {
            if (row[0] == "Model")
            {
                mode = row.Take(shortHeader.Length).SequenceEqual(shortHeader) ? 5
                    : row.SequenceEqual(simpleHeader) ? 4 : 0;
                continue;
            }
            if (mode == 0 || row.Length < mode || !Money(row[1], out var input)
                || !Money(row[2], out var output) || !Money(row[3], out var read, allowDash: true)) continue;
            var write = 0m;
            if (mode == 5 && !Money(row[4], out write, allowDash: true)) continue;
            var model = row[0].Replace(" (<272K context length)", "", StringComparison.Ordinal);
            if (ModelId().IsMatch(model)) yield return new("openai", model, input, output, read, write);
        }
    }

    internal static IEnumerable<AiOfficialPrice> Claude(string document, string models)
    {
        // Map display names to explicitly published first-party API IDs and aliases.
        var names = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Claude Opus 4.6"] = ["claude-opus-4-6"],
            ["Claude Sonnet 4.6"] = ["claude-sonnet-4-6"],
            ["Claude Haiku 4.5"] = ["claude-haiku-4-5", "claude-haiku-4-5-20251001"]
        };
        var modelRows = Rows(models).ToArray();
        var labels = modelRows.FirstOrDefault(x => x[0] == "Model page");
        var ids = modelRows.FirstOrDefault(x => x[0] == "Claude API ID");
        var aliases = modelRows.FirstOrDefault(x => x[0] == "Claude API alias");
        if (labels is not null && ids is not null && labels.Length == ids.Length)
        {
            for (var i = 1; i < ids.Length; i++)
            {
                var id = ids[i].Trim('`');
                if (!id.StartsWith("claude-", StringComparison.Ordinal) || !ModelId().IsMatch(id)) continue;
                var alias = aliases?.Length == ids.Length ? aliases[i].Trim('`') : "";
                names[Link().Replace(labels[i], "$1")] = alias.StartsWith("claude-", StringComparison.Ordinal)
                    && alias != id && ModelId().IsMatch(alias) ? [id, alias] : [id];
            }
        }
        var pricing = Section(document, "## Model pricing", "## ");
        var header = false;
        foreach (var row in Rows(pricing))
        {
            if (row[0] == "Model")
            {
                header = row.SequenceEqual(["Model", "Base input tokens", "5m cache writes", "1h cache writes", "Cache hits and refreshes", "Output tokens"]);
                continue;
            }
            if (!header || row.Length != 6 || !names.TryGetValue(Link().Replace(row[0], "$1"), out var modelsForRow)
                || !ClaudeMoney(row[1], out var input) || !ClaudeMoney(row[2], out var write)
                || !ClaudeMoney(row[4], out var read) || !ClaudeMoney(row[5], out var output)) continue;
            foreach (var model in modelsForRow) yield return new("claude", model, input, output, read, write);
        }
    }

    internal static IEnumerable<AiOfficialPrice> Gemini(string document)
    {
        foreach (var block in document.Replace("\r\n", "\n").Split("\n## "))
        {
            var heading = block.Split('\n', 2)[0];
            var id = Regex.Match(heading, """\{% id="(gemini-[a-z0-9.\-]+)" %\}""").Groups[1].Value;
            if (!ModelId().IsMatch(id) || id.Contains("image") || id.Contains("live") || id.Contains("audio")
                || id.Contains("tts") || id.Contains("embedding") || id.Contains("transcribe")) continue;
            var standard = Section(block, "{% tab title=\"Standard\" %}", "{% /tab %}");
            if (!standard.Contains("Paid Tier, per 1M tokens in USD", StringComparison.Ordinal)) continue;
            var fields = standard.Split("\n  ---", StringSplitOptions.None)
                .Select(part => part.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToArray();
            if (!GeminiField(fields, "Input price", out var input) || !GeminiField(fields, "Output price", out var output)) continue;
            if (!GeminiField(fields, "Context caching price", out var read, allowUnavailable: true)) continue;
            yield return new("gemini", id, input, output, read, 0m);
        }
    }

    private static bool GeminiField(string[][] fields, string label, out decimal amount, bool allowUnavailable = false)
    {
        amount = 0;
        var field = fields.SingleOrDefault(part => part.Length >= 3 && part[0].StartsWith("* " + label, StringComparison.Ordinal));
        if (field is null || !field[1].StartsWith("* ", StringComparison.Ordinal) || !field[2].StartsWith("* ", StringComparison.Ordinal)) return false;
        var raw = field[2][2..];
        if (allowUnavailable && raw == "Not available") return true;
        var match = GeminiDollar().Match(raw);
        // Reject extra context-tier branches. Audio and hourly storage describe different units.
        return match.Success && field.Skip(3).Where(x => x.StartsWith('$'))
            .All(x => x.EndsWith("(audio)", StringComparison.OrdinalIgnoreCase) || x.EndsWith("(storage price)", StringComparison.OrdinalIgnoreCase))
            && decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    private static bool ClaudeMoney(string raw, out decimal amount)
    {
        const string unit = " / MTok";
        var value = Footnote().Replace(raw, "").Trim();
        amount = 0;
        return value.EndsWith(unit, StringComparison.Ordinal) && Money(value[..^unit.Length], out amount);
    }

    private static bool Money(string raw, out decimal amount, bool allowDash = false)
    {
        amount = 0;
        var match = Dollar().Match(raw);
        return (allowDash && raw is "-" or "—") || (match.Success
            && decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount));
    }

    private static string Section(string document, string heading, string next)
    {
        var start = document.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0) return "";
        start += heading.Length;
        var end = document.IndexOf(next, start, StringComparison.Ordinal);
        return end < 0 ? "" : document[start..end];
    }

    private static IEnumerable<string[]> Rows(string table) => table.Split('\n')
        .Select(line => line.Trim())
        .Where(line => line.StartsWith('|') && line.EndsWith('|'))
        .Select(line => line[1..^1].Split('|', StringSplitOptions.TrimEntries));
}
