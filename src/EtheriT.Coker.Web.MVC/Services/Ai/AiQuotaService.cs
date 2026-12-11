using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public sealed record AiQuotaInput(long WebsiteId, string Revision, decimal? Balance, decimal? WarningThreshold);

public sealed record AiQuotaView(long WebsiteId, decimal? Balance, decimal? WarningThreshold, DateTime? CalibratedAtUtc,
    DateTime? SuspendedAtUtc, string? SuspensionReason, bool EstimateInvalid, AiQuotaEstimate? Estimate);

public sealed class AiQuotaService(CokerDbContext db, LoginUserData user, WebsiteAiSettingsService settings,
    AiQuotaCalculator calculator)
{
    internal static string Account(WebsiteAiSettings current) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] { current.Provider, current.ApiKey, current.ClaudeWorkspaceId }))));

    internal Task<WebsiteAiQuotaState?> ReadAsync(long site, CancellationToken token) =>
        db.Set<WebsiteAiQuotaState>().AsNoTracking().SingleOrDefaultAsync(x => x.FK_WebsiteId == site, token);

    public async Task<bool> IsSuspendedAsync(long site, CancellationToken token)
    {
        if (site <= 0 || (await ReadAsync(site, token))?.SuspendedAtUtc is null) return false;
        return (await settings.GetForWebsiteAsync(site, token)).EffectiveProvider != "self";
    }

    internal async Task<AiQuotaView> ViewAsync(WebsiteAiSettings current, CancellationToken token)
    {
        var state = await ReadAsync(current.WebsiteId, token);
        var estimate = await calculator.GetAsync(current, state, DateTime.UtcNow, token);
        return new(current.WebsiteId, state?.Balance, state?.WarningThreshold,
            state?.CalibratedAtUtc is DateTime calibrated ? DateTime.SpecifyKind(calibrated, DateTimeKind.Utc) : null,
            state?.SuspendedAtUtc is DateTime suspended ? DateTime.SpecifyKind(suspended, DateTimeKind.Utc) : null,
            state?.SuspensionReason,
            state is { Balance: not null } && (state.EstimateInvalid || state.CalibrationAccount != Account(current)),
            estimate);
    }

    internal async Task SaveCalibrationAsync(WebsiteAiSettings current, AiQuotaInput input, CancellationToken token)
    {
        if (current.WebsiteId != input.WebsiteId || current.Revision != input.Revision)
            throw new AiSettingsException("站台或 AI 設定已變更，請重新載入。");
        if (current.EffectiveProvider == "self" || !Valid(input.Balance) || !Valid(input.WarningThreshold))
            throw new AiSettingsException("請先設定外部 AI，並輸入最多八位小數的非負金額。");

        var state = await TrackAsync(current.WebsiteId, token);
        state.Balance = input.Balance;
        state.WarningThreshold = input.WarningThreshold;
        state.CalibratedAtUtc = input.Balance.HasValue ? DateTime.UtcNow : null;
        state.CalibrationAccount = input.Balance.HasValue ? Account(current) : null;
        state.EstimateInvalid = false;
        state.WarnedForCalibrationUtc = null;
        state.NextProbeAtUtc = null;
        await CommitUserChangeAsync(state);
    }

    internal async Task ReportAsync(WebsiteAiSettings request, int status, string detail, CancellationToken token)
    {
        var current = await settings.GetForWebsiteAsync(request.WebsiteId, token);
        if (current.Revision != request.Revision || Account(current) != Account(request)) return;
        var state = await TrackAsync(current.WebsiteId, token);
        if (state.SuspendedAtUtc != null) return;
        Suspend(state, AiQuotaError.Reported, current, status, detail);
        await CommitAsync(state, token);
    }

    internal void Suspend(WebsiteAiQuotaState state, string reason, WebsiteAiSettings current, int status, string detail)
    {
        state.SuspensionReason = reason;
        state.SuspendedAtUtc = DateTime.UtcNow;
        Notify(state, "AI 因額度不足暫停",
            $"原因：{(reason == AiQuotaError.Estimated ? "估算歸零" : "供應商回報額度不足")}\n供應商：{current.EffectiveProvider}\n模型：{current.Model}\nHTTP：{status}\n錯誤內容：{detail}");
    }

    internal void Resume(WebsiteAiQuotaState state, bool automatic)
    {
        state.SuspendedAtUtc = null;
        state.SuspensionReason = null;
        state.NextProbeAtUtc = null;
        state.EstimateInvalid = automatic;
        Notify(state, "AI 已恢復", automatic ? "AI 已恢復，請重新填寫目前餘額。" : "AI 已完成餘額校正和連線測試。");
    }

    internal void Notify(WebsiteAiQuotaState state, string subject, string message) =>
        db.Add(new WebsiteAiQuotaNotification
        {
            Id = Guid.NewGuid(), FK_WebsiteId = state.FK_WebsiteId, CreatedAtUtc = DateTime.UtcNow,
            Subject = $"[AI 額度] {subject}", Body = $"站台 ID：{state.FK_WebsiteId}\n{message}"
        });

    internal async Task<WebsiteAiQuotaState> TrackAsync(long site, CancellationToken token)
    {
        var state = await db.Set<WebsiteAiQuotaState>().SingleOrDefaultAsync(x => x.FK_WebsiteId == site, token);
        if (state is not null) return state;
        state = new WebsiteAiQuotaState { FK_WebsiteId = site };
        db.Add(state);
        return state;
    }

    internal Task CommitUserChangeAsync(WebsiteAiQuotaState state)
    {
        state.Version = Guid.NewGuid();
        return user.SaveChanges(state);
    }

    internal Task CommitAsync(WebsiteAiQuotaState state, CancellationToken token)
    {
        // Hangfire has no signed-in user. Preserve the previous editor and record only time.
        state.Version = Guid.NewGuid();
        if (db.Entry(state).State == EntityState.Added) state.CreationTime = DateTime.Now;
        else state.LastModificationTime = DateTime.Now;
        return db.SaveChangesAsync(token);
    }

    private static bool Valid(decimal? amount) => amount is null ||
        (amount >= 0 && amount < 100_000_000_000m && decimal.Round(amount.Value, 8) == amount);
}
