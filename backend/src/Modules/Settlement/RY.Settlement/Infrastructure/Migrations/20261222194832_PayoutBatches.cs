using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Settlement.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class PayoutBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "historical_account_id",
                schema: "settlement",
                table: "payables",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "payout_batches",
                schema: "settlement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maker_id = table.Column<Guid>(type: "uuid", nullable: false),
                    approver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bank_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bank_account_version = table.Column<long>(type: "bigint", nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    simulation = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payout_batches", x => x.id);
                    table.CheckConstraint("payout_valid", "amount_rial > 0 AND (approver_id IS NULL OR approver_id <> maker_id) AND (status <> 'Completed' OR journal_id IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "payout_items",
                schema: "settlement",
                columns: table => new
                {
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payout_items", x => new { x.batch_id, x.order_id });
                    table.CheckConstraint("payout_item_positive", "amount_rial > 0");
                    table.ForeignKey(
                        name: "FK_payout_items_payables_order_id",
                        column: x => x.order_id,
                        principalSchema: "settlement",
                        principalTable: "payables",
                        principalColumn: "order_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payout_items_payout_batches_batch_id",
                        column: x => x.batch_id,
                        principalSchema: "settlement",
                        principalTable: "payout_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_payout_batches_intent_id",
                schema: "settlement",
                table: "payout_batches",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payout_batches_journal_id",
                schema: "settlement",
                table: "payout_batches",
                column: "journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payout_batches_merchant_id_key",
                schema: "settlement",
                table: "payout_batches",
                columns: new[] { "merchant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payout_batches_status_created_at_utc",
                schema: "settlement",
                table: "payout_batches",
                columns: new[] { "status", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_payout_items_order_id",
                schema: "settlement",
                table: "payout_items",
                column: "order_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payout_items",
                schema: "settlement");

            migrationBuilder.DropTable(
                name: "payout_batches",
                schema: "settlement");

            migrationBuilder.DropColumn(
                name: "historical_account_id",
                schema: "settlement",
                table: "payables");
        }
    }
}
