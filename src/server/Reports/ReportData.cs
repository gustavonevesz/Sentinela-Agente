using Microsoft.EntityFrameworkCore;

namespace Sentinela.Server.Reports;

internal static class ReportSchema
{
    public static void Map(ModelBuilder model)
    {
        model.Entity<ReportSchedule>(entity =>
        {
            entity.ToTable("schedule", "reports");
            entity.Property(item => item.Id).ValueGeneratedNever();
        });
        model.Entity<ReportSnapshot>(entity =>
        {
            entity.ToTable("snapshots", "reports");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Document).HasColumnType("jsonb");
            entity.HasIndex(item => item.ScheduledMonth).IsUnique().HasFilter("\"ScheduledMonth\" IS NOT NULL");
            entity.HasIndex(item => item.CreatedAt);
        });
        model.Entity<ReportDelivery>(entity =>
        {
            entity.ToTable("deliveries", "reports");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.ReportId, item.NormalizedRecipient }).IsUnique();
            entity.HasIndex(item => new { item.State, item.RequestedAt });
            entity.HasOne<ReportSnapshot>().WithMany().HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ReportFile>(entity =>
        {
            entity.ToTable("files", "reports");
            entity.HasKey(item => new { item.ReportId, item.Format });
            entity.HasOne<ReportSnapshot>().WithMany().HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ReportAttempt>(entity =>
        {
            entity.ToTable("attempts", "reports");
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.DeliveryId, item.Number }).IsUnique();
            entity.HasOne<ReportDelivery>().WithMany().HasForeignKey(item => item.DeliveryId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class ReportSchedule
{
    public int Id { get; init; }
    public bool Enabled { get; set; }
    public int Day { get; set; }
    public TimeOnly Time { get; set; }
    public string? Primary { get; set; }
    public required string[] Additional { get; set; }
    public required string Template { get; set; }
    public required string[] Sections { get; set; }
    public required string[] Formats { get; set; }
    public DateOnly? NextMonth { get; set; }
    public Guid Version { get; set; }
}

internal sealed class ReportSnapshot
{
    public Guid Id { get; init; }
    public DateOnly Start { get; init; }
    public DateOnly End { get; init; }
    public DateOnly? ScheduledMonth { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? RequestedBy { get; init; }
    public required string Template { get; init; }
    public required string[] Sections { get; init; }
    public required string[] Formats { get; init; }
    public required string Document { get; init; }
}

internal sealed class ReportDelivery
{
    public Guid Id { get; init; }
    public Guid ReportId { get; init; }
    public required string Recipient { get; init; }
    public required string NormalizedRecipient { get; init; }
    public bool Primary { get; init; }
    public bool Automatic { get; set; }
    public required string State { get; set; }
    public required string RequestNote { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? LastResultAt { get; set; }
    public Guid? ActiveAttemptId { get; set; }
    public int AttemptCount { get; set; }
}

internal sealed class ReportAttempt
{
    public Guid Id { get; init; }
    public Guid DeliveryId { get; init; }
    public int Number { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public required string State { get; set; }
    public required string RequestNote { get; init; }
    public string? ProviderMessageId { get; set; }
    public string? Detail { get; set; }
    public string? DeliveryEvidence { get; set; }
}

internal sealed class ReportFile
{
    public Guid ReportId { get; init; }
    public required string Format { get; init; }
    public required byte[] Bytes { get; init; }
}
