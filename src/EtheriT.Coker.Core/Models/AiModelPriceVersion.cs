namespace EtheriT.Coker.Core.Models;

// A null website identifies public pricing; a website identifies its own override history.
public sealed class AiModelPriceVersion
{
    public long Id { get; set; }
    public long? FK_WebsiteId { get; set; }
    public bool OverrideRemoved { get; set; }
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public decimal Input { get; set; }
    public decimal Output { get; set; }
    public decimal CacheRead { get; set; }
    public decimal CacheWrite { get; set; }
    public string SourceUrl { get; set; } = "";
    public DateTime EffectiveAtUtc { get; set; }
    public DateTime FetchedAtUtc { get; set; }
    public DateTime LastVerifiedAtUtc { get; set; }
}
