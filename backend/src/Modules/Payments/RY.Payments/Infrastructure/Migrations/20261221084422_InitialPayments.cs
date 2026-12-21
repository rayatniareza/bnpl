using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payments");

            migrationBuilder.CreateTable(
                name: "intents",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    correlation_id = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_intents", x => x.id);
                    table.CheckConstraint("positive_intent", "amount_rial > 0");
                });

            migrationBuilder.CreateTable(
                name: "evidence",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    provider = table.Column<string>(type: "text", nullable: false),
                    provider_reference = table.Column<string>(type: "text", nullable: false),
                    verified_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evidence", x => x.id);
                    table.CheckConstraint("positive_evidence", "amount_rial > 0");
                    table.ForeignKey(
                        name: "FK_evidence_intents_intent_id",
                        column: x => x.intent_id,
                        principalSchema: "payments",
                        principalTable: "intents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "provider_attempts",
                schema: "payments",
                columns: table => new
                {
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: false),
                    mode = table.Column<string>(type: "text", nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    visible_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_attempts", x => x.intent_id);
                    table.ForeignKey(
                        name: "FK_provider_attempts_intents_intent_id",
                        column: x => x.intent_id,
                        principalSchema: "payments",
                        principalTable: "intents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consumption",
                schema: "payments",
                columns: table => new
                {
                    evidence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consumption", x => x.evidence_id);
                    table.ForeignKey(
                        name: "FK_consumption_evidence_evidence_id",
                        column: x => x.evidence_id,
                        principalSchema: "payments",
                        principalTable: "evidence",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_evidence_intent_id",
                schema: "payments",
                table: "evidence",
                column: "intent_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_provider_provider_reference",
                schema: "payments",
                table: "evidence",
                columns: new[] { "provider", "provider_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_intents_purpose_business_id",
                schema: "payments",
                table: "intents",
                columns: new[] { "purpose", "business_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_intents_purpose_party_id_key",
                schema: "payments",
                table: "intents",
                columns: new[] { "purpose", "party_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_intents_status_created_at_utc",
                schema: "payments",
                table: "intents",
                columns: new[] { "status", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_provider_attempts_reference",
                schema: "payments",
                table: "provider_attempts",
                column: "reference",
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION payments.preserve_proof() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Immutable payment evidence' USING ERRCODE='23514'; END $$;
                CREATE TRIGGER protect_proof BEFORE UPDATE OR DELETE ON payments.evidence FOR EACH ROW EXECUTE FUNCTION payments.preserve_proof();
                CREATE TRIGGER protect_consumption BEFORE UPDATE OR DELETE ON payments.consumption FOR EACH ROW EXECUTE FUNCTION payments.preserve_proof();
                CREATE TRIGGER protect_attempt BEFORE UPDATE OR DELETE ON payments.provider_attempts FOR EACH ROW EXECUTE FUNCTION payments.preserve_proof();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "consumption",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "provider_attempts",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "evidence",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "intents",
                schema: "payments");
        }
    }
}
