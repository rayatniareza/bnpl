using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class PspBankDeposits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "psp_deposits",
                schema: "payments",
                columns: table => new
                {
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_psp_deposits", x => x.receipt_id);
                    table.ForeignKey(
                        name: "FK_psp_deposits_intents_intent_id",
                        column: x => x.intent_id,
                        principalSchema: "payments",
                        principalTable: "intents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_psp_deposits_intents_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "payments",
                        principalTable: "intents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_psp_deposits_intent_id",
                schema: "payments",
                table: "psp_deposits",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_psp_deposits_journal_id",
                schema: "payments",
                table: "psp_deposits",
                column: "journal_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "psp_deposits",
                schema: "payments");
        }
    }
}
