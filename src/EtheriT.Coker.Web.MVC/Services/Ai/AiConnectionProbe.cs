using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed class AiConnectionProbe(IAiClient client, CanvasAiAvailability selfAvailability)
{
    internal async Task<AiChatResult> RunAsync(WebsiteAiSettings settings, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            if (settings.EffectiveProvider == "self")
            {
                var readiness = await selfAvailability.CheckAsync(timeout.Token);
                return new(readiness.Available ? 200 : 503, null, readiness.Available ? "連線成功" : "系統預設 AI 服務尚未就緒。");
            }

            var result = await client.ProbeAsync(settings, new("Return only JSON: {\"ok\":true}.",
                [new("user", "Connection test. Return the requested JSON.")])
                { Feature = AiUsageFeatures.ConnectionTest, ResponseFormat = AiResponseFormat.JsonObject }, timeout.Token);
            if (result.Status != 200) return result;
            var content = (result.Content ?? "").Trim();
            if (content.StartsWith("```", StringComparison.Ordinal))
            {
                var start = content.IndexOf('\n');
                var end = content.LastIndexOf("```", StringComparison.Ordinal);
                if (start >= 0 && end > start) content = content[(start + 1)..end].Trim();
            }
            using var json = JsonDocument.Parse(content);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("ok", out var ok)
                && ok.ValueKind == JsonValueKind.True
                ? new(200, null, "連線成功")
                : new(422, null, "AI 可連線，但測試回覆未符合要求。");
        }
        catch (JsonException) { return new(422, null, "AI 測試回覆不是預期的 JSON 格式。"); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(504, null, "AI 連線測試逾時。"); }
    }
}
