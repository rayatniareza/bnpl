using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class MerchantAuthentication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "merchant",
                schema: "identity",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_single_context",
                schema: "identity",
                table: "users",
                sql: "NOT (admin AND merchant)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_users_single_context",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "merchant",
                schema: "identity",
                table: "users");
        }
    }
}
