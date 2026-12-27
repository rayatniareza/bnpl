using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Lending.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class Repayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "repayments",
                schema: "lending",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    mode = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repayments", x => x.id);
                    table.CheckConstraint("positive_repayment", "amount > 0");
                    table.ForeignKey(
                        name: "FK_repayments_loans_loan_id",
                        column: x => x.loan_id,
                        principalSchema: "lending",
                        principalTable: "loans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_repayments_intent_id",
                schema: "lending",
                table: "repayments",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_repayments_journal_id",
                schema: "lending",
                table: "repayments",
                column: "journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_repayments_loan_id",
                schema: "lending",
                table: "repayments",
                column: "loan_id",
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_repayments_loan_id_key",
                schema: "lending",
                table: "repayments",
                columns: new[] { "loan_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_repayments_status_created_at_utc",
                schema: "lending",
                table: "repayments",
                columns: new[] { "status", "created_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "repayments",
                schema: "lending");
        }
    }
}
