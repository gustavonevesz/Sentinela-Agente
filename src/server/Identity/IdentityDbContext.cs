using Microsoft.EntityFrameworkCore;

namespace Sentinela.Server.Identity;

internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<IdentitySession> Sessions => Set<IdentitySession>();
    public DbSet<IdentityChallenge> Challenges => Set<IdentityChallenge>();
    public DbSet<IdentityAudit> Audit => Set<IdentityAudit>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("identity");

        model.Entity<Account>(entity =>
        {
            entity.ToTable("accounts", table =>
                table.HasCheckConstraint("CK_accounts_role", "\"Role\" IN ('administrator', 'member')"));
            entity.HasKey(account => account.Id);
            entity.Property(account => account.Id).ValueGeneratedNever();
            entity.HasIndex(account => account.NormalizedLogin).IsUnique();
            entity.HasIndex(account => account.NormalizedEmail).IsUnique();
            entity.Property(account => account.Login).HasMaxLength(64);
            entity.Property(account => account.NormalizedLogin).HasMaxLength(64);
            entity.Property(account => account.Name).HasMaxLength(150);
            entity.Property(account => account.Email).HasMaxLength(254);
            entity.Property(account => account.NormalizedEmail).HasMaxLength(254);
            entity.Property(account => account.Phone).HasMaxLength(16);
            entity.Property(account => account.Role).HasMaxLength(24);
        });

        model.Entity<IdentitySession>(entity =>
        {
            entity.ToTable("sessions");
            entity.Property(session => session.Id).ValueGeneratedNever();
            entity.Property(session => session.TokenHash).HasMaxLength(64);
            entity.HasIndex(session => session.TokenHash).IsUnique();
            entity.HasIndex(session => new { session.AccountId, session.ExpiresAt });
            entity.HasOne<Account>().WithMany().HasForeignKey(session => session.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<IdentityChallenge>(entity =>
        {
            entity.ToTable("challenges");
            entity.Property(challenge => challenge.Id).ValueGeneratedNever();
            entity.Property(challenge => challenge.TokenHash).HasMaxLength(64);
            entity.Property(challenge => challenge.Kind).HasMaxLength(24);
            entity.Property(challenge => challenge.Destination).HasMaxLength(254);
            entity.HasIndex(challenge => challenge.TokenHash).IsUnique();
            entity.HasIndex(challenge => new { challenge.AccountId, challenge.Kind });
            entity.HasOne<Account>().WithMany().HasForeignKey(challenge => challenge.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<IdentityAudit>(entity =>
        {
            entity.ToTable("events", "audit");
            entity.Property(audit => audit.Id).ValueGeneratedNever();
            entity.Property(audit => audit.Action).HasMaxLength(64);
            entity.Property(audit => audit.CorrelationId).HasMaxLength(128);
            entity.Property(audit => audit.PreviousRole).HasMaxLength(24);
            entity.Property(audit => audit.NewRole).HasMaxLength(24);
            entity.HasOne<Account>().WithMany().HasForeignKey(audit => audit.ActorId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Account>().WithMany().HasForeignKey(audit => audit.SubjectId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class Account
{
    public Guid Id { get; init; }
    public required string Login { get; init; }
    public required string NormalizedLogin { get; init; }
    public required string Name { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public string? Phone { get; set; }
    public DateTimeOffset? EmailVerifiedAt { get; set; }
    public required string PasswordHash { get; set; }
    public required string Role { get; set; }
    public bool Active { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? LastSignedInAt { get; set; }
}

internal sealed class IdentitySession
{
    public Guid Id { get; init; }
    public Guid AccountId { get; init; }
    public required string TokenHash { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

internal sealed class IdentityChallenge
{
    public Guid Id { get; init; }
    public Guid AccountId { get; init; }
    public required string Kind { get; init; }
    public required string Destination { get; init; }
    public required string TokenHash { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? ConsumedAt { get; set; }
}

internal sealed class IdentityAudit
{
    public Guid Id { get; init; }
    public Guid? ActorId { get; init; }
    public Guid? SubjectId { get; init; }
    public required string Action { get; init; }
    public required string CorrelationId { get; init; }
    public bool Succeeded { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public string? PreviousRole { get; init; }
    public string? NewRole { get; init; }
    public bool? PreviousActive { get; init; }
    public bool? NewActive { get; init; }
}
