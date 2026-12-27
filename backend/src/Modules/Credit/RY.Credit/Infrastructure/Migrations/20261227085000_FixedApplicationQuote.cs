using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Credit.Infrastructure.Migrations;

[DbContext(typeof(CreditDbContext))]
[Migration("20261227085000_FixedApplicationQuote")]
internal sealed class FixedApplicationQuote : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<bool>(
        name: "requires_maximum_eligible_amount", schema: "credit", table: "applications", type: "boolean",
        nullable: false, defaultValue: false);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(
        name: "requires_maximum_eligible_amount", schema: "credit", table: "applications");
}
