using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Agents;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Operations;

internal static class OperationSchema
{
    public static void Map(ModelBuilder model)
    {
        model.Entity<DeviceOperation>(entity =>
        {
            entity.ToTable("requests", "operations");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.NetworkJson).HasColumnType("jsonb");
            entity.HasIndex(item => item.AssetId).IsUnique().HasFilter("\"FinishedAt\" IS NULL");
            entity.HasIndex(item => new { item.InstallationId, item.State });
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AgentInstallation>().WithMany().HasForeignKey(item => item.InstallationId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<DeviceOperationReceipt>(entity =>
        {
            entity.ToTable("receipts", "operations");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Evidence).HasColumnType("jsonb");
            entity.HasIndex(item => new { item.OperationId, item.At });
            entity.HasOne<DeviceOperation>().WithMany().HasForeignKey(item => item.OperationId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
internal sealed class DeviceOperation
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public Guid InstallationId { get; init; }
    public Guid RequestedBy { get; init; }
    public required string Code { get; init; }
    public required string Kind { get; init; }
    public required string Source { get; init; }
    public required string Reason { get; init; }
    public required string State { get; set; }
    public bool Simulate { get; init; }
    public string? Hostname { get; init; }
    public string? NetworkJson { get; init; }
    public Guid? ReservationId { get; init; }
    public Guid? AttemptId { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? VerifyBy { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}
internal sealed class DeviceOperationReceipt
{
    public Guid Id { get; init; }
    public Guid OperationId { get; init; }
    public required string State { get; init; }
    public required string Evidence { get; init; }
    public DateTimeOffset At { get; init; }
}
