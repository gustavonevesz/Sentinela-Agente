using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Sentinela.Server.Foundation.Migrations;

[DbContext(typeof(FoundationDbContext))]
[Migration("20261130000000_InitialFoundation")]
public sealed class InitialFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("foundation");
        migrationBuilder.CreateTable(
            name: "schema_revision",
            schema: "foundation",
            columns: table => new { version = table.Column<int>(nullable: false) },
            constraints: table => table.PrimaryKey("PK_schema_revision", row => row.version));
        migrationBuilder.InsertData(
            schema: "foundation", table: "schema_revision", column: "version", value: 1,
            columnType: "integer");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "schema_revision", schema: "foundation");

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        FoundationDbContextModelSnapshot.BuildInitialModel(modelBuilder);
}
