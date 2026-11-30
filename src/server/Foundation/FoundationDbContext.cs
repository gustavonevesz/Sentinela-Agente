using Microsoft.EntityFrameworkCore;

namespace Sentinela.Server.Foundation;

internal sealed class FoundationDbContext(DbContextOptions<FoundationDbContext> options) : DbContext(options)
{
    public DbSet<SchemaRevision> SchemaRevisions => Set<SchemaRevision>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchemaRevision>(entity =>
        {
            entity.ToTable("schema_revision", "foundation");
            entity.HasKey(revision => revision.Version);
            entity.Property(revision => revision.Version).HasColumnName("version").ValueGeneratedNever();
        });
    }
}

internal sealed class SchemaRevision
{
    public int Version { get; init; }
}
