using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Identity.Infrastructure.Migrations;

[DbContext(typeof(IdentityDbContext))]
[Migration("20261229103500_OtpSendBudget")]
internal sealed class OtpSendBudget : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "pending_submission", schema: "identity", table: "otp_challenges",
            type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.CreateIndex(name: "ix_otp_challenges_created_at", schema: "identity", table: "otp_challenges", column: "created_at");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "ix_otp_challenges_created_at", schema: "identity", table: "otp_challenges");
        migrationBuilder.DropColumn(name: "pending_submission", schema: "identity", table: "otp_challenges");
    }
}
