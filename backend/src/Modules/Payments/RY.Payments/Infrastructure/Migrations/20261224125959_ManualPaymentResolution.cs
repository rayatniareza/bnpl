using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class ManualPaymentResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_provider_attempts",
                schema: "payments",
                table: "provider_attempts");

            migrationBuilder.AddColumn<int>(
                name: "sequence_number",
                schema: "payments",
                table: "provider_attempts",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddPrimaryKey(
                name: "PK_provider_attempts",
                schema: "payments",
                table: "provider_attempts",
                columns: new[] { "intent_id", "sequence_number" });

            migrationBuilder.CreateTable(
                name: "resolutions",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    outcome = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    requested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resolutions", x => x.id);
                    table.ForeignKey(
                        name: "FK_resolutions_intents_intent_id",
                        column: x => x.intent_id,
                        principalSchema: "payments",
                        principalTable: "intents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_resolutions_intent_id",
                schema: "payments",
                table: "resolutions",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_resolutions_status_requested_at_utc",
                schema: "payments",
                table: "resolutions",
                columns: new[] { "status", "requested_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "resolutions",
                schema: "payments");

            migrationBuilder.DropPrimaryKey(
                name: "PK_provider_attempts",
                schema: "payments",
                table: "provider_attempts");

            migrationBuilder.DropColumn(
                name: "sequence_number",
                schema: "payments",
                table: "provider_attempts");

            migrationBuilder.AddPrimaryKey(
                name: "PK_provider_attempts",
                schema: "payments",
                table: "provider_attempts",
                column: "intent_id");
        }
    }
}
