using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Orders.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class RefundCashAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "refund_cash_attempts",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    refund_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt = table.Column<int>(type: "integer", nullable: false),
                    request_key = table.Column<string>(type: "text", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    simulation = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refund_cash_attempts", x => x.id);
                    table.ForeignKey(
                        name: "FK_refund_cash_attempts_refunds_refund_id",
                        column: x => x.refund_id,
                        principalSchema: "orders",
                        principalTable: "refunds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_refund_cash_attempts_intent_id",
                schema: "orders",
                table: "refund_cash_attempts",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_refund_cash_attempts_refund_id_attempt",
                schema: "orders",
                table: "refund_cash_attempts",
                columns: new[] { "refund_id", "attempt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_refund_cash_attempts_refund_id_request_key",
                schema: "orders",
                table: "refund_cash_attempts",
                columns: new[] { "refund_id", "request_key" },
                unique: true);

            // Preserve operational recovery for refunds already in flight when this additive migration is applied.
            migrationBuilder.Sql("""
                INSERT INTO orders.refund_cash_attempts
                    (id,refund_id,attempt,request_key,intent_id,simulation,reason,status,created_at_utc,completed_at_utc)
                SELECT r.id,r.id,1,'initial',r.intent_id,r.simulation,'Migration recovery',
                    CASE WHEN r.status='CashFailed' THEN 'Failed' WHEN r.status='Completed' THEN 'Applied' ELSE 'Pending' END,
                    r.created_at_utc,
                    CASE WHEN r.status IN ('CashFailed','Completed') THEN r.created_at_utc ELSE NULL END
                FROM orders.refunds r
                WHERE r.cash > 0 AND r.intent_id IS NOT NULL
                ON CONFLICT DO NOTHING
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "refund_cash_attempts",
                schema: "orders");
        }
    }
}
