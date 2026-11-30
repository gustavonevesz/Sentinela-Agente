using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentinela.Server.Assets.Migrations
{
    /// <inheritdoc />
    public partial class AgentAndPulse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "agent");

            migrationBuilder.EnsureSchema(
                name: "pulse");

            migrationBuilder.AddColumn<Guid>(
                name: "InstallationId",
                schema: "inventory",
                table: "observations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "enrollments",
                schema: "agent",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    SectorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CancelledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    InstallationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReplaceExisting = table.Column<bool>(type: "boolean", nullable: false),
                    AllowHardwareMismatch = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_enrollments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_enrollments_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "installations",
                schema: "agent",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecretHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Serial = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    HardwareUuid = table.Column<Guid>(type: "uuid", nullable: true),
                    EnrolledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_installations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_installations_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "installation_state",
                schema: "pulse",
                columns: table => new
                {
                    InstallationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastInventoryAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RequestInventory = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_installation_state", x => x.InstallationId);
                    table.CheckConstraint("CK_pulse_sequence", "\"Sequence\" > 0");
                    table.ForeignKey(
                        name: "FK_installation_state_installations_InstallationId",
                        column: x => x.InstallationId,
                        principalSchema: "agent",
                        principalTable: "installations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_observations_InstallationId",
                schema: "inventory",
                table: "observations",
                column: "InstallationId");

            migrationBuilder.CreateIndex(
                name: "IX_enrollments_AssetId",
                schema: "agent",
                table: "enrollments",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_enrollments_TokenHash",
                schema: "agent",
                table: "enrollments",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_installation_state_LastSeenAt",
                schema: "pulse",
                table: "installation_state",
                column: "LastSeenAt");

            migrationBuilder.CreateIndex(
                name: "IX_installations_AssetId",
                schema: "agent",
                table: "installations",
                column: "AssetId",
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_observations_installations_InstallationId",
                schema: "inventory",
                table: "observations",
                column: "InstallationId",
                principalSchema: "agent",
                principalTable: "installations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_observations_installations_InstallationId",
                schema: "inventory",
                table: "observations");

            migrationBuilder.DropTable(
                name: "enrollments",
                schema: "agent");

            migrationBuilder.DropTable(
                name: "installation_state",
                schema: "pulse");

            migrationBuilder.DropTable(
                name: "installations",
                schema: "agent");

            migrationBuilder.DropIndex(
                name: "IX_observations_InstallationId",
                schema: "inventory",
                table: "observations");

            migrationBuilder.DropColumn(
                name: "InstallationId",
                schema: "inventory",
                table: "observations");
        }
    }
}
