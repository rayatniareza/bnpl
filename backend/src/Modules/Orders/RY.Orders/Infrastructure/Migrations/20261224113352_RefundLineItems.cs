using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Orders.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class RefundLineItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "items_json",
                schema: "orders",
                table: "refunds",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "items_json",
                schema: "orders",
                table: "refunds");
        }
    }
}
