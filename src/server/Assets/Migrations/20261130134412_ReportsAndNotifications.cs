using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentinela.Server.Assets.Migrations
{
    /// <inheritdoc />
    public partial class ReportsAndNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reports");

            migrationBuilder.CreateTable(
                name: "schedule",
                schema: "reports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Day = table.Column<int>(type: "integer", nullable: false),
                    Time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Primary = table.Column<string>(type: "text", nullable: true),
                    Additional = table.Column<string[]>(type: "text[]", nullable: false),
                    Template = table.Column<string>(type: "text", nullable: false),
                    Sections = table.Column<string[]>(type: "text[]", nullable: false),
                    Formats = table.Column<string[]>(type: "text[]", nullable: false),
                    NextMonth = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "snapshots",
                schema: "reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Start = table.Column<DateOnly>(type: "date", nullable: false),
                    End = table.Column<DateOnly>(type: "date", nullable: false),
                    ScheduledMonth = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Template = table.Column<string>(type: "text", nullable: false),
                    Sections = table.Column<string[]>(type: "text[]", nullable: false),
                    Formats = table.Column<string[]>(type: "text[]", nullable: false),
                    Document = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_snapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "deliveries",
                schema: "reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Recipient = table.Column<string>(type: "text", nullable: false),
                    NormalizedRecipient = table.Column<string>(type: "text", nullable: false),
                    Primary = table.Column<bool>(type: "boolean", nullable: false),
                    Automatic = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    RequestNote = table.Column<string>(type: "text", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastResultAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActiveAttemptId = table.Column<Guid>(type: "uuid", nullable: true),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_deliveries_snapshots_ReportId",
                        column: x => x.ReportId,
                        principalSchema: "reports",
                        principalTable: "snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "files",
                schema: "reports",
                columns: table => new
                {
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Format = table.Column<string>(type: "text", nullable: false),
                    Bytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_files", x => new { x.ReportId, x.Format });
                    table.ForeignKey(
                        name: "FK_files_snapshots_ReportId",
                        column: x => x.ReportId,
                        principalSchema: "reports",
                        principalTable: "snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attempts",
                schema: "reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeliveryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeliveredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    State = table.Column<string>(type: "text", nullable: false),
                    RequestNote = table.Column<string>(type: "text", nullable: false),
                    ProviderMessageId = table.Column<string>(type: "text", nullable: true),
                    Detail = table.Column<string>(type: "text", nullable: true),
                    DeliveryEvidence = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_attempts_deliveries_DeliveryId",
                        column: x => x.DeliveryId,
                        principalSchema: "reports",
                        principalTable: "deliveries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_attempts_DeliveryId_Number",
                schema: "reports",
                table: "attempts",
                columns: new[] { "DeliveryId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_ReportId_NormalizedRecipient",
                schema: "reports",
                table: "deliveries",
                columns: new[] { "ReportId", "NormalizedRecipient" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_State_RequestedAt",
                schema: "reports",
                table: "deliveries",
                columns: new[] { "State", "RequestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_snapshots_CreatedAt",
                schema: "reports",
                table: "snapshots",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_snapshots_ScheduledMonth",
                schema: "reports",
                table: "snapshots",
                column: "ScheduledMonth",
                unique: true,
                filter: "\"ScheduledMonth\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attempts",
                schema: "reports");

            migrationBuilder.DropTable(
                name: "files",
                schema: "reports");

            migrationBuilder.DropTable(
                name: "schedule",
                schema: "reports");

            migrationBuilder.DropTable(
                name: "deliveries",
                schema: "reports");

            migrationBuilder.DropTable(
                name: "snapshots",
                schema: "reports");
        }
    }
}
