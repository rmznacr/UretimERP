using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Manufacturing.Migrations
{
    /// <inheritdoc />
    public partial class InitialBom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "manufacturing");

            migrationBuilder.CreateTable(
                name: "Boms",
                schema: "manufacturing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    BaseQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    BaseUnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Boms", x => x.Id);
                    table.CheckConstraint("CK_Boms_BaseQuantity", "\"BaseQuantity\" > 0");
                    table.CheckConstraint("CK_Boms_DefaultStatus", "NOT \"IsDefault\" OR \"Status\" = 'Released'");
                    table.CheckConstraint("CK_Boms_Version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "BomLines",
                schema: "manufacturing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ComponentItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChildBomId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BomLines", x => x.Id);
                    table.CheckConstraint("CK_BomLines_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_BomLines_Boms_BomId",
                        column: x => x.BomId,
                        principalSchema: "manufacturing",
                        principalTable: "Boms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BomLines_Boms_ChildBomId",
                        column: x => x.ChildBomId,
                        principalSchema: "manufacturing",
                        principalTable: "Boms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BomLines_BomId_Position",
                schema: "manufacturing",
                table: "BomLines",
                columns: new[] { "BomId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BomLines_ChildBomId",
                schema: "manufacturing",
                table: "BomLines",
                column: "ChildBomId");

            migrationBuilder.CreateIndex(
                name: "IX_BomLines_ComponentItemId",
                schema: "manufacturing",
                table: "BomLines",
                column: "ComponentItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Boms_Code_Version",
                schema: "manufacturing",
                table: "Boms",
                columns: new[] { "Code", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Boms_ProductId_Version",
                schema: "manufacturing",
                table: "Boms",
                columns: new[] { "ProductId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Boms_Status_ProductId",
                schema: "manufacturing",
                table: "Boms",
                columns: new[] { "Status", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "UX_Boms_OneDefaultReleased",
                schema: "manufacturing",
                table: "Boms",
                column: "ProductId",
                unique: true,
                filter: "\"IsDefault\" = true AND \"Status\" = 'Released'");

            migrationBuilder.AddForeignKey(name: "FK_Boms_Catalog_Product", schema: "manufacturing", table: "Boms", column: "ProductId",
                principalSchema: "catalog", principalTable: "Items", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Boms_Catalog_Unit", schema: "manufacturing", table: "Boms", column: "BaseUnitId",
                principalSchema: "catalog", principalTable: "Units", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_BomLines_Catalog_Component", schema: "manufacturing", table: "BomLines", column: "ComponentItemId",
                principalSchema: "catalog", principalTable: "Items", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_BomLines_Catalog_Unit", schema: "manufacturing", table: "BomLines", column: "UnitId",
                principalSchema: "catalog", principalTable: "Units", principalColumn: "Id", onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION manufacturing.reject_released_bom_line_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (TG_OP <> 'INSERT' AND EXISTS
                      (SELECT 1 FROM manufacturing."Boms" WHERE "Id" = OLD."BomId" AND "Status" <> 'Draft'))
                    OR (TG_OP <> 'DELETE' AND EXISTS
                      (SELECT 1 FROM manufacturing."Boms" WHERE "Id" = NEW."BomId" AND "Status" <> 'Draft')) THEN
                    RAISE EXCEPTION 'Released BOM lines are immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN COALESCE(NEW, OLD);
                END $$;
                CREATE TRIGGER bom_line_immutable BEFORE INSERT OR UPDATE OR DELETE ON manufacturing."BomLines"
                FOR EACH ROW EXECUTE FUNCTION manufacturing.reject_released_bom_line_change();
                """);
            migrationBuilder.Sql("""
                CREATE FUNCTION manufacturing.reject_released_bom_data_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF OLD."Status" <> 'Draft' AND
                     (NEW."ProductId", NEW."Code", NEW."Version", NEW."BaseQuantity", NEW."BaseUnitId") IS DISTINCT FROM
                     (OLD."ProductId", OLD."Code", OLD."Version", OLD."BaseQuantity", OLD."BaseUnitId") THEN
                    RAISE EXCEPTION 'Released BOM data is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER bom_data_immutable BEFORE UPDATE ON manufacturing."Boms"
                FOR EACH ROW EXECUTE FUNCTION manufacturing.reject_released_bom_data_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION manufacturing.reject_released_bom_data_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION manufacturing.reject_released_bom_line_change() CASCADE;");
            migrationBuilder.DropTable(
                name: "BomLines",
                schema: "manufacturing");

            migrationBuilder.DropTable(
                name: "Boms",
                schema: "manufacturing");
        }
    }
}
