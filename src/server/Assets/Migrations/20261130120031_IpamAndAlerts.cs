using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentinela.Server.Assets.Migrations
{
    /// <inheritdoc />
    public partial class IpamAndAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ipam");

            migrationBuilder.EnsureSchema(
                name: "alerts");

            migrationBuilder.CreateTable(
                name: "contexts",
                schema: "ipam",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contexts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "address_evidence",
                schema: "ipam",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    NumericAddress = table.Column<IPAddress>(type: "inet", nullable: false, computedColumnSql: "\"Address\"::inet", stored: true),
                    SourceKey = table.Column<string>(type: "text", nullable: false),
                    Origin = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Detail = table.Column<string>(type: "text", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    SeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_address_evidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_address_evidence_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_address_evidence_contexts_ContextId",
                        column: x => x.ContextId,
                        principalSchema: "ipam",
                        principalTable: "contexts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interface_bindings",
                schema: "ipam",
                columns: table => new
                {
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    InterfaceKey = table.Column<string>(type: "text", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_interface_bindings", x => new { x.AssetId, x.InterfaceKey });
                    table.ForeignKey(
                        name: "FK_interface_bindings_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_interface_bindings_contexts_ContextId",
                        column: x => x.ContextId,
                        principalSchema: "ipam",
                        principalTable: "contexts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ip_conflicts",
                schema: "alerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Participants = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastEvidenceAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ip_conflicts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ip_conflicts_contexts_ContextId",
                        column: x => x.ContextId,
                        principalSchema: "ipam",
                        principalTable: "contexts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ranges",
                schema: "ipam",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cidr = table.Column<string>(type: "text", nullable: false),
                    First = table.Column<string>(type: "text", nullable: false),
                    Last = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ranges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ranges_contexts_ContextId",
                        column: x => x.ContextId,
                        principalSchema: "ipam",
                        principalTable: "contexts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reservations",
                schema: "ipam",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    Address = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_reservations_assets_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "assets",
                        principalTable: "assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reservations_contexts_ContextId",
                        column: x => x.ContextId,
                        principalSchema: "ipam",
                        principalTable: "contexts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ip_conflict_events",
                schema: "alerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ip_conflict_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ip_conflict_events_ip_conflicts_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "alerts",
                        principalTable: "ip_conflicts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ip_dismissals",
                schema: "alerts",
                columns: table => new
                {
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ip_dismissals", x => new { x.IncidentId, x.UserId });
                    table.ForeignKey(
                        name: "FK_ip_dismissals_ip_conflicts_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "alerts",
                        principalTable: "ip_conflicts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_address_evidence_AssetId_Origin",
                schema: "ipam",
                table: "address_evidence",
                columns: new[] { "AssetId", "Origin" });

            migrationBuilder.CreateIndex(
                name: "IX_address_evidence_ContextId_Address_SourceKey",
                schema: "ipam",
                table: "address_evidence",
                columns: new[] { "ContextId", "Address", "SourceKey" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_address_evidence_ContextId_NumericAddress",
                schema: "ipam",
                table: "address_evidence",
                columns: new[] { "ContextId", "NumericAddress" });

            migrationBuilder.CreateIndex(
                name: "IX_contexts_Key",
                schema: "ipam",
                table: "contexts",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_interface_bindings_ContextId",
                schema: "ipam",
                table: "interface_bindings",
                column: "ContextId");

            migrationBuilder.CreateIndex(
                name: "IX_ip_conflict_events_IncidentId_At",
                schema: "alerts",
                table: "ip_conflict_events",
                columns: new[] { "IncidentId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_ip_conflicts_ContextId_Address",
                schema: "alerts",
                table: "ip_conflicts",
                columns: new[] { "ContextId", "Address" },
                unique: true,
                filter: "\"ResolvedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ip_conflicts_Status_OpenedAt",
                schema: "alerts",
                table: "ip_conflicts",
                columns: new[] { "Status", "OpenedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ranges_ContextId",
                schema: "ipam",
                table: "ranges",
                column: "ContextId");

            migrationBuilder.CreateIndex(
                name: "IX_reservations_AssetId",
                schema: "ipam",
                table: "reservations",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_reservations_ContextId_Address",
                schema: "ipam",
                table: "reservations",
                columns: new[] { "ContextId", "Address" },
                unique: true,
                filter: "\"ReleasedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "address_evidence",
                schema: "ipam");

            migrationBuilder.DropTable(
                name: "interface_bindings",
                schema: "ipam");

            migrationBuilder.DropTable(
                name: "ip_conflict_events",
                schema: "alerts");

            migrationBuilder.DropTable(
                name: "ip_dismissals",
                schema: "alerts");

            migrationBuilder.DropTable(
                name: "ranges",
                schema: "ipam");

            migrationBuilder.DropTable(
                name: "reservations",
                schema: "ipam");

            migrationBuilder.DropTable(
                name: "ip_conflicts",
                schema: "alerts");

            migrationBuilder.DropTable(
                name: "contexts",
                schema: "ipam");
        }
    }
}
