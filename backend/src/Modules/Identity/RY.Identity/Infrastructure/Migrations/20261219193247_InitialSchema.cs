using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RY.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema("identity");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve the module's migration history on rollback.
        }
    }
}
