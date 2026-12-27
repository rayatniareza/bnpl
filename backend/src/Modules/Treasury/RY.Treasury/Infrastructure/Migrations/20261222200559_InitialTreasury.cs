using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Treasury.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialTreasury : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "treasury");

            migrationBuilder.CreateTable(
                name: "funding_sources",
                schema: "treasury",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    agreement_reference = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: false),
                    ceiling = table.Column<long>(type: "bigint", nullable: false),
                    annual_cost_basis_points = table.Column<int>(type: "integer", nullable: false),
                    received = table.Column<long>(type: "bigint", nullable: false),
                    repaid = table.Column<long>(type: "bigint", nullable: false),
                    allocated = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_funding_sources", x => x.id);
                    table.CheckConstraint("funding_capacity", "ceiling > 0 AND received BETWEEN 0 AND ceiling AND repaid BETWEEN 0 AND received AND allocated BETWEEN 0 AND received-repaid AND effective_to>effective_from");
                });

            migrationBuilder.CreateTable(
                name: "allocations",
                schema: "treasury",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocations", x => new { x.order_id, x.source_id });
                    table.CheckConstraint("positive_allocation", "amount > 0");
                    table.ForeignKey(
                        name: "FK_allocations_funding_sources_source_id",
                        column: x => x.source_id,
                        principalSchema: "treasury",
                        principalTable: "funding_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "funding_transfers",
                schema: "treasury",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maker_id = table.Column<Guid>(type: "uuid", nullable: false),
                    approver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    key = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    repayment = table.Column<bool>(type: "boolean", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_funding_transfers", x => x.id);
                    table.CheckConstraint("funding_approval", "amount > 0 AND (approver_id IS NULL OR approver_id <> maker_id) AND (status <> 'Completed' OR journal_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_funding_transfers_funding_sources_source_id",
                        column: x => x.source_id,
                        principalSchema: "treasury",
                        principalTable: "funding_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocations_source_id",
                schema: "treasury",
                table: "allocations",
                column: "source_id");

            migrationBuilder.CreateIndex(
                name: "IX_funding_sources_code",
                schema: "treasury",
                table: "funding_sources",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_funding_transfers_intent_id",
                schema: "treasury",
                table: "funding_transfers",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_funding_transfers_journal_id",
                schema: "treasury",
                table: "funding_transfers",
                column: "journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_funding_transfers_source_id",
                schema: "treasury",
                table: "funding_transfers",
                column: "source_id",
                unique: true,
                filter: "status IN ('PendingApproval','Approved','Processing')");

            migrationBuilder.CreateIndex(
                name: "IX_funding_transfers_source_id_key",
                schema: "treasury",
                table: "funding_transfers",
                columns: new[] { "source_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_funding_transfers_status_created_at_utc",
                schema: "treasury",
                table: "funding_transfers",
                columns: new[] { "status", "created_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "allocations",
                schema: "treasury");

            migrationBuilder.DropTable(
                name: "funding_transfers",
                schema: "treasury");

            migrationBuilder.DropTable(
                name: "funding_sources",
                schema: "treasury");
        }
    }
}
