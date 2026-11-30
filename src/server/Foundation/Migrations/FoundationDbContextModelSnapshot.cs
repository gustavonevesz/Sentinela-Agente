using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Sentinela.Server.Foundation.Migrations;

[DbContext(typeof(FoundationDbContext))]
internal sealed class FoundationDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => BuildInitialModel(modelBuilder);

    internal static void BuildInitialModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.0")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);
        modelBuilder.UseIdentityByDefaultColumns();

        modelBuilder.Entity("Sentinela.Server.Foundation.SchemaRevision", entity =>
        {
            entity.Property<int>("Version")
                .ValueGeneratedNever()
                .HasColumnType("integer")
                .HasColumnName("version");
            entity.HasKey("Version");
            entity.ToTable("schema_revision", "foundation");
        });
    }
}
