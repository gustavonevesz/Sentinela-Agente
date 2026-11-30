using System.Net;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Ipam;

internal static class IpamSchema
{
    public static void Map(ModelBuilder model)
    {
        model.Entity<NetworkContext>(entity =>
        {
            entity.ToTable("contexts", "ipam");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => item.Key).IsUnique();
        });
        model.Entity<NetworkRange>(entity =>
        {
            entity.ToTable("ranges", "ipam");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasOne<NetworkContext>().WithMany().HasForeignKey(item => item.ContextId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.ContextId);
        });
        model.Entity<InterfaceBinding>(entity =>
        {
            entity.ToTable("interface_bindings", "ipam");
            entity.HasKey(item => new { item.AssetId, item.InterfaceKey });
            entity.HasOne<NetworkContext>().WithMany().HasForeignKey(item => item.ContextId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AddressEvidence>(entity =>
        {
            entity.ToTable("address_evidence", "ipam");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.NumericAddress).HasComputedColumnSql("\"Address\"::inet", stored: true);
            entity.HasIndex(item => new { item.ContextId, item.Address, item.SourceKey }).IsUnique().HasFilter("\"EndedAt\" IS NULL");
            entity.HasIndex(item => new { item.ContextId, item.NumericAddress });
            entity.HasIndex(item => new { item.AssetId, item.Origin });
            entity.HasOne<NetworkContext>().WithMany().HasForeignKey(item => item.ContextId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AddressReservation>(entity =>
        {
            entity.ToTable("reservations", "ipam");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.ContextId, item.Address }).IsUnique().HasFilter("\"ReleasedAt\" IS NULL");
            entity.HasOne<NetworkContext>().WithMany().HasForeignKey(item => item.ContextId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IpIncident>(entity =>
        {
            entity.ToTable("ip_conflicts", "alerts");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.ContextId, item.Address }).IsUnique().HasFilter("\"ResolvedAt\" IS NULL");
            entity.HasIndex(item => new { item.Status, item.OpenedAt });
            entity.HasOne<NetworkContext>().WithMany().HasForeignKey(item => item.ContextId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IpIncidentEvent>(entity =>
        {
            entity.ToTable("ip_conflict_events", "alerts");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.IncidentId, item.At });
            entity.HasOne<IpIncident>().WithMany().HasForeignKey(item => item.IncidentId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IpDismissal>(entity =>
        {
            entity.ToTable("ip_dismissals", "alerts");
            entity.HasKey(item => new { item.IncidentId, item.UserId });
            entity.HasOne<IpIncident>().WithMany().HasForeignKey(item => item.IncidentId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class NetworkContext
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Key { get; init; }
}

internal sealed class NetworkRange
{
    public Guid Id { get; init; }
    public Guid ContextId { get; init; }
    public required string Cidr { get; init; }
    public required string First { get; init; }
    public required string Last { get; init; }
    public required string Category { get; init; }
}

internal sealed class InterfaceBinding
{
    public Guid AssetId { get; init; }
    public required string InterfaceKey { get; init; }
    public Guid ContextId { get; set; }
}

internal sealed class AddressEvidence
{
    public Guid Id { get; init; }
    public Guid ContextId { get; init; }
    public required string Address { get; init; }
    public IPAddress NumericAddress { get; private set; } = null!;
    public required string SourceKey { get; init; }
    public required string Origin { get; init; }
    public required string Kind { get; init; }
    public required string Detail { get; init; }
    public Guid? AssetId { get; init; }
    public DateTimeOffset SeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
}

internal sealed class AddressReservation
{
    public Guid Id { get; init; }
    public Guid ContextId { get; init; }
    public Guid? AssetId { get; init; }
    public required string Address { get; init; }
    public required string Reason { get; init; }
    public Guid ActorId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReleasedAt { get; set; }
}

internal sealed class IpIncident
{
    public Guid Id { get; init; }
    public Guid ContextId { get; init; }
    public required string Address { get; init; }
    public required string Status { get; set; }
    public required Guid[] Participants { get; set; }
    public DateTimeOffset OpenedAt { get; init; }
    public DateTimeOffset LastEvidenceAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

internal sealed class IpIncidentEvent
{
    public Guid Id { get; init; }
    public Guid IncidentId { get; init; }
    public Guid? ActorId { get; init; }
    public required string Status { get; init; }
    public required string Note { get; init; }
    public DateTimeOffset At { get; init; }
}

internal sealed class IpDismissal
{
    public Guid IncidentId { get; init; }
    public Guid UserId { get; init; }
    public DateTimeOffset At { get; init; }
}
