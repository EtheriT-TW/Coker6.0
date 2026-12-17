namespace EtheriT.Coker.Application.Shared.Common;

// Also linked into the standalone provisioning agent; no extra runtime dependencies.
public sealed record SecurityInventory(DateTime CollectedAtUtc, string OsName, string OsBuild,
    IReadOnlyList<SecurityProduct> Products, string? Error = null,
    string? OsFamily = null, string? Architecture = null, string? InstallationType = null,
    bool? RebootPending = null, bool PackageInventoryComplete = false,
    bool? OsInventoryComplete = null, bool? RuntimeInventoryComplete = null,
    // Feature release code (25H2, 1809) and the last offline Windows Update scan; null on older agents.
    string? DisplayVersion = null, int? PendingUpdateCount = null, DateTime? UpdateSearchAtUtc = null);
public sealed record SecurityProduct(string Name, string Version, string Usage);
