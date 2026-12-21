using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RY.Products.Infrastructure.Migrations;

[DbContext(typeof(ProductsDbContext))]
[Migration("20261220195000_InitialProducts")]
internal sealed class InitialProducts : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE products.catalog (
            id uuid PRIMARY KEY,
            code varchar(40) NOT NULL UNIQUE,
            revision integer NOT NULL CHECK (revision > 0),
            version_ids uuid[] NOT NULL,
            record jsonb NOT NULL CHECK (jsonb_typeof(record) = 'object')
        );
        CREATE INDEX ix_catalog_version_ids ON products.catalog USING gin (version_ids);
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("DROP TABLE products.catalog;");
}
