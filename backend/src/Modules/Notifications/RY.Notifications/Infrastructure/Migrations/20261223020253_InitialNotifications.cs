using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Notifications.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.CreateTable(
                name: "inbox",
                schema: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    audience = table.Column<string>(type: "text", nullable: false),
                    recipient = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_inbox_audience_recipient_created_at_utc",
                schema: "notifications",
                table: "inbox",
                columns: new[] { "audience", "recipient", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_inbox_audience_recipient_kind_reference",
                schema: "notifications",
                table: "inbox",
                columns: new[] { "audience", "recipient", "kind", "reference" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inbox",
                schema: "notifications");
        }
    }
}
