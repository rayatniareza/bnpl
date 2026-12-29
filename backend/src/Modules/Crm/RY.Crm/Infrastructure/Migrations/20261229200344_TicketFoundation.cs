using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RY.Crm.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class TicketFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "crm");

            migrationBuilder.CreateTable(
                name: "ticket_categories",
                schema: "crm",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_categories", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "tickets",
                schema: "crm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    subject = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_public_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tickets", x => x.id);
                    table.ForeignKey(
                        name: "FK_tickets_ticket_categories_category_code",
                        column: x => x.category_code,
                        principalSchema: "crm",
                        principalTable: "ticket_categories",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ticket_history",
                schema: "crm",
                columns: table => new
                {
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    from_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    to_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    from_assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_category_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    to_category_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    from_priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    to_priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_history", x => new { x.ticket_id, x.version });
                    table.ForeignKey(
                        name: "FK_ticket_history_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "crm",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ticket_messages",
                schema: "crm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    audience = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    author_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_messages", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_messages_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "crm",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ticket_operation_receipts",
                schema: "crm",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_key = table.Column<Guid>(type: "uuid", nullable: false),
                    command = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    payload_fingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_operation_receipts", x => new { x.actor_id, x.operation_key });
                    table.CheckConstraint("ticket_operation_receipt_result", "result_version > 0 AND ((ticket_id IS NOT NULL AND category_code IS NULL AND category_id IS NULL) OR (ticket_id IS NULL AND category_code IS NOT NULL AND category_id IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_ticket_operation_receipts_ticket_categories_category_code",
                        column: x => x.category_code,
                        principalSchema: "crm",
                        principalTable: "ticket_categories",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ticket_operation_receipts_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "crm",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "crm",
                table: "ticket_categories",
                columns: new[] { "code", "id", "is_active", "label", "sort_order", "version" },
                values: new object[,]
                {
                    { "account", new Guid("00000000-0000-0000-0000-000000000001"), true, "حساب کاربری", 10, 1 },
                    { "credit", new Guid("00000000-0000-0000-0000-000000000003"), true, "اعتبار خرید", 30, 1 },
                    { "identity", new Guid("00000000-0000-0000-0000-000000000002"), true, "احراز هویت", 20, 1 },
                    { "other", new Guid("00000000-0000-0000-0000-000000000008"), true, "سایر", 80, 1 },
                    { "payment", new Guid("00000000-0000-0000-0000-000000000009"), true, "پرداخت", 90, 1 },
                    { "purchase", new Guid("00000000-0000-0000-0000-000000000004"), true, "خرید", 40, 1 },
                    { "refund", new Guid("00000000-0000-0000-0000-000000000006"), true, "بازگشت وجه", 60, 1 },
                    { "repayment", new Guid("00000000-0000-0000-0000-000000000005"), true, "اقساط و بازپرداخت", 50, 1 },
                    { "technical", new Guid("00000000-0000-0000-0000-000000000007"), true, "مشکل فنی", 70, 1 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_categories_id",
                schema: "crm",
                table: "ticket_categories",
                column: "id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_messages_ticket_id_audience_version",
                schema: "crm",
                table: "ticket_messages",
                columns: new[] { "ticket_id", "audience", "version" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_messages_ticket_id_version",
                schema: "crm",
                table: "ticket_messages",
                columns: new[] { "ticket_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_operation_receipts_category_code",
                schema: "crm",
                table: "ticket_operation_receipts",
                column: "category_code");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_operation_receipts_ticket_id",
                schema: "crm",
                table: "ticket_operation_receipts",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "IX_tickets_assignee_id_updated_at",
                schema: "crm",
                table: "tickets",
                columns: new[] { "assignee_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_category_code_updated_at_id",
                schema: "crm",
                table: "tickets",
                columns: new[] { "category_code", "updated_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_customer_id_created_at_id",
                schema: "crm",
                table: "tickets",
                columns: new[] { "customer_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_customer_id_last_public_activity_at_id",
                schema: "crm",
                table: "tickets",
                columns: new[] { "customer_id", "last_public_activity_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_reference_number",
                schema: "crm",
                table: "tickets",
                column: "reference_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tickets_status_updated_at_id",
                schema: "crm",
                table: "tickets",
                columns: new[] { "status", "updated_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ticket_history",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "ticket_messages",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "ticket_operation_receipts",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "tickets",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "ticket_categories",
                schema: "crm");
        }
    }
}
