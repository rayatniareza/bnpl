using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RY.Merchants.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialMerchantManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "merchants");

            migrationBuilder.CreateSequence(
                name: "contract_number",
                schema: "merchants");

            migrationBuilder.CreateSequence(
                name: "merchant_number",
                schema: "merchants");

            migrationBuilder.CreateSequence(
                name: "terminal_number",
                schema: "merchants");

            migrationBuilder.CreateTable(
                name: "categories",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_categories", x => x.id);
                    table.ForeignKey(
                        name: "FK_categories_categories_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "merchants",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "merchants",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    merchant_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    logo_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    primary_bank_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    verification_status = table.Column<string>(type: "text", nullable: false),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    business_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_channel = table.Column<string>(type: "text", nullable: false),
                    city = table.Column<string>(type: "text", nullable: false),
                    contact_mobile = table.Column<string>(type: "text", nullable: true),
                    contact_phone = table.Column<string>(type: "text", nullable: true),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    economic_code = table.Column<string>(type: "text", nullable: true),
                    email = table.Column<string>(type: "text", nullable: true),
                    legal_name = table.Column<string>(type: "text", nullable: false),
                    merchant_type = table.Column<string>(type: "text", nullable: false),
                    national_identifier = table.Column<string>(type: "text", nullable: false),
                    postal_code = table.Column<string>(type: "text", nullable: true),
                    province = table.Column<string>(type: "text", nullable: false),
                    registration_number = table.Column<string>(type: "text", nullable: true),
                    representative_mobile = table.Column<string>(type: "text", nullable: false),
                    representative_name = table.Column<string>(type: "text", nullable: false),
                    website = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_merchants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "bank_accounts",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_holder_name = table.Column<string>(type: "text", nullable: false),
                    bank_name = table.Column<string>(type: "text", nullable: false),
                    iban = table.Column<string>(type: "character varying(26)", maxLength: 26, nullable: false),
                    account_number = table.Column<string>(type: "text", nullable: true),
                    verification_status = table.Column<string>(type: "text", nullable: false),
                    requested_primary = table.Column<bool>(type: "boolean", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_accounts", x => x.id);
                    table.ForeignKey(
                        name: "FK_bank_accounts_merchants_merchant_id",
                        column: x => x.merchant_id,
                        principalSchema: "merchants",
                        principalTable: "merchants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "branches",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_main_branch = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: true),
                    branch_code = table.Column<string>(type: "text", nullable: false),
                    branch_name = table.Column<string>(type: "text", nullable: false),
                    branch_type = table.Column<string>(type: "text", nullable: false),
                    city = table.Column<string>(type: "text", nullable: true),
                    manager_name = table.Column<string>(type: "text", nullable: true),
                    mobile = table.Column<string>(type: "text", nullable: true),
                    phone = table.Column<string>(type: "text", nullable: true),
                    postal_code = table.Column<string>(type: "text", nullable: true),
                    province = table.Column<string>(type: "text", nullable: true),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_branches", x => x.id);
                    table.UniqueConstraint("AK_branches_merchant_id_id", x => new { x.merchant_id, x.id });
                    table.ForeignKey(
                        name: "FK_branches_merchants_merchant_id",
                        column: x => x.merchant_id,
                        principalSchema: "merchants",
                        principalTable: "merchants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "contracts",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_number = table.Column<string>(type: "text", nullable: false),
                    contract_version = table.Column<int>(type: "integer", nullable: false),
                    replaces_contract_id = table.Column<Guid>(type: "uuid", nullable: true),
                    signed_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    operational_from = table.Column<DateOnly>(type: "date", nullable: true),
                    ended_on = table.Column<DateOnly>(type: "date", nullable: true),
                    fixed_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    maximum_commission_rial = table.Column<long>(type: "bigint", nullable: true),
                    minimum_commission_rial = table.Column<long>(type: "bigint", nullable: true),
                    percentage_basis_points = table.Column<int>(type: "integer", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    minimum_settlement_amount_rial = table.Column<long>(type: "bigint", nullable: false),
                    settlement_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    settlement_calendar_policy = table.Column<string>(type: "text", nullable: false),
                    settlement_day_of_month = table.Column<int>(type: "integer", nullable: true),
                    settlement_day_of_week = table.Column<int>(type: "integer", nullable: true),
                    settlement_delay_days = table.Column<int>(type: "integer", nullable: true),
                    settlement_frequency = table.Column<string>(type: "text", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contracts", x => x.id);
                    table.ForeignKey(
                        name: "FK_contracts_merchants_merchant_id",
                        column: x => x.merchant_id,
                        principalSchema: "merchants",
                        principalTable: "merchants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "documents",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "text", nullable: false),
                    document_version = table.Column<int>(type: "integer", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    review_status = table.Column<string>(type: "text", nullable: false),
                    uploaded_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_documents", x => x.id);
                    table.ForeignKey(
                        name: "FK_documents_merchants_merchant_id",
                        column: x => x.merchant_id,
                        principalSchema: "merchants",
                        principalTable: "merchants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "memberships",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    username = table.Column<string>(type: "text", nullable: true),
                    display_name = table.Column<string>(type: "text", nullable: true),
                    role = table.Column<string>(type: "text", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_memberships", x => x.id);
                    table.ForeignKey(
                        name: "FK_memberships_branches_merchant_id_branch_id",
                        columns: x => new { x.merchant_id, x.branch_id },
                        principalSchema: "merchants",
                        principalTable: "branches",
                        principalColumns: new[] { "merchant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_memberships_merchants_merchant_id",
                        column: x => x.merchant_id,
                        principalSchema: "merchants",
                        principalTable: "merchants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "terminals",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_number = table.Column<string>(type: "text", nullable: false),
                    terminal_name = table.Column<string>(type: "text", nullable: false),
                    terminal_type = table.Column<string>(type: "text", nullable: false),
                    allowed_origins = table.Column<string[]>(type: "text[]", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    merchant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_terminals", x => x.id);
                    table.ForeignKey(
                        name: "FK_terminals_branches_merchant_id_branch_id",
                        columns: x => new { x.merchant_id, x.branch_id },
                        principalSchema: "merchants",
                        principalTable: "branches",
                        principalColumns: new[] { "merchant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_terminals_merchants_merchant_id",
                        column: x => x.merchant_id,
                        principalSchema: "merchants",
                        principalTable: "merchants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "document_objects",
                schema: "merchants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_document_objects", x => x.id);
                    table.ForeignKey(
                        name: "FK_document_objects_documents_id",
                        column: x => x.id,
                        principalSchema: "merchants",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "merchants",
                table: "categories",
                columns: new[] { "id", "active", "code", "description", "name", "parent_id", "sort_order", "version" },
                values: new object[,]
                {
                    { new Guid("03000300-0000-0000-0000-000000000001"), true, "CLOTHING", null, "پوشاک", null, 10, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000002"), true, "DIGITAL", null, "کالای دیجیتال", null, 20, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000003"), true, "HOME", null, "لوازم خانگی", null, 30, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000004"), true, "GROCERY", null, "سوپرمارکت", null, 40, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000005"), true, "BEAUTY", null, "آرایشی و بهداشتی", null, 50, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000006"), true, "HEALTH", null, "سلامت و درمان", null, 60, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000007"), true, "FOOD", null, "رستوران و کافه", null, 70, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000008"), true, "TRAVEL", null, "سفر و گردشگری", null, 80, 1L },
                    { new Guid("03000300-0000-0000-0000-000000000009"), true, "EDUCATION", null, "آموزش", null, 90, 1L },
                    { new Guid("03000300-0000-0000-0000-00000000000a"), true, "SERVICES", null, "خدمات", null, 100, 1L },
                    { new Guid("03000300-0000-0000-0000-00000000000b"), true, "OTHER", null, "سایر", null, 110, 1L }
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_accounts_merchant_id_created_at_id",
                schema: "merchants",
                table: "bank_accounts",
                columns: new[] { "merchant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_bank_accounts_merchant_id_iban",
                schema: "merchants",
                table: "bank_accounts",
                columns: new[] { "merchant_id", "iban" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_branches_merchant_id",
                schema: "merchants",
                table: "branches",
                column: "merchant_id",
                unique: true,
                filter: "is_main_branch");

            migrationBuilder.CreateIndex(
                name: "IX_branches_merchant_id_created_at_id",
                schema: "merchants",
                table: "branches",
                columns: new[] { "merchant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_categories_code",
                schema: "merchants",
                table: "categories",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_categories_parent_id",
                schema: "merchants",
                table: "categories",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "IX_contracts_merchant_id_contract_number_contract_version",
                schema: "merchants",
                table: "contracts",
                columns: new[] { "merchant_id", "contract_number", "contract_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contracts_merchant_id_created_at_id",
                schema: "merchants",
                table: "contracts",
                columns: new[] { "merchant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_documents_merchant_id_created_at_id",
                schema: "merchants",
                table: "documents",
                columns: new[] { "merchant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_documents_merchant_id_document_type_document_version",
                schema: "merchants",
                table: "documents",
                columns: new[] { "merchant_id", "document_type", "document_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_memberships_identity_id_status",
                schema: "merchants",
                table: "memberships",
                columns: new[] { "identity_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_memberships_merchant_id_branch_id",
                schema: "merchants",
                table: "memberships",
                columns: new[] { "merchant_id", "branch_id" });

            migrationBuilder.CreateIndex(
                name: "IX_memberships_merchant_id_created_at_id",
                schema: "merchants",
                table: "memberships",
                columns: new[] { "merchant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_memberships_merchant_id_identity_id",
                schema: "merchants",
                table: "memberships",
                columns: new[] { "merchant_id", "identity_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_merchants_merchant_number",
                schema: "merchants",
                table: "merchants",
                column: "merchant_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_merchants_status_created_at_id",
                schema: "merchants",
                table: "merchants",
                columns: new[] { "status", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_terminals_merchant_id_branch_id",
                schema: "merchants",
                table: "terminals",
                columns: new[] { "merchant_id", "branch_id" });

            migrationBuilder.CreateIndex(
                name: "IX_terminals_merchant_id_created_at_id",
                schema: "merchants",
                table: "terminals",
                columns: new[] { "merchant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_terminals_terminal_number",
                schema: "merchants",
                table: "terminals",
                column: "terminal_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_accounts",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "categories",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "contracts",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "document_objects",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "memberships",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "terminals",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "documents",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "branches",
                schema: "merchants");

            migrationBuilder.DropTable(
                name: "merchants",
                schema: "merchants");

            migrationBuilder.DropSequence(
                name: "contract_number",
                schema: "merchants");

            migrationBuilder.DropSequence(
                name: "merchant_number",
                schema: "merchants");

            migrationBuilder.DropSequence(
                name: "terminal_number",
                schema: "merchants");
        }
    }
}
