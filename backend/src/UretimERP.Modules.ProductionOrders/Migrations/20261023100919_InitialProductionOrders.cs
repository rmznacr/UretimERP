using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.ProductionOrders.Migrations
{
    /// <inheritdoc />
    public partial class InitialProductionOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "production");

            migrationBuilder.CreateTable(
                name: "Orders",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductSku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProductUnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductUnitCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    BomId = table.Column<Guid>(type: "uuid", nullable: false),
                    BomCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BomVersion = table.Column<int>(type: "integer", nullable: false),
                    BomBaseQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    PlannedQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    ProducedQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    SourceWarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceWarehouseCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetWarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetWarehouseCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PlannedStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PlannedEndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ActualStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ActualEndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Orders", x => x.Id);
                    table.CheckConstraint("CK_Orders_Quantity", "\"PlannedQuantity\" > 0 AND \"ProducedQuantity\" >= 0 AND \"ProducedQuantity\" <= \"PlannedQuantity\"");
                });

            migrationBuilder.CreateTable(
                name: "Events",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ResultJson = table.Column<string>(type: "jsonb", nullable: false),
                    OutputQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: true),
                    InventoryOperationIdsJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Events_Orders_ProductionOrderId",
                        column: x => x.ProductionOrderId,
                        principalSchema: "production",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Materials",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    QuantityPerBom = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Materials", x => x.Id);
                    table.CheckConstraint("CK_Materials_Quantity", "\"QuantityPerBom\" > 0");
                    table.ForeignKey(
                        name: "FK_Materials_Orders_ProductionOrderId",
                        column: x => x.ProductionOrderId,
                        principalSchema: "production",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reservations",
                schema: "production",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequiredQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    InventoryReservationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reservations", x => x.Id);
                    table.CheckConstraint("CK_ProductionReservations_Quantity", "\"RequiredQuantity\" > 0");
                    table.ForeignKey(
                        name: "FK_Reservations_Orders_ProductionOrderId",
                        column: x => x.ProductionOrderId,
                        principalSchema: "production",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Events_IdempotencyKey",
                schema: "production",
                table: "Events",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_ProductionOrderId_OccurredAtUtc",
                schema: "production",
                table: "Events",
                columns: new[] { "ProductionOrderId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Materials_ProductionOrderId_Position",
                schema: "production",
                table: "Materials",
                columns: new[] { "ProductionOrderId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Number",
                schema: "production",
                table: "Orders",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_ProductId",
                schema: "production",
                table: "Orders",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status_PlannedStartUtc",
                schema: "production",
                table: "Orders",
                columns: new[] { "Status", "PlannedStartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_InventoryReservationId",
                schema: "production",
                table: "Reservations",
                column: "InventoryReservationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_ProductionOrderId_ItemId",
                schema: "production",
                table: "Reservations",
                columns: new[] { "ProductionOrderId", "ItemId" },
                unique: true);

            foreach (var (table, column, principalSchema, principalTable) in new[]
            {
                ("Orders", "ProductId", "catalog", "Items"),
                ("Orders", "ProductUnitId", "catalog", "Units"),
                ("Orders", "BomId", "manufacturing", "Boms"),
                ("Orders", "SourceWarehouseId", "catalog", "Warehouses"),
                ("Orders", "TargetWarehouseId", "catalog", "Warehouses"),
                ("Materials", "ItemId", "catalog", "Items"),
                ("Materials", "UnitId", "catalog", "Units"),
                ("Reservations", "ItemId", "catalog", "Items"),
                ("Reservations", "UnitId", "catalog", "Units"),
                ("Reservations", "InventoryReservationId", "inventory", "Reservations")
            })
            {
                migrationBuilder.AddForeignKey(name: $"FK_Production_{table}_{column}", schema: "production",
                    table: table, column: column, principalSchema: principalSchema, principalTable: principalTable,
                    principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                if (table != "Orders" || column is not ("ProductId" or "BomId"))
                    migrationBuilder.CreateIndex(name: $"IX_Production_{table}_{column}", schema: "production",
                        table: table, column: column);
            }

            migrationBuilder.Sql("""
                CREATE FUNCTION production.reject_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  RAISE EXCEPTION 'Production snapshot and history are immutable' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER production_materials_immutable BEFORE UPDATE OR DELETE ON production."Materials"
                FOR EACH ROW EXECUTE FUNCTION production.reject_history_change();
                CREATE TRIGGER production_reservations_immutable BEFORE UPDATE OR DELETE ON production."Reservations"
                FOR EACH ROW EXECUTE FUNCTION production.reject_history_change();
                CREATE TRIGGER production_events_immutable BEFORE UPDATE OR DELETE ON production."Events"
                FOR EACH ROW EXECUTE FUNCTION production.reject_history_change();
                CREATE FUNCTION production.reject_order_snapshot_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (NEW."Number", NEW."ProductId", NEW."ProductSku", NEW."ProductUnitId", NEW."ProductUnitCode",
                      NEW."BomId", NEW."BomCode", NEW."BomVersion", NEW."BomBaseQuantity", NEW."PlannedQuantity",
                      NEW."SourceWarehouseId", NEW."SourceWarehouseCode", NEW."TargetWarehouseId", NEW."TargetWarehouseCode",
                      NEW."PlannedStartUtc", NEW."PlannedEndUtc", NEW."Description", NEW."CreatedByUserId", NEW."CreatedAtUtc")
                     IS DISTINCT FROM
                     (OLD."Number", OLD."ProductId", OLD."ProductSku", OLD."ProductUnitId", OLD."ProductUnitCode",
                      OLD."BomId", OLD."BomCode", OLD."BomVersion", OLD."BomBaseQuantity", OLD."PlannedQuantity",
                      OLD."SourceWarehouseId", OLD."SourceWarehouseCode", OLD."TargetWarehouseId", OLD."TargetWarehouseCode",
                      OLD."PlannedStartUtc", OLD."PlannedEndUtc", OLD."Description", OLD."CreatedByUserId", OLD."CreatedAtUtc") THEN
                    RAISE EXCEPTION 'Production order snapshot is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER production_order_snapshot_immutable BEFORE UPDATE ON production."Orders"
                FOR EACH ROW EXECUTE FUNCTION production.reject_order_snapshot_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION production.reject_order_snapshot_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION production.reject_history_change() CASCADE;");
            migrationBuilder.DropTable(
                name: "Events",
                schema: "production");

            migrationBuilder.DropTable(
                name: "Materials",
                schema: "production");

            migrationBuilder.DropTable(
                name: "Reservations",
                schema: "production");

            migrationBuilder.DropTable(
                name: "Orders",
                schema: "production");
        }
    }
}
