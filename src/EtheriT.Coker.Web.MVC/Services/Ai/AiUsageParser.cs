using System.Text.Json;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

internal sealed record AiUsage(int? Input, int? Output, int? CacheRead, int? CacheWrite, int? Reasoning);

internal static class AiUsageParser
{
    public static AiUsage? Read(string provider, JsonElement root)
    {
        var usage = Property(root, provider == "gemini" ? "usageMetadata" : "usage");
        if (usage.ValueKind != JsonValueKind.Object) return null;

        switch (provider)
        {
            case "openai":
                return new(Number(usage, "input_tokens"), Number(usage, "output_tokens"),
                    Number(Property(usage, "input_tokens_details"), "cached_tokens"), null,
                    Number(Property(usage, "output_tokens_details"), "reasoning_tokens"));
            case "gemini":
                var thoughts = Number(usage, "thoughtsTokenCount");
                return new(Number(usage, "promptTokenCount"), Sum(Number(usage, "candidatesTokenCount"), thoughts),
                    Number(usage, "cachedContentTokenCount"), null, thoughts);
            case "claude":
                var read = Number(usage, "cache_read_input_tokens");
                var write = Number(usage, "cache_creation_input_tokens");
                return new(Sum(Number(usage, "input_tokens"), read, write), Number(usage, "output_tokens"), read, write, null);
            default:
                return null;
        }
    }

    private static JsonElement Property(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) ? value : default;

    private static int? Number(JsonElement node, string name)
    {
        var value = Property(node, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0 ? number : null;
    }

    private static int? Sum(params int?[] numbers)
    {
        if (numbers.All(x => !x.HasValue)) return null;
        var total = numbers.Sum(x => (long)x.GetValueOrDefault());
        return total <= int.MaxValue ? (int)total : null;
    }
}
