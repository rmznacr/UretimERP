using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Manufacturing.Migrations
{
    /// <inheritdoc />
    public partial class CatalogBomIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION manufacturing.protect_catalog_item_bom_units() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."BaseUnitId" IS DISTINCT FROM OLD."BaseUnitId" AND
                     (EXISTS (SELECT 1 FROM manufacturing."Boms" WHERE "ProductId" = OLD."Id") OR
                      EXISTS (SELECT 1 FROM manufacturing."BomLines" WHERE "ComponentItemId" = OLD."Id")) THEN
                    RAISE EXCEPTION 'An item used by a BOM cannot change base unit' USING ERRCODE = '23514';
                  END IF;
                  IF NEW."Kind" IS DISTINCT FROM OLD."Kind" AND
                     EXISTS (SELECT 1 FROM manufacturing."Boms" WHERE "ProductId" = OLD."Id") THEN
                    RAISE EXCEPTION 'A BOM product cannot change kind' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER catalog_item_bom_units BEFORE UPDATE ON catalog."Items"
                FOR EACH ROW EXECUTE FUNCTION manufacturing.protect_catalog_item_bom_units();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION manufacturing.protect_catalog_item_bom_units() CASCADE;");
        }
    }
}
