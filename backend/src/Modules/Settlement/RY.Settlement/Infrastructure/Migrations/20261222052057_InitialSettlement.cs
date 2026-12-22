using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Settlement.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "settlement");

            migrationBuilder.CreateTable(
                name: "payables",
                schema: "settlement",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agreement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot = table.Column<string>(type: "text", nullable: false),
                    gross = table.Column<long>(type: "bigint", nullable: false),
                    commission = table.Column<long>(type: "bigint", nullable: false),
                    net = table.Column<long>(type: "bigint", nullable: false),
                    adjusted = table.Column<long>(type: "bigint", nullable: false),
                    paid = table.Column<long>(type: "bigint", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    eligible_on = table.Column<DateOnly>(type: "date", nullable: true),
                    threshold = table.Column<long>(type: "bigint", nullable: false),
                    held = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payables", x => x.order_id);
                    table.CheckConstraint("payable_amounts", "gross > 0 AND commission >= 0 AND net = gross - commission AND net >= 0 AND paid BETWEEN 0 AND net AND adjusted BETWEEN 0 AND net");
                });

            migrationBuilder.CreateIndex(
                name: "IX_payables_journal_id",
                schema: "settlement",
                table: "payables",
                column: "journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payables_merchant_id_eligible_on_batch_id",
                schema: "settlement",
                table: "payables",
                columns: new[] { "merchant_id", "eligible_on", "batch_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payables",
                schema: "settlement");
        }
    }
}
