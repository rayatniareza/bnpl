using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Orders.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class OrderRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "refunds",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    simulation = table.Column<string>(type: "text", nullable: false),
                    gross = table.Column<long>(type: "bigint", nullable: false),
                    principal = table.Column<long>(type: "bigint", nullable: false),
                    cash = table.Column<long>(type: "bigint", nullable: false),
                    commission = table.Column<long>(type: "bigint", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cash_journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refunds", x => x.id);
                    table.CheckConstraint("refund_amounts", "gross > 0 AND principal >= 0 AND cash >= 0 AND commission BETWEEN 0 AND gross AND (journal_id IS NULL OR principal + cash = gross)");
                    table.ForeignKey(
                        name: "FK_refunds_purchases_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_refunds_order_id_key",
                schema: "orders",
                table: "refunds",
                columns: new[] { "order_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_refunds_status_created_at_utc",
                schema: "orders",
                table: "refunds",
                columns: new[] { "status", "created_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "refunds",
                schema: "orders");
        }
    }
}
