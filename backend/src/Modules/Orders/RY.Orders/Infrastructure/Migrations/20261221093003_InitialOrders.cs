using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RY.Orders.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "orders");

            migrationBuilder.CreateTable(
                name: "purchases",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    merchant_name = table.Column<string>(type: "text", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    fingerprint = table.Column<string>(type: "text", nullable: false),
                    token_hash = table.Column<string>(type: "text", nullable: false),
                    protected_token = table.Column<string>(type: "text", nullable: false),
                    lines_json = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    gross_rial = table.Column<long>(type: "bigint", nullable: false),
                    agreement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agreement_json = table.Column<string>(type: "text", nullable: false),
                    commission_rial = table.Column<long>(type: "bigint", nullable: false),
                    merchant_net_rial = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_json = table.Column<string>(type: "text", nullable: true),
                    accepted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    principal_rial = table.Column<long>(type: "bigint", nullable: true),
                    immediate_rial = table.Column<long>(type: "bigint", nullable: true),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: true),
                    draw_id = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchases", x => x.id);
                    table.CheckConstraint("order_amounts", "gross_rial > 0 AND commission_rial >= 0 AND merchant_net_rial = gross_rial - commission_rial AND merchant_net_rial >= 0");
                    table.CheckConstraint("order_confirmed", "status NOT IN ('Confirmed','PartiallyRefunded','Refunded') OR (journal_id IS NOT NULL AND contract_id IS NOT NULL AND draw_id IS NOT NULL AND confirmed_at_utc IS NOT NULL)");
                    table.CheckConstraint("order_split", "(principal_rial IS NULL AND immediate_rial IS NULL) OR (principal_rial IS NOT NULL AND immediate_rial IS NOT NULL AND principal_rial > 0 AND immediate_rial >= 0 AND principal_rial = gross_rial - immediate_rial)");
                });

            migrationBuilder.CreateTable(
                name: "order_history",
                schema: "orders",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    correlation = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_history", x => new { x.order_id, x.version });
                    table.ForeignKey(
                        name: "FK_order_history_purchases_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchases_customer_id_created_at_utc",
                schema: "orders",
                table: "purchases",
                columns: new[] { "customer_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_purchases_draw_id",
                schema: "orders",
                table: "purchases",
                column: "draw_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_intent_id",
                schema: "orders",
                table: "purchases",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_journal_id",
                schema: "orders",
                table: "purchases",
                column: "journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_merchant_id_key",
                schema: "orders",
                table: "purchases",
                columns: new[] { "merchant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_merchant_id_reference",
                schema: "orders",
                table: "purchases",
                columns: new[] { "merchant_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_reservation_id",
                schema: "orders",
                table: "purchases",
                column: "reservation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_sequence",
                schema: "orders",
                table: "purchases",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_status_expires_at_utc",
                schema: "orders",
                table: "purchases",
                columns: new[] { "status", "expires_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_purchases_token_hash",
                schema: "orders",
                table: "purchases",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_history",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "purchases",
                schema: "orders");
        }
    }
}
