using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Agents;

internal static class AgentData
{
    public static void Map(ModelBuilder model)
    {
        model.Entity<EnrollmentGrant>(entity =>
        {
            entity.ToTable("enrollments", "agent");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.TokenHash).HasMaxLength(64);
            entity.HasIndex(item => item.TokenHash).IsUnique();
            entity.HasIndex(item => item.AssetId);
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AgentInstallation>(entity =>
        {
            entity.ToTable("installations", "agent");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.SecretHash).HasMaxLength(64);
            entity.Property(item => item.Version).HasMaxLength(32);
            entity.Property(item => item.Serial).HasMaxLength(150);
            entity.HasIndex(item => item.AssetId).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PulseState>(entity =>
        {
            entity.ToTable("installation_state", "pulse", table =>
                table.HasCheckConstraint("CK_pulse_sequence", "\"Sequence\" > 0"));
            entity.HasKey(item => item.InstallationId);
            entity.HasOne<AgentInstallation>().WithOne().HasForeignKey<PulseState>(item => item.InstallationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.LastSeenAt);
        });
    }
}

internal sealed class EnrollmentGrant
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public Guid SectorId { get; init; }
    public Guid ActorId { get; init; }
    public required string TokenHash { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? CancelledAt { get; set; }
    public Guid? InstallationId { get; set; }
    public bool ReplaceExisting { get; init; }
    public bool AllowHardwareMismatch { get; init; }
}

internal sealed class AgentInstallation
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public required string SecretHash { get; init; }
    public required string Version { get; set; }
    public string? Serial { get; init; }
    public Guid? HardwareUuid { get; init; }
    public DateTimeOffset EnrolledAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

internal sealed class PulseState
{
    public Guid InstallationId { get; init; }
    public long Sequence { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? LastInventoryAt { get; set; }
    public bool RequestInventory { get; set; }
}
