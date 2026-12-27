using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Orders.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class MerchantIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "api_clients",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scopes = table.Column<string[]>(type: "text[]", nullable: false),
                    secret_digest = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    subscribed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_api_clients", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "webhook_outbox",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_version = table.Column<long>(type: "bigint", nullable: false),
                    @event = table.Column<string>(name: "event", type: "text", nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false),
                    next_attempt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_webhook_outbox", x => x.id);
                    table.ForeignKey(
                        name: "FK_webhook_outbox_api_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "orders",
                        principalTable: "api_clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_webhook_outbox_purchases_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_attempts",
                schema: "orders",
                columns: table => new
                {
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    result = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery_attempts", x => new { x.delivery_id, x.number });
                    table.ForeignKey(
                        name: "FK_delivery_attempts_webhook_outbox_delivery_id",
                        column: x => x.delivery_id,
                        principalSchema: "orders",
                        principalTable: "webhook_outbox",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "local_receipts",
                schema: "orders",
                columns: table => new
                {
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_local_receipts", x => x.delivery_id);
                    table.ForeignKey(
                        name: "FK_local_receipts_webhook_outbox_delivery_id",
                        column: x => x.delivery_id,
                        principalSchema: "orders",
                        principalTable: "webhook_outbox",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_api_clients_merchant_id_terminal_id",
                schema: "orders",
                table: "api_clients",
                columns: new[] { "merchant_id", "terminal_id" });

            migrationBuilder.CreateIndex(
                name: "IX_webhook_outbox_client_id_order_id_order_version",
                schema: "orders",
                table: "webhook_outbox",
                columns: new[] { "client_id", "order_id", "order_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_webhook_outbox_next_attempt",
                schema: "orders",
                table: "webhook_outbox",
                column: "next_attempt",
                filter: "delivered_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_webhook_outbox_order_id",
                schema: "orders",
                table: "webhook_outbox",
                column: "order_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "delivery_attempts",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "local_receipts",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "webhook_outbox",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "api_clients",
                schema: "orders");
        }
    }
}
