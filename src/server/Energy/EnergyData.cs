using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Energy;

internal static class EnergySchema
{
    public static void Map(ModelBuilder model)
    {
        model.Entity<EnergyCategory>(entity =>
        {
            entity.ToTable("categories", "energy", table => table.HasCheckConstraint("CK_energy_watts", "\"Watts\" > 0 AND \"Watts\" <= 10000"));
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Watts).HasPrecision(9, 2);
            entity.HasIndex(item => item.Key).IsUnique();
        });
        model.Entity<EnergyProfile>(entity =>
        {
            entity.ToTable("profiles", "energy");
            entity.HasKey(item => item.AssetId);
            entity.HasOne<Asset>().WithOne().HasForeignKey<EnergyProfile>(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EnergyCategory>().WithMany().HasForeignKey(item => item.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EnergyPolicy>(entity =>
        {
            entity.ToTable("policies", "energy");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Tariff).HasPrecision(9, 4);
            entity.HasIndex(item => new { item.Scope, item.Target }).IsUnique();
        });
        model.Entity<CalendarDay>(entity =>
        {
            entity.ToTable("days", "calendar");
            entity.HasKey(item => new { item.Date, item.ScopeKey });
            entity.HasOne<Sector>().WithMany().HasForeignKey(item => item.SectorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EnergyException>(entity =>
        {
            entity.ToTable("exceptions", "energy");
            entity.HasKey(item => new { item.AssetId, item.Date });
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EnergyRun>(entity =>
        {
            entity.ToTable("runs", "energy");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.Date, item.CreatedAt });
        });
        model.Entity<EnergyDecision>(entity =>
        {
            entity.ToTable("decisions", "energy");
            entity.HasKey(item => new { item.RunId, item.AssetId });
            entity.HasIndex(item => new { item.RunId, item.Code });
            entity.Property(item => item.Watts).HasPrecision(9, 2);
            entity.Property(item => item.Tariff).HasPrecision(9, 4);
            entity.Property(item => item.EnergyKwh).HasPrecision(19, 8);
            entity.Property(item => item.Savings).HasPrecision(19, 8);
            entity.HasOne<EnergyRun>().WithMany().HasForeignKey(item => item.RunId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class EnergyCategory
{
    public Guid Id { get; init; }
    public required string Name { get; set; }
    public required string Key { get; set; }
    public decimal Watts { get; set; }
    public Guid Version { get; set; }
}

internal sealed class EnergyProfile
{
    public Guid AssetId { get; init; }
    public required string Classification { get; set; }
    public Guid? CategoryId { get; set; }
    public required string Baseline { get; set; }
    public required string Note { get; set; }
    public Guid Version { get; set; }
}

internal sealed class EnergyPolicy
{
    public Guid Id { get; init; }
    public required string Scope { get; init; }
    public Guid Target { get; init; }
    public required string Mode { get; set; }
    public bool Enabled { get; set; }
    public TimeOnly Cutoff { get; set; }
    public int Days { get; set; }
    public int NoticeMinutes { get; set; }
    public int BaselineMinutes { get; set; }
    public decimal Tariff { get; set; }
    public Guid Version { get; set; }
}

internal sealed class CalendarDay
{
    public DateOnly Date { get; init; }
    public Guid ScopeKey { get; init; }
    public Guid? SectorId { get; init; }
    public bool Closed { get; set; }
    public required string Reason { get; set; }
    public Guid Version { get; set; }
}

internal sealed class EnergyException
{
    public Guid AssetId { get; init; }
    public DateOnly Date { get; init; }
    public required string Kind { get; set; }
    public int? DelayMinutes { get; set; }
    public required string Reason { get; set; }
    public Guid Version { get; set; }
}

internal sealed class EnergyRun
{
    public Guid Id { get; init; }
    public DateOnly Date { get; init; }
    public required string Mode { get; init; }
    public bool AssumeRunningAndClear { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid ActorId { get; init; }
}

internal sealed class EnergyDecision
{
    public Guid RunId { get; init; }
    public Guid AssetId { get; init; }
    public required string Code { get; init; }
    public required string Sector { get; init; }
    public required string Classification { get; init; }
    public required string Baseline { get; init; }
    public required string Status { get; init; }
    public required string Reason { get; init; }
    public Guid? PolicyId { get; init; }
    public Guid? PolicyVersion { get; init; }
    public string? Scope { get; init; }
    public DateTimeOffset? ScheduledAt { get; init; }
    public DateTimeOffset? NoticeAt { get; init; }
    public DateTimeOffset? DeferredUntil { get; init; }
    public DateTimeOffset? LastSeenAt { get; init; }
    public decimal? Watts { get; init; }
    public decimal? Tariff { get; init; }
    public int AvoidedMinutes { get; init; }
    public decimal EnergyKwh { get; init; }
    public decimal Savings { get; init; }
}
