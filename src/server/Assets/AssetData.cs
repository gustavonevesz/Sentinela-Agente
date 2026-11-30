using System.Net;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Agents;
using Sentinela.Server.Ipam;
using Sentinela.Server.Operations;
using Sentinela.Server.Energy;
using Sentinela.Server.Reports;

namespace Sentinela.Server.Assets;

internal sealed class AssetData(DbContextOptions<AssetData> options) : DbContext(options)
{
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<Sector> Sectors => Set<Sector>();
    public DbSet<SectorAssignment> Assignments => Set<SectorAssignment>();
    public DbSet<AssetEvent> History => Set<AssetEvent>();
    public DbSet<AssetAudit> Audit => Set<AssetAudit>();
    public DbSet<Observation> Observations => Set<Observation>();
    public DbSet<ObservedAddress> Addresses => Set<ObservedAddress>();
    public DbSet<EnrollmentGrant> Enrollments => Set<EnrollmentGrant>();
    public DbSet<AgentInstallation> Installations => Set<AgentInstallation>();
    public DbSet<PulseState> Pulses => Set<PulseState>();
    public DbSet<NetworkContext> NetworkContexts => Set<NetworkContext>();
    public DbSet<NetworkRange> NetworkRanges => Set<NetworkRange>();
    public DbSet<InterfaceBinding> InterfaceBindings => Set<InterfaceBinding>();
    public DbSet<AddressEvidence> AddressEvidence => Set<AddressEvidence>();
    public DbSet<AddressReservation> AddressReservations => Set<AddressReservation>();
    public DbSet<IpIncident> IpIncidents => Set<IpIncident>();
    public DbSet<IpIncidentEvent> IpIncidentEvents => Set<IpIncidentEvent>();
    public DbSet<IpDismissal> IpDismissals => Set<IpDismissal>();
    public DbSet<DeviceOperation> Operations => Set<DeviceOperation>();
    public DbSet<DeviceOperationReceipt> OperationReceipts => Set<DeviceOperationReceipt>();
    public DbSet<EnergyCategory> EnergyCategories => Set<EnergyCategory>();
    public DbSet<EnergyProfile> EnergyProfiles => Set<EnergyProfile>();
    public DbSet<EnergyPolicy> EnergyPolicies => Set<EnergyPolicy>();
    public DbSet<CalendarDay> CalendarDays => Set<CalendarDay>();
    public DbSet<EnergyException> EnergyExceptions => Set<EnergyException>();
    public DbSet<EnergyRun> EnergyRuns => Set<EnergyRun>();
    public DbSet<EnergyDecision> EnergyDecisions => Set<EnergyDecision>();
    public DbSet<ReportSchedule> ReportSchedules => Set<ReportSchedule>();
    public DbSet<ReportSnapshot> ReportSnapshots => Set<ReportSnapshot>();
    public DbSet<ReportDelivery> ReportDeliveries => Set<ReportDelivery>();
    public DbSet<ReportAttempt> ReportAttempts => Set<ReportAttempt>();
    public DbSet<ReportFile> ReportFiles => Set<ReportFile>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        AgentData.Map(model);
        IpamSchema.Map(model);
        OperationSchema.Map(model);
        EnergySchema.Map(model);
        ReportSchema.Map(model);
        model.Entity<Sector>(entity =>
        {
            entity.ToTable("sectors", "assets");
            entity.HasIndex(sector => new { sector.NormalizedName, sector.NormalizedFloor }).IsUnique();
        });
        model.Entity<Asset>(entity =>
        {
            entity.ToTable("assets", "assets", table =>
            {
                table.HasCheckConstraint("CK_asset_code", "\"Code\" ~ '^PC[0-9]{6}$' AND length(\"Code\") = 8");
                table.HasCheckConstraint("CK_asset_state", "\"State\" IN ('active','maintenance','awaiting-format','awaiting-reactivation','stock','replaced','discarded')");
                table.HasCheckConstraint("CK_asset_replacement", "(\"State\" = 'replaced') = (\"SuccessorId\" IS NOT NULL) AND (\"SuccessorId\" IS NULL OR \"SuccessorId\" <> \"Id\")");
            });
            entity.HasIndex(asset => asset.Code).IsUnique();
            entity.HasIndex(asset => asset.SuccessorId).IsUnique();
            entity.HasOne<Asset>().WithMany().HasForeignKey(asset => asset.SuccessorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SectorAssignment>(entity =>
        {
            entity.ToTable("sector_assignments", "assets", table =>
                table.HasCheckConstraint("CK_sector_interval", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\""));
            entity.HasIndex(link => link.AssetId).IsUnique().HasFilter("\"EndedAt\" IS NULL");
            entity.HasIndex(link => new { link.SectorId, link.EndedAt });
            entity.HasOne<Asset>().WithMany().HasForeignKey(link => link.AssetId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Sector>().WithMany().HasForeignKey(link => link.SectorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AssetEvent>(entity =>
        {
            entity.ToTable("history", "assets");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.AssetId, item.OccurredAt });
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AssetAudit>(entity =>
        {
            entity.ToTable("asset_events", "audit");
            entity.Property(item => item.Id).ValueGeneratedNever();
        });
        model.Entity<Observation>(entity =>
        {
            entity.ToTable("observations", "inventory");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Payload).HasColumnType("jsonb");
            entity.HasIndex(item => new { item.AssetId, item.ObservedAt });
            entity.HasAlternateKey(item => new { item.AssetId, item.Id });
            entity.HasOne<Asset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AgentInstallation>().WithMany().HasForeignKey(item => item.InstallationId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Asset>()
            .HasOne(asset => asset.Current).WithMany()
            .HasForeignKey(asset => new { asset.Id, asset.CurrentObservationId })
            .HasPrincipalKey(item => new { item.AssetId, item.Id })
            .OnDelete(DeleteBehavior.Restrict);
        model.Entity<ObservedAddress>(entity =>
        {
            entity.ToTable("addresses", "inventory");
            entity.HasKey(item => new { item.ObservationId, item.Address });
            entity.Property(item => item.Address).HasMaxLength(45);
            entity.HasIndex(item => item.Address);
            entity.HasOne<Observation>().WithMany().HasForeignKey(item => item.ObservationId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class Sector
{
    public Guid Id { get; init; }
    public required string Name { get; set; }
    public required string NormalizedName { get; set; }
    public required string Floor { get; set; }
    public required string NormalizedFloor { get; set; }
    public required string Color { get; set; }
    public bool Active { get; set; }
    public Guid Version { get; set; }
}

internal sealed class Asset
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public required string State { get; set; }
    public Guid? SuccessorId { get; set; }
    public Guid? CurrentObservationId { get; set; }
    public Observation? Current { get; set; }
    public Guid Version { get; set; }
}

internal sealed class SectorAssignment
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public Guid SectorId { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; set; }
}

internal sealed class AssetEvent
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public required string Action { get; init; }
    public string? Before { get; init; }
    public required string After { get; init; }
    public Guid ActorId { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
}

internal sealed class AssetAudit
{
    public Guid Id { get; init; }
    public Guid SubjectId { get; init; }
    public Guid ActorId { get; init; }
    public required string Action { get; init; }
    public string? Before { get; init; }
    public required string After { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public required string CorrelationId { get; init; }
}

internal sealed class Observation
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public required string Hostname { get; init; }
    public IPAddress? PrimaryAddress { get; init; }
    public required string Payload { get; init; }
    public DateTimeOffset ObservedAt { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
    public Guid ActorId { get; init; }
    public Guid? InstallationId { get; init; }
}

internal sealed class ObservedAddress
{
    public Guid ObservationId { get; init; }
    public required string Address { get; init; }
}
