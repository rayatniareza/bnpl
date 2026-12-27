using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Lending.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class RefundCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "principal_corrections",
                schema: "lending",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gross_refund = table.Column<long>(type: "bigint", nullable: false),
                    principal = table.Column<long>(type: "bigint", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_principal_corrections", x => x.id);
                    table.CheckConstraint("valid_principal_correction", "gross_refund > 0 AND principal BETWEEN 0 AND gross_refund");
                    table.ForeignKey(
                        name: "FK_principal_corrections_loans_loan_id",
                        column: x => x.loan_id,
                        principalSchema: "lending",
                        principalTable: "loans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_principal_corrections_loan_id",
                schema: "lending",
                table: "principal_corrections",
                column: "loan_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "principal_corrections",
                schema: "lending");
        }
    }
}
