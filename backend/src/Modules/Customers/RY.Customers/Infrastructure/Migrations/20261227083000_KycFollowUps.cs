using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Customers.Infrastructure.Migrations;

[DbContext(typeof(CustomersDbContext))]
[Migration("20261227083000_KycFollowUps")]
internal sealed class KycFollowUps : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint("AK_kyc_applications_id_customer_id", "kyc_applications",
            new[] { "id", "customer_id" }, schema: "customers");
        migrationBuilder.CreateTable("kyc_follow_ups", schema: "customers", columns: table => new
        {
            tracking_reference = table.Column<Guid>(type: "uuid", nullable: false),
            application_id = table.Column<Guid>(type: "uuid", nullable: false),
            customer_id = table.Column<Guid>(type: "uuid", nullable: false),
            version = table.Column<int>(type: "integer", nullable: false),
            created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_kyc_follow_ups", x => x.tracking_reference);
            table.CheckConstraint("ck_kyc_follow_ups_version", "version > 0");
            table.ForeignKey("FK_kyc_follow_ups_kyc_applications_application_id_customer_id",
                x => new { x.application_id, x.customer_id }, principalSchema: "customers", principalTable: "kyc_applications",
                principalColumns: new[] { "id", "customer_id" }, onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_kyc_follow_ups_application_id_customer_id", "kyc_follow_ups",
            new[] { "application_id", "customer_id" }, schema: "customers", unique: true, filter: "resolved_at IS NULL");
        migrationBuilder.CreateIndex("IX_kyc_follow_ups_application_id_customer_id_created_at", "kyc_follow_ups",
            new[] { "application_id", "customer_id", "created_at" }, schema: "customers");
        migrationBuilder.CreateIndex("IX_kyc_follow_ups_customer_id_created_at", "kyc_follow_ups",
            new[] { "customer_id", "created_at" }, schema: "customers");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("kyc_follow_ups", schema: "customers");
        migrationBuilder.DropUniqueConstraint("AK_kyc_applications_id_customer_id", "kyc_applications", schema: "customers");
    }
}
