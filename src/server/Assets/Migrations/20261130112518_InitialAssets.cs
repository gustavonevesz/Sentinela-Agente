using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentinela.Server.Assets.Migrations
{
    /// <inheritdoc />
    public partial class InitialAssets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inventory");

            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.EnsureSchema(
                name: "assets");

            migrationBuilder.CreateTable(
                name: "asset_events",
                schema: "audit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Before = table.Column<string>(type: "text", nullable: true),
                    After = table.Column<string>(type: "text", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CorrelationId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sectors",
                schema: "assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    NormalizedName = table.Column<string>(type: "text", nullable: false),
                    Floor = table.Column<string>(type: "text", nullable: false),
                    NormalizedFloor = table.Column<string>(type: "text", nullable: false),
                    Color = table.Column<string>(type: "text", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sectors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "addresses",
                schema: "inventory",
                columns: table => new
                {
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Address = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_addresses", x => new { x.ObservationId, x.Address });
                });

            migrationBuilder.CreateTable(
                name: "assets",
                schema: "assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    SuccessorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrentObservationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assets", x => x.Id);
                    table.CheckConstraint("CK_asset_code", "\"Code\" ~ '^PC[0-9]{6}$' AND length(\"Code\") = 8");
                    table.CheckConstraint("CK_asset_replacement", "(\"State\" = 'replaced') = (\"SuccessorId\" IS NOT NULL) AND (\"SuccessorId\" IS NULL OR \"SuccessorId\" <> \"Id\")");
                    table.CheckConstraint("CK_asset_state", "\"State\" IN ('active','maintenance','awaiting-format','awaiting-reactivation','stock','replaced','discarded')");
                    table.ForeignKey(
                        name: "FK_assets_assets_SuccessorId",
                        column: x => x.SuccessorId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "history",
                schema: "assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Before = table.Column<string>(type: "text", nullable: true),
                    After = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_history_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "observations",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hostname = table.Column<string>(type: "text", nullable: false),
                    PrimaryAddress = table.Column<IPAddress>(type: "inet", nullable: true),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_observations", x => x.Id);
                    table.UniqueConstraint("AK_observations_AssetId_Id", x => new { x.AssetId, x.Id });
                    table.ForeignKey(
                        name: "FK_observations_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sector_assignments",
                schema: "assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    SectorId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sector_assignments", x => x.Id);
                    table.CheckConstraint("CK_sector_interval", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\"");
                    table.ForeignKey(
                        name: "FK_sector_assignments_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sector_assignments_sectors_SectorId",
                        column: x => x.SectorId,
                        principalSchema: "assets",
                        principalTable: "sectors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_addresses_Address",
                schema: "inventory",
                table: "addresses",
                column: "Address");

            migrationBuilder.CreateIndex(
                name: "IX_assets_Code",
                schema: "assets",
                table: "assets",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assets_Id_CurrentObservationId",
                schema: "assets",
                table: "assets",
                columns: new[] { "Id", "CurrentObservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_assets_SuccessorId",
                schema: "assets",
                table: "assets",
                column: "SuccessorId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_history_AssetId_OccurredAt",
                schema: "assets",
                table: "history",
                columns: new[] { "AssetId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_observations_AssetId_ObservedAt",
                schema: "inventory",
                table: "observations",
                columns: new[] { "AssetId", "ObservedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_sector_assignments_AssetId",
                schema: "assets",
                table: "sector_assignments",
                column: "AssetId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_sector_assignments_SectorId_EndedAt",
                schema: "assets",
                table: "sector_assignments",
                columns: new[] { "SectorId", "EndedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_sectors_NormalizedName_NormalizedFloor",
                schema: "assets",
                table: "sectors",
                columns: new[] { "NormalizedName", "NormalizedFloor" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_addresses_observations_ObservationId",
                schema: "inventory",
                table: "addresses",
                column: "ObservationId",
                principalSchema: "inventory",
                principalTable: "observations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_assets_observations_Id_CurrentObservationId",
                schema: "assets",
                table: "assets",
                columns: new[] { "Id", "CurrentObservationId" },
                principalSchema: "inventory",
                principalTable: "observations",
                principalColumns: new[] { "AssetId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_assets_observations_Id_CurrentObservationId",
                schema: "assets",
                table: "assets");

            migrationBuilder.DropTable(
                name: "addresses",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "asset_events",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "history",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "sector_assignments",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "sectors",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "observations",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "assets",
                schema: "assets");
        }
    }
}
