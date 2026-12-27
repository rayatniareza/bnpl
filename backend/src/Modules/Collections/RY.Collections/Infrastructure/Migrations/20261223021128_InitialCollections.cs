using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Collections.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialCollections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "collections");

            migrationBuilder.CreateTable(
                name: "cases",
                schema: "collections",
                columns: table => new
                {
                    installment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    opened_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cleared_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    officer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    follow_up = table.Column<DateOnly>(type: "date", nullable: true),
                    promised_on = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cases", x => x.installment_id);
                });

            migrationBuilder.CreateTable(
                name: "contacts",
                schema: "collections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    installment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "text", nullable: false),
                    at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contacts", x => x.id);
                    table.ForeignKey(
                        name: "FK_contacts_cases_installment_id",
                        column: x => x.installment_id,
                        principalSchema: "collections",
                        principalTable: "cases",
                        principalColumn: "installment_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cases_cleared_at_utc_installment_id",
                schema: "collections",
                table: "cases",
                columns: new[] { "cleared_at_utc", "installment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_contacts_installment_id",
                schema: "collections",
                table: "contacts",
                column: "installment_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contacts",
                schema: "collections");

            migrationBuilder.DropTable(
                name: "cases",
                schema: "collections");
        }
    }
}
