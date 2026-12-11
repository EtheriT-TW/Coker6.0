using System.Text.Json;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

internal static class AiQuotaError
{
    internal const string Message = "使用量到達上限，請聯繫管理者";
    internal const string Reported = "provider";
    internal const string Estimated = "estimate";

    internal static bool IsExhausted(string provider, int status, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
                return false;

            string Read(string key) => error.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? "" : "";

            return provider switch
            {
                "openai" when status == 429 => Read("code") is "insufficient_quota" or "credit_balance_exhausted"
                    or "organization_spend_limit_exceeded" or "project_spend_limit_exceeded" or "api_key_spend_limit_exceeded",
                "claude" when status == 400 => Read("type") == "invalid_request_error"
                    && Read("message").Contains("credit balance is too low", StringComparison.OrdinalIgnoreCase),
                // RESOURCE_EXHAUSTED is also returned for temporary Gemini rate limits.
                _ => false
            };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }
    }
}
