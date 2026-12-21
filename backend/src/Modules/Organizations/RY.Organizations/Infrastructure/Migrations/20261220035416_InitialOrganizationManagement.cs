using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Organizations.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialOrganizationManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "organizations");

            migrationBuilder.CreateSequence(
                name: "organization_numbers",
                schema: "organizations");

            migrationBuilder.CreateTable(
                name: "organizations",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    verification_status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    national_identifier_key = table.Column<string>(type: "text", nullable: true, computedColumnSql: "national_identifier", stored: true),
                    profile_address = table.Column<string>(type: "text", nullable: true),
                    profile_city = table.Column<string>(type: "text", nullable: true),
                    profile_contact_phone = table.Column<string>(type: "text", nullable: true),
                    profile_display_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    profile_economic_code = table.Column<string>(type: "text", nullable: true),
                    profile_email = table.Column<string>(type: "text", nullable: true),
                    profile_industry = table.Column<string>(type: "text", nullable: true),
                    profile_legal_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    profile_merchant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    national_identifier = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    profile_organization_type = table.Column<string>(type: "text", nullable: true),
                    profile_postal_code = table.Column<string>(type: "text", nullable: true),
                    profile_province = table.Column<string>(type: "text", nullable: true),
                    profile_registration_number = table.Column<string>(type: "text", nullable: true),
                    profile_representative_mobile = table.Column<string>(type: "text", nullable: true),
                    profile_representative_name = table.Column<string>(type: "text", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organizations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agreements",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    activated_on = table.Column<DateOnly>(type: "date", nullable: true),
                    terms_aggregate_exposure_ceiling_rial = table.Column<long>(type: "bigint", nullable: false),
                    terms_contract_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    terms_default_employee_ceiling_rial = table.Column<long>(type: "bigint", nullable: false),
                    terms_effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    terms_effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    terms_funding_responsibility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    terms_guarantee_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    terms_maximum_employees = table.Column<int>(type: "integer", nullable: false),
                    terms_repayment_responsibility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agreements", x => x.id);
                    table.UniqueConstraint("AK_agreements_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "FK_agreements_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employee_imports",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    total_rows = table.Column<int>(type: "integer", nullable: false),
                    invalid_rows = table.Column<int>(type: "integer", nullable: false),
                    report_json = table.Column<string>(type: "jsonb", nullable: false),
                    payload = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_imports", x => x.id);
                    table.ForeignKey(
                        name: "FK_employee_imports_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employees",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    membership_status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    linking_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    employee_number_key = table.Column<string>(type: "text", nullable: true, computedColumnSql: "employee_number", stored: true),
                    mobile_key = table.Column<string>(type: "text", nullable: true, computedColumnSql: "mobile", stored: true),
                    national_id_key = table.Column<string>(type: "text", nullable: true, computedColumnSql: "national_id", stored: true),
                    profile_configured_ceiling_rial = table.Column<long>(type: "bigint", nullable: true),
                    profile_department = table.Column<string>(type: "text", nullable: true),
                    employee_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    profile_employment_end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    profile_employment_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    profile_first_name = table.Column<string>(type: "text", nullable: false),
                    profile_last_name = table.Column<string>(type: "text", nullable: false),
                    mobile = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    national_id = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    profile_position = table.Column<string>(type: "text", nullable: true),
                    program_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employees", x => x.id);
                    table.UniqueConstraint("AK_employees_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "FK_employees_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "programs",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    program_code_key = table.Column<string>(type: "text", nullable: true, computedColumnSql: "program_code", stored: true),
                    terms_aggregate_program_ceiling_rial = table.Column<long>(type: "bigint", nullable: false),
                    terms_default_employee_ceiling_rial = table.Column<long>(type: "bigint", nullable: false),
                    terms_description = table.Column<string>(type: "text", nullable: true),
                    terms_effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    terms_effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    terms_eligibility_description = table.Column<string>(type: "text", nullable: true),
                    terms_maximum_employee_ceiling_rial = table.Column<long>(type: "bigint", nullable: false),
                    program_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    terms_program_name = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_programs", x => x.id);
                    table.UniqueConstraint("AK_programs_organization_id_id", x => new { x.organization_id, x.id });
                    table.ForeignKey(
                        name: "FK_programs_agreements_organization_id_organization_contract_id",
                        columns: x => new { x.organization_id, x.organization_contract_id },
                        principalSchema: "organizations",
                        principalTable: "agreements",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "history",
                schema: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_history_employees_organization_id_employee_id",
                        columns: x => new { x.organization_id, x.employee_id },
                        principalSchema: "organizations",
                        principalTable: "employees",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_history_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "organizations",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agreements_organization_id_contract_number_revision",
                schema: "organizations",
                table: "agreements",
                columns: new[] { "organization_id", "contract_number", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employee_imports_organization_id_actor_id_created_at",
                schema: "organizations",
                table: "employee_imports",
                columns: new[] { "organization_id", "actor_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_employee_imports_organization_id_actor_id_expires_at",
                schema: "organizations",
                table: "employee_imports",
                columns: new[] { "organization_id", "actor_id", "expires_at" },
                filter: "payload IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_employees_customer_id",
                schema: "organizations",
                table: "employees",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_employees_linking_status",
                schema: "organizations",
                table: "employees",
                column: "linking_status");

            migrationBuilder.CreateIndex(
                name: "IX_employees_organization_id_customer_id",
                schema: "organizations",
                table: "employees",
                columns: new[] { "organization_id", "customer_id" },
                unique: true,
                filter: "membership_status <> 'Terminated' AND customer_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_employees_organization_id_employee_number_key",
                schema: "organizations",
                table: "employees",
                columns: new[] { "organization_id", "employee_number_key" },
                unique: true,
                filter: "membership_status <> 'Terminated'");

            migrationBuilder.CreateIndex(
                name: "IX_employees_organization_id_mobile_key",
                schema: "organizations",
                table: "employees",
                columns: new[] { "organization_id", "mobile_key" },
                unique: true,
                filter: "membership_status <> 'Terminated'");

            migrationBuilder.CreateIndex(
                name: "IX_employees_organization_id_national_id_key",
                schema: "organizations",
                table: "employees",
                columns: new[] { "organization_id", "national_id_key" },
                unique: true,
                filter: "membership_status <> 'Terminated'");

            migrationBuilder.CreateIndex(
                name: "IX_history_organization_id_employee_id",
                schema: "organizations",
                table: "history",
                columns: new[] { "organization_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "IX_history_organization_id_occurred_at_utc",
                schema: "organizations",
                table: "history",
                columns: new[] { "organization_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_organizations_national_identifier_key",
                schema: "organizations",
                table: "organizations",
                column: "national_identifier_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_organizations_number",
                schema: "organizations",
                table: "organizations",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_organizations_status",
                schema: "organizations",
                table: "organizations",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_programs_organization_id_organization_contract_id",
                schema: "organizations",
                table: "programs",
                columns: new[] { "organization_id", "organization_contract_id" });

            migrationBuilder.CreateIndex(
                name: "IX_programs_organization_id_program_code_key",
                schema: "organizations",
                table: "programs",
                columns: new[] { "organization_id", "program_code_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_imports",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "history",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "programs",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "employees",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "agreements",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "organizations",
                schema: "organizations");

            migrationBuilder.DropSequence(
                name: "organization_numbers",
                schema: "organizations");
        }
    }
}
