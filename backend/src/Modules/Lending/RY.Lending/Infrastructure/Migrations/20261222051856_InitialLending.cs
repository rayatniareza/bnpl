using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RY.Lending.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialLending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "lending");

            migrationBuilder.CreateTable(
                name: "loans",
                schema: "lending",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: false),
                    draw_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot = table.Column<string>(type: "text", nullable: false),
                    gross = table.Column<long>(type: "bigint", nullable: false),
                    initial = table.Column<long>(type: "bigint", nullable: false),
                    financed = table.Column<long>(type: "bigint", nullable: false),
                    repaid = table.Column<long>(type: "bigint", nullable: false),
                    refunded = table.Column<long>(type: "bigint", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    maturity = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loans", x => x.id);
                    table.CheckConstraint("loan_principal", "financed > 0 AND initial >= 0 AND gross = financed + initial AND repaid >= 0 AND refunded >= 0 AND repaid + refunded <= financed");
                });

            migrationBuilder.CreateTable(
                name: "installments",
                schema: "lending",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    due = table.Column<DateOnly>(type: "date", nullable: false),
                    original = table.Column<long>(type: "bigint", nullable: false),
                    checkout = table.Column<bool>(type: "boolean", nullable: false),
                    paid = table.Column<long>(type: "bigint", nullable: false),
                    reduction = table.Column<long>(type: "bigint", nullable: false),
                    paid_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_installments", x => x.id);
                    table.CheckConstraint("valid_schedule", "original > 0 AND paid >= 0 AND reduction >= 0 AND paid + reduction <= original AND number > 0 AND (NOT checkout OR (number=1 AND paid=original))");
                    table.ForeignKey(
                        name: "FK_installments_loans_loan_id",
                        column: x => x.loan_id,
                        principalSchema: "lending",
                        principalTable: "loans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "allocations",
                schema: "lending",
                columns: table => new
                {
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    refund = table.Column<bool>(type: "boolean", nullable: false),
                    applied_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocations", x => new { x.operation_id, x.installment_id });
                    table.CheckConstraint("positive_allocation", "amount > 0");
                    table.ForeignKey(
                        name: "FK_allocations_installments_installment_id",
                        column: x => x.installment_id,
                        principalSchema: "lending",
                        principalTable: "installments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocations_installment_id",
                schema: "lending",
                table: "allocations",
                column: "installment_id");

            migrationBuilder.CreateIndex(
                name: "IX_installments_due",
                schema: "lending",
                table: "installments",
                column: "due");

            migrationBuilder.CreateIndex(
                name: "IX_installments_loan_id_number",
                schema: "lending",
                table: "installments",
                columns: new[] { "loan_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_loans_customer_id_created_at_utc",
                schema: "lending",
                table: "loans",
                columns: new[] { "customer_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_loans_draw_id",
                schema: "lending",
                table: "loans",
                column: "draw_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_loans_order_id",
                schema: "lending",
                table: "loans",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_loans_sequence",
                schema: "lending",
                table: "loans",
                column: "sequence",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "allocations",
                schema: "lending");

            migrationBuilder.DropTable(
                name: "installments",
                schema: "lending");

            migrationBuilder.DropTable(
                name: "loans",
                schema: "lending");
        }
    }
}
