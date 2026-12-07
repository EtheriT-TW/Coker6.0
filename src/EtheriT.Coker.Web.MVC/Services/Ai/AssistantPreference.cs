using System.Text.Json;
using EtheriT.Coker.Application.Shared.Ai;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AssistantPreference(string Tone = "inherit", string Detail = "inherit")
{
    [System.Text.Json.Serialization.JsonIgnore, Newtonsoft.Json.JsonIgnore]
    public bool IsValid => (Tone is "inherit" or "friendly" or "professional" or "direct") && (Detail is "inherit" or "brief" or "normal" or "detailed");
    public static AiMemoryScope SystemScope => new(0, null, null, "assistant", "system-style");
    public static AiMemoryScope PersonalScope(long site, long person) => new(2, site, person, "assistant", "personal-style");
    public static string Key => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("assistant-style-preference-v1"))).ToLowerInvariant();
    public static AssistantPreference Read(AiMemoryDocument? document, bool system = false)
    {
        var value = document == null ? system ? new AssistantPreference("friendly", "normal") : new AssistantPreference()
            : JsonSerializer.Deserialize<AssistantPreference>(document.Payload);
        if (value == null || !value.IsValid || system && (value.Tone == "inherit" || value.Detail == "inherit"))
            throw new AiSettingsException("AI 偏好格式不完整，請重新設定。");
        return value;
    }
    public static AssistantConversationStyle Resolve(AssistantPreference system, AssistantConversationStyle site, AssistantPreference person) =>
        new(person.Tone != "inherit" ? person.Tone : site.Tone != "inherit" ? site.Tone : system.Tone,
            person.Detail != "inherit" ? person.Detail : site.Detail != "inherit" ? site.Detail : system.Detail, site.Enabled);
}
