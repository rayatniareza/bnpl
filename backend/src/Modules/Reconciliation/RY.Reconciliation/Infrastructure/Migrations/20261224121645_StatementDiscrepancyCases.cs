using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Reconciliation.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class StatementDiscrepancyCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "statement_cases",
                schema: "reconciliation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    statement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_number = table.Column<int>(type: "integer", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    investigator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    investigation_reason = table.Column<string>(type: "text", nullable: false),
                    investigation_note = table.Column<string>(type: "text", nullable: true),
                    investigated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution_code = table.Column<string>(type: "text", nullable: true),
                    resolution_note = table.Column<string>(type: "text", nullable: true),
                    resolved_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_statement_cases", x => x.id);
                    table.ForeignKey(
                        name: "FK_statement_cases_statements_statement_id",
                        column: x => x.statement_id,
                        principalSchema: "reconciliation",
                        principalTable: "statements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "statement_case_actions",
                schema: "reconciliation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason_code = table.Column<string>(type: "text", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_statement_case_actions", x => x.id);
                    table.ForeignKey(
                        name: "FK_statement_case_actions_statement_cases_case_id",
                        column: x => x.case_id,
                        principalSchema: "reconciliation",
                        principalTable: "statement_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_statement_case_actions_case_id_at_utc",
                schema: "reconciliation",
                table: "statement_case_actions",
                columns: new[] { "case_id", "at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_statement_cases_statement_id_row_number",
                schema: "reconciliation",
                table: "statement_cases",
                columns: new[] { "statement_id", "row_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_statement_cases_status_investigated_at_utc",
                schema: "reconciliation",
                table: "statement_cases",
                columns: new[] { "status", "investigated_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "statement_case_actions",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "statement_cases",
                schema: "reconciliation");
        }
    }
}
