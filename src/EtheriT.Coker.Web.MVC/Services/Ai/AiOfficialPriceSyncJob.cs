using System.Text;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed class AiOfficialPriceSyncJob(IHttpClientFactory clients, IServiceScopeFactory scopes, ILogger<AiOfficialPriceSyncJob> logger)
{
    internal const string ClientName = "AiOfficialPriceDocuments";
    private const string OpenAiUrl = "https://developers.openai.com/api/docs/pricing.md";
    private const string ClaudeUrl = "https://platform.claude.com/docs/en/about-claude/pricing.md";
    private const string ClaudeModelsUrl = "https://platform.claude.com/docs/en/models/overview.md";
    private const string GeminiUrl = "https://aistudio.google.com/docs/pricing.md";

    [DisableConcurrentExecution(120)]
    public async Task RunAsync(CancellationToken token)
    {
        foreach (var (provider, url) in new[] { ("openai", OpenAiUrl), ("claude", ClaudeUrl), ("gemini", GeminiUrl) })
        {
            try
            {
                using var client = clients.CreateClient(ClientName);
                var document = await DownloadAsync(client, url, token);
                var rates = provider switch
                {
                    "openai" => AiOfficialPriceParser.OpenAi(document),
                    "claude" => AiOfficialPriceParser.Claude(document, await DownloadAsync(client, ClaudeModelsUrl, token)),
                    _ => AiOfficialPriceParser.Gemini(document)
                };
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
                await SaveAsync(db, provider, url, rates, DateTime.UtcNow, token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                logger.LogWarning("Official AI price synchronization failed. Provider={Provider}, ErrorType={ErrorType}",
                    provider, ex.GetType().Name);
            }
        }
    }

    internal static async Task SaveAsync(CokerDbContext db, string provider, string url,
        IEnumerable<AiOfficialPrice> rates, DateTime fetchedAt, CancellationToken token)
    {
        var rows = rates.Distinct().ToDictionary(x => x.Model, StringComparer.OrdinalIgnoreCase);
        if (rows.Count == 0 || rows.Values.Any(x => x.Provider != provider || !ValidRate(x.Input)
            || !ValidRate(x.Output) || !ValidRate(x.CacheRead) || !ValidRate(x.CacheWrite)))
            throw new InvalidDataException("The official pricing document has no usable standard rates.");

        var models = rows.Keys.ToArray();
        var latest = await db.Set<AiModelPriceVersion>()
            .Where(x => x.FK_WebsiteId == null && x.Provider == provider && models.Contains(x.Model))
            .GroupBy(x => x.Model)
            .Select(group => group.OrderByDescending(x => x.EffectiveAtUtc).First()).ToListAsync(token);
        var byModel = latest.ToDictionary(x => x.Model, StringComparer.OrdinalIgnoreCase);
        foreach (var (model, rate) in rows)
        {
            if (byModel.TryGetValue(model, out var prior))
            {
                if (fetchedAt <= prior.LastVerifiedAtUtc) continue;
                if (rate == AiOfficialPriceCatalog.RateOf(prior))
                {
                    prior.LastVerifiedAtUtc = fetchedAt;
                    continue;
                }
            }
            // The documents publish standard rates but do not consistently publish
            // an effective UTC timestamp per row. Use the time we verified the change.
            db.Add(new AiModelPriceVersion
            {
                Provider = provider, Model = model, SourceUrl = url,
                Input = rate.Input, Output = rate.Output, CacheRead = rate.CacheRead, CacheWrite = rate.CacheWrite,
                EffectiveAtUtc = fetchedAt, FetchedAtUtc = fetchedAt, LastVerifiedAtUtc = fetchedAt
            });
        }
        await db.SaveChangesAsync(token);
    }

    private static bool ValidRate(decimal value) => value >= 0 && value < 100_000_000_000m
        && decimal.Round(value, 8) == value;

    private static async Task<string> DownloadAsync(HttpClient client, string url, CancellationToken token)
    {
        const int limit = 2 * 1024 * 1024;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var content = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer, timeout.Token)) != 0)
        {
            if (content.Length + read > limit) throw new InvalidDataException();
            content.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(content.GetBuffer(), 0, (int)content.Length);
    }
}
