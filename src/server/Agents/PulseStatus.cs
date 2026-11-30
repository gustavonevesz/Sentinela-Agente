using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Agents;

internal sealed class PulseStatus(IConfiguration config, TimeProvider clock)
{
    private readonly DateTimeOffset startedAt = clock.GetUtcNow();
    public int HeartbeatSeconds { get; } = Math.Clamp(config.GetValue("Pulse:HeartbeatSeconds", 120), 2, 600);
    public int InventorySeconds { get; } = Math.Clamp(config.GetValue("Pulse:InventorySeconds", 10800), 10, 86400);
    public int TimeoutSeconds { get; } = Math.Clamp(config.GetValue("Pulse:TimeoutSeconds", 300), 5, 3600);
    public DateTimeOffset Now => clock.GetUtcNow();
    public DateTimeOffset Cutoff => Now.AddSeconds(-Math.Max(HeartbeatSeconds * 2, TimeoutSeconds));

    public async Task<bool> HasCoverageAsync(AssetData db, CancellationToken cancellation)
    {
        var cutoff = Cutoff;
        return startedAt < cutoff && await (from pulse in db.Pulses
                                            join installation in db.Installations on pulse.InstallationId equals installation.Id
                                            where installation.RevokedAt == null && pulse.LastSeenAt >= cutoff
                                            select pulse).AnyAsync(cancellation);
    }

    public string Describe(Guid? installationId, DateTimeOffset? lastSeen, bool hasCoverage)
    {
        if (installationId is null) return "unmonitored";
        if (lastSeen >= Cutoff && lastSeen >= startedAt) return "online";
        return hasCoverage && lastSeen.HasValue ? "offline" : "unknown";
    }

    public Task<ActivePulse?> ForAssetAsync(AssetData db, Guid assetId, CancellationToken cancellation) => (
        from installation in db.Installations
        join pulse in db.Pulses on installation.Id equals pulse.InstallationId into pulses
        from pulse in pulses.DefaultIfEmpty()
        where installation.RevokedAt == null && installation.AssetId == assetId
        select new ActivePulse(installation.Id, installation.Version, pulse == null ? null : pulse.LastSeenAt))
        .SingleOrDefaultAsync(cancellation);
}
internal sealed record ActivePulse(Guid Id, string Version, DateTimeOffset? LastSeenAt);
