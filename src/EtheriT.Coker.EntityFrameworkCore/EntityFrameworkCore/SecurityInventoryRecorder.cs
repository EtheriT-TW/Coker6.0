using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;

public static class SecurityInventoryRecorder
{
    public static async Task RecordAsync(CokerDbContext db, string serverId, SecurityInventory snapshot, CancellationToken token)
    {
        if (snapshot.Products is null || snapshot.Products.Count > 2000 || serverId.Length > 100
            || string.IsNullOrWhiteSpace(snapshot.OsName) || snapshot.OsName.Length > 300
            || snapshot.OsBuild is null || snapshot.OsBuild.Length > 100
            || snapshot.OsFamily?.Length > 30 || snapshot.DisplayVersion?.Length > 30 || snapshot.PendingUpdateCount < 0 || snapshot.Architecture?.Length > 30 || snapshot.InstallationType?.Length > 50
            || snapshot.Products.Any(x => x is null || string.IsNullOrWhiteSpace(x.Name) || x.Name.Length > 300
                || string.IsNullOrWhiteSpace(x.Version) || x.Version.Length > 150 || x.Usage is null || x.Usage.Length > 50)
            || snapshot.CollectedAtUtc > DateTime.UtcNow.AddMinutes(5))
            throw new ArgumentException("Invalid security inventory.");
        var latest = await db.SecurityInventories.Where(x => x.ServerId == serverId)
            .OrderByDescending(x => x.CollectedAtUtc).ThenByDescending(x => x.Id).FirstOrDefaultAsync(token);
        if (latest != null && snapshot.CollectedAtUtc < latest.CollectedAtUtc) return;
        if (snapshot.OsInventoryComplete == false || snapshot.Error != null && snapshot.OsInventoryComplete != true)
        {
            // Keep the last good inventory; never turn a failed probe into an empty successful report.
            if (latest == null)
            {
                latest = new SecurityInventoryRecord { ServerId = serverId, SnapshotJson = JsonSerializer.Serialize(snapshot),
                    CollectedAtUtc = snapshot.CollectedAtUtc };
                db.SecurityInventories.Add(latest);
            }
            var error = snapshot.Error ?? "主機作業系統資訊未完整取得";
            latest.LastError = error[..Math.Min(error.Length, 1000)];
            return;
        }
        var products = snapshot.Products.OrderBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.Version, StringComparer.Ordinal)
            .ThenBy(x => x.Usage, StringComparer.Ordinal).ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { snapshot.OsName, snapshot.OsBuild,
            snapshot.OsFamily, snapshot.Architecture, snapshot.InstallationType, snapshot.RebootPending,
            snapshot.PackageInventoryComplete, snapshot.OsInventoryComplete, snapshot.RuntimeInventoryComplete,
            snapshot.Error, snapshot.DisplayVersion, snapshot.PendingUpdateCount, snapshot.UpdateSearchAtUtc, Products = products }))));
        if (latest?.Fingerprint == hash)
        {
            latest.LastReportedAtUtc = snapshot.CollectedAtUtc;
            latest.LastError = null;
            return;
        }
        if (latest != null && latest.CollectedAtUtc == snapshot.CollectedAtUtc)
        {
            // Same collection re-sent with a different fingerprint (e.g. the hash fields changed after a Platform deploy):
            // (ServerId, CollectedAtUtc) is unique, so refresh the row instead of failing every heartbeat.
            latest.Fingerprint = hash;
            latest.SnapshotJson = JsonSerializer.Serialize(snapshot with { Products = products });
            latest.LastReportedAtUtc = snapshot.CollectedAtUtc;
            latest.LastError = null;
            return;
        }
        db.SecurityInventories.Add(new SecurityInventoryRecord { ServerId = serverId, Fingerprint = hash,
            SnapshotJson = JsonSerializer.Serialize(snapshot with { Products = products }), CollectedAtUtc = snapshot.CollectedAtUtc,
            LastReportedAtUtc = snapshot.CollectedAtUtc });
    }
}
