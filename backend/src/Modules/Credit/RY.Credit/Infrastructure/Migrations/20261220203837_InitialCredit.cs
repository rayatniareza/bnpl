using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Credit.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialCredit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "credit");

            migrationBuilder.CreateSequence(
                name: "application_number",
                schema: "credit");

            migrationBuilder.CreateTable(
                name: "applications",
                schema: "credit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scope_organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_membership_id = table.Column<Guid>(type: "uuid", nullable: true),
                    organization_program_id = table.Column<Guid>(type: "uuid", nullable: true),
                    organization_contract_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    recommended_amount_rial = table.Column<long>(type: "bigint", nullable: true),
                    maximum_eligible_amount_rial = table.Column<long>(type: "bigint", nullable: true),
                    approved_amount_rial = table.Column<long>(type: "bigint", nullable: true),
                    risk_assessment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    risk_policy_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    terms_accepted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    submitted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    assigned_officer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reason_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    customer_visible_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    internal_notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applications", x => x.id);
                    table.CheckConstraint("ck_credit_application_activation", "(status = 'Activated') = (facility_id IS NOT NULL)");
                    table.CheckConstraint("ck_credit_application_amounts", "requested_amount_rial > 0 AND (recommended_amount_rial IS NULL OR recommended_amount_rial >= 0) AND (maximum_eligible_amount_rial IS NULL OR maximum_eligible_amount_rial >= 0) AND (approved_amount_rial IS NULL OR (approved_amount_rial > 0 AND approved_amount_rial <= requested_amount_rial AND maximum_eligible_amount_rial IS NOT NULL AND approved_amount_rial <= maximum_eligible_amount_rial))");
                    table.CheckConstraint("ck_credit_application_decision", "(status IN ('Approved', 'Activated')) = (approved_amount_rial IS NOT NULL) OR status = 'Expired'");
                    table.CheckConstraint("ck_credit_application_scope", "(type = 'Individual' AND scope_organization_id = '00000000-0000-0000-0000-000000000000' AND employee_membership_id IS NULL AND organization_program_id IS NULL AND organization_contract_id IS NULL) OR (type = 'Corporate' AND scope_organization_id <> '00000000-0000-0000-0000-000000000000' AND employee_membership_id IS NOT NULL AND organization_program_id IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "facilities",
                schema: "credit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    facility_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    employee_membership_id = table.Column<Guid>(type: "uuid", nullable: true),
                    organization_program_id = table.Column<Guid>(type: "uuid", nullable: true),
                    organization_contract_id = table.Column<Guid>(type: "uuid", nullable: true),
                    credit_limit_rial = table.Column<long>(type: "bigint", nullable: false),
                    utilized_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    reserved_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    blocked_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    consumed_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    is_revolving = table.Column<bool>(type: "boolean", nullable: false),
                    activated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    concurrency_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facilities", x => x.id);
                    table.CheckConstraint("ck_facility_capacity", "credit_limit_rial >= 0 AND utilized_amount_rial >= 0 AND reserved_amount_rial >= 0 AND blocked_amount_rial >= 0 AND (CASE WHEN is_revolving THEN consumed_amount_rial = 0 ELSE consumed_amount_rial >= utilized_amount_rial END) AND (CASE WHEN is_revolving THEN utilized_amount_rial ELSE consumed_amount_rial END)::numeric + reserved_amount_rial + blocked_amount_rial <= credit_limit_rial");
                    table.CheckConstraint("ck_facility_organization", "num_nonnulls(organization_id, employee_membership_id, organization_program_id, organization_contract_id) IN (0, 4)");
                    table.CheckConstraint("ck_facility_state", "status BETWEEN 1 AND 6 AND concurrency_version > 0 AND (expires_at_utc IS NULL OR expires_at_utc > activated_at_utc) AND (status <> 5 OR (utilized_amount_rial = 0 AND reserved_amount_rial = 0 AND blocked_amount_rial = 0))");
                });

            migrationBuilder.CreateTable(
                name: "operations",
                schema: "credit",
                columns: table => new
                {
                    scope = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    business_reference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    response_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operations", x => new { x.scope, x.idempotency_key });
                });

            migrationBuilder.CreateTable(
                name: "application_history",
                schema: "credit",
                columns: table => new
                {
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    customer_visible_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    internal_notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    assigned_officer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    risk_policy_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    risk_assessment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    organization_contract_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    recommended_amount_rial = table.Column<long>(type: "bigint", nullable: true),
                    maximum_eligible_amount_rial = table.Column<long>(type: "bigint", nullable: true),
                    approved_amount_rial = table.Column<long>(type: "bigint", nullable: true),
                    terms_accepted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_history", x => new { x.application_id, x.version });
                    table.ForeignKey(
                        name: "FK_application_history_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "credit",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "adjustments",
                schema: "credit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<int>(type: "integer", nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    concurrency_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_adjustments", x => x.id);
                    table.CheckConstraint("ck_adjustment_amount", "amount_rial > 0 AND action IN (1, 2) AND status BETWEEN 1 AND 3 AND concurrency_version > 0");
                    table.CheckConstraint("ck_adjustment_separation", "(approved_by IS NULL OR approved_by <> requested_by) AND (status <> 2 OR (approved_by IS NOT NULL AND approved_at_utc IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_adjustments_facilities_facility_id",
                        column: x => x.facility_id,
                        principalSchema: "credit",
                        principalTable: "facilities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movements",
                schema: "credit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    movement_type = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    source_module = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_reference_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    previous_limit_rial = table.Column<long>(type: "bigint", nullable: false),
                    previous_utilized_rial = table.Column<long>(type: "bigint", nullable: false),
                    previous_reserved_rial = table.Column<long>(type: "bigint", nullable: false),
                    previous_blocked_rial = table.Column<long>(type: "bigint", nullable: false),
                    previous_consumed_rial = table.Column<long>(type: "bigint", nullable: false),
                    previous_status = table.Column<int>(type: "integer", nullable: false),
                    new_limit_rial = table.Column<long>(type: "bigint", nullable: false),
                    new_utilized_rial = table.Column<long>(type: "bigint", nullable: false),
                    new_reserved_rial = table.Column<long>(type: "bigint", nullable: false),
                    new_blocked_rial = table.Column<long>(type: "bigint", nullable: false),
                    new_consumed_rial = table.Column<long>(type: "bigint", nullable: false),
                    new_status = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movements", x => x.id);
                    table.CheckConstraint("ck_movement_sequence", "sequence_number > 0 AND amount_rial >= 0");
                    table.ForeignKey(
                        name: "FK_movements_facilities_facility_id",
                        column: x => x.facility_id,
                        principalSchema: "credit",
                        principalTable: "facilities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reservations",
                schema: "credit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_module = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_reference_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    purchase_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    reserved_principal_rial = table.Column<long>(type: "bigint", nullable: false),
                    immediate_payment_rial = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    captured_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    released_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    draw_id = table.Column<Guid>(type: "uuid", nullable: true),
                    capture_reference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    payment_confirmation_reference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    concurrency_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reservations", x => x.id);
                    table.CheckConstraint("ck_reservation_amounts", "reserved_principal_rial > 0 AND immediate_payment_rial >= 0 AND reserved_principal_rial::numeric + immediate_payment_rial = purchase_amount_rial");
                    table.CheckConstraint("ck_reservation_state", "status BETWEEN 1 AND 5 AND concurrency_version > 0 AND expires_at_utc > created_at_utc AND ((status = 2 AND draw_id IS NOT NULL AND captured_at_utc IS NOT NULL AND capture_reference IS NOT NULL) OR (status <> 2 AND draw_id IS NULL AND captured_at_utc IS NULL)) AND ((status IN (3, 4) AND released_at_utc IS NOT NULL) OR (status NOT IN (3, 4) AND released_at_utc IS NULL))");
                    table.ForeignKey(
                        name: "FK_reservations_facilities_facility_id",
                        column: x => x.facility_id,
                        principalSchema: "credit",
                        principalTable: "facilities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "draws",
                schema: "credit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    facility_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    capture_reference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    captured_principal_rial = table.Column<long>(type: "bigint", nullable: false),
                    remaining_principal_rial = table.Column<long>(type: "bigint", nullable: false),
                    reversed_principal_rial = table.Column<long>(type: "bigint", nullable: false),
                    captured_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    concurrency_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_draws", x => x.id);
                    table.CheckConstraint("ck_draw_principal", "captured_principal_rial > 0 AND remaining_principal_rial >= 0 AND reversed_principal_rial >= 0 AND remaining_principal_rial::numeric + reversed_principal_rial <= captured_principal_rial AND concurrency_version > 0");
                    table.ForeignKey(
                        name: "FK_draws_facilities_facility_id",
                        column: x => x.facility_id,
                        principalSchema: "credit",
                        principalTable: "facilities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_draws_reservations_reservation_id",
                        column: x => x.reservation_id,
                        principalSchema: "credit",
                        principalTable: "reservations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_adjustments_facility_id",
                schema: "credit",
                table: "adjustments",
                column: "facility_id");

            migrationBuilder.CreateIndex(
                name: "IX_applications_application_number",
                schema: "credit",
                table: "applications",
                column: "application_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_applications_customer_id_created_at_utc_id",
                schema: "credit",
                table: "applications",
                columns: new[] { "customer_id", "created_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_applications_customer_id_product_id_scope_organization_id",
                schema: "credit",
                table: "applications",
                columns: new[] { "customer_id", "product_id", "scope_organization_id" },
                unique: true,
                filter: "status IN ('Draft', 'Submitted', 'Assessing', 'PendingReview', 'InformationRequested', 'Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_applications_facility_id",
                schema: "credit",
                table: "applications",
                column: "facility_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_applications_status_created_at_utc_id",
                schema: "credit",
                table: "applications",
                columns: new[] { "status", "created_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_draws_capture_reference",
                schema: "credit",
                table: "draws",
                column: "capture_reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_draws_facility_id",
                schema: "credit",
                table: "draws",
                column: "facility_id");

            migrationBuilder.CreateIndex(
                name: "IX_draws_reservation_id",
                schema: "credit",
                table: "draws",
                column: "reservation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_facilities_customer_id",
                schema: "credit",
                table: "facilities",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_facilities_facility_number",
                schema: "credit",
                table: "facilities",
                column: "facility_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_facilities_organization_contract_id",
                schema: "credit",
                table: "facilities",
                column: "organization_contract_id");

            migrationBuilder.CreateIndex(
                name: "IX_facilities_organization_id",
                schema: "credit",
                table: "facilities",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_facilities_organization_program_id",
                schema: "credit",
                table: "facilities",
                column: "organization_program_id");

            migrationBuilder.CreateIndex(
                name: "IX_facilities_source_application_id",
                schema: "credit",
                table: "facilities",
                column: "source_application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_facilities_status_expires_at_utc",
                schema: "credit",
                table: "facilities",
                columns: new[] { "status", "expires_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_movements_facility_id_sequence_number",
                schema: "credit",
                table: "movements",
                columns: new[] { "facility_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_operations_scope_business_reference",
                schema: "credit",
                table: "operations",
                columns: new[] { "scope", "business_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reservations_capture_reference",
                schema: "credit",
                table: "reservations",
                column: "capture_reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reservations_customer_id",
                schema: "credit",
                table: "reservations",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_reservations_facility_id",
                schema: "credit",
                table: "reservations",
                column: "facility_id");

            migrationBuilder.CreateIndex(
                name: "IX_reservations_payment_confirmation_reference",
                schema: "credit",
                table: "reservations",
                column: "payment_confirmation_reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reservations_reservation_number",
                schema: "credit",
                table: "reservations",
                column: "reservation_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reservations_source_module_source_reference_id",
                schema: "credit",
                table: "reservations",
                columns: new[] { "source_module", "source_reference_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reservations_status_expires_at_utc_id",
                schema: "credit",
                table: "reservations",
                columns: new[] { "status", "expires_at_utc", "id" });

            migrationBuilder.Sql("""
                CREATE FUNCTION credit.reject_history_changes() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Credit history is append-only' USING ERRCODE = '23514';
                END;
                $$;

                CREATE TRIGGER movements_append_only BEFORE UPDATE OR DELETE ON credit.movements
                FOR EACH ROW EXECUTE FUNCTION credit.reject_history_changes();
                CREATE TRIGGER operations_append_only BEFORE UPDATE OR DELETE ON credit.operations
                FOR EACH ROW EXECUTE FUNCTION credit.reject_history_changes();
                CREATE TRIGGER application_history_append_only BEFORE UPDATE OR DELETE ON credit.application_history
                FOR EACH ROW EXECUTE FUNCTION credit.reject_history_changes();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adjustments",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "application_history",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "draws",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "movements",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "operations",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "reservations",
                schema: "credit");

            migrationBuilder.DropTable(
                name: "facilities",
                schema: "credit");

            migrationBuilder.DropSequence(
                name: "application_number",
                schema: "credit");

            migrationBuilder.Sql("DROP FUNCTION credit.reject_history_changes();");
        }
    }
}
