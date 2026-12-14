namespace EtheriT.Coker.Application.Shared.Common;

// Also linked into the standalone provisioning agent; no extra runtime dependencies.
public sealed record SecurityInventory(DateTime CollectedAtUtc, string OsName, string OsBuild,
    IReadOnlyList<SecurityProduct> Products, string? Error = null);
public sealed record SecurityProduct(string Name, string Version, string Usage);
