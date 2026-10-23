using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Sales.Migrations
{
    /// <inheritdoc />
    public partial class InitialSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sales");

            migrationBuilder.CreateTable(
                name: "Customers",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CompanyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContactName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    Phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Orders",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CustomerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OrderDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpectedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(28,4)", precision: 28, scale: 4, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Orders", x => x.Id);
                    table.CheckConstraint("CK_Sales_Total", "\"TotalAmount\" >= 0");
                    table.ForeignKey(
                        name: "FK_Orders_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalSchema: "sales",
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Events",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SalesOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ShipmentReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    InventoryOperationIdsJson = table.Column<string>(type: "jsonb", nullable: false),
                    ResultJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Events_Orders_SalesOrderId",
                        column: x => x.SalesOrderId,
                        principalSchema: "sales",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Lines",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SalesOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    AllocatedQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    ShippedQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    LineTotal = table.Column<decimal>(type: "numeric(28,4)", precision: 28, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lines", x => x.Id);
                    table.CheckConstraint("CK_SalesLine_Amounts", "\"Quantity\" > 0 AND \"AllocatedQuantity\" >= 0 AND \"AllocatedQuantity\" <= \"Quantity\" AND \"ShippedQuantity\" >= 0 AND \"ShippedQuantity\" <= \"AllocatedQuantity\" AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0");
                    table.ForeignKey(
                        name: "FK_Lines_Orders_SalesOrderId",
                        column: x => x.SalesOrderId,
                        principalSchema: "sales",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Allocations",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SalesLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryReservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    ConsumedQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    Released = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Allocations", x => x.Id);
                    table.CheckConstraint("CK_Allocation_Quantity", "\"Quantity\" > 0 AND \"ConsumedQuantity\" >= 0 AND \"ConsumedQuantity\" <= \"Quantity\"");
                    table.ForeignKey(
                        name: "FK_Allocations_Lines_SalesLineId",
                        column: x => x.SalesLineId,
                        principalSchema: "sales",
                        principalTable: "Lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Allocations_InventoryReservationId",
                schema: "sales",
                table: "Allocations",
                column: "InventoryReservationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Allocations_SalesLineId",
                schema: "sales",
                table: "Allocations",
                column: "SalesLineId");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_Code",
                schema: "sales",
                table: "Customers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_IdempotencyKey",
                schema: "sales",
                table: "Events",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_SalesOrderId_OccurredAtUtc",
                schema: "sales",
                table: "Events",
                columns: new[] { "SalesOrderId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_ShipmentReference",
                schema: "sales",
                table: "Events",
                column: "ShipmentReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Lines_ItemId",
                schema: "sales",
                table: "Lines",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Lines_SalesOrderId_Position",
                schema: "sales",
                table: "Lines",
                columns: new[] { "SalesOrderId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CustomerId",
                schema: "sales",
                table: "Orders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Number",
                schema: "sales",
                table: "Orders",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status_OrderDate",
                schema: "sales",
                table: "Orders",
                columns: new[] { "Status", "OrderDate" });

            foreach (var (table, column, principalTable) in new[]
            {
                ("Orders", "WarehouseId", "Warehouses"),
                ("Lines", "ItemId", "Items"),
                ("Lines", "UnitId", "Units")
            })
            {
                migrationBuilder.AddForeignKey(name: $"FK_Sales_{table}_{column}", schema: "sales",
                    table: table, column: column, principalSchema: "catalog", principalTable: principalTable,
                    principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                if (column is "WarehouseId" or "UnitId")
                    migrationBuilder.CreateIndex(name: $"IX_Sales_{table}_{column}", schema: "sales",
                        table: table, column: column);
            }
            migrationBuilder.AddForeignKey(name: "FK_Sales_Allocations_InventoryReservationId", schema: "sales",
                table: "Allocations", column: "InventoryReservationId", principalSchema: "inventory",
                principalTable: "Reservations", principalColumn: "Id", onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION sales.reject_event_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  RAISE EXCEPTION 'Sales history is immutable' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER sales_events_immutable BEFORE UPDATE OR DELETE ON sales."Events"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_event_change();
                CREATE FUNCTION sales.reject_line_snapshot_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (NEW."SalesOrderId", NEW."Position", NEW."ItemId", NEW."Sku", NEW."UnitId", NEW."UnitCode",
                      NEW."Quantity", NEW."UnitPrice", NEW."LineTotal") IS DISTINCT FROM
                     (OLD."SalesOrderId", OLD."Position", OLD."ItemId", OLD."Sku", OLD."UnitId", OLD."UnitCode",
                      OLD."Quantity", OLD."UnitPrice", OLD."LineTotal") THEN
                    RAISE EXCEPTION 'Sales line snapshot is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER sales_line_snapshot_immutable BEFORE UPDATE ON sales."Lines"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_line_snapshot_change();
                CREATE TRIGGER sales_line_no_delete BEFORE DELETE ON sales."Lines"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_event_change();
                CREATE FUNCTION sales.reject_order_snapshot_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (NEW."Number", NEW."CustomerId", NEW."CustomerCode", NEW."CustomerName", NEW."OrderDate",
                      NEW."ExpectedDate", NEW."WarehouseId", NEW."WarehouseCode", NEW."Currency", NEW."TotalAmount",
                      NEW."Description", NEW."CreatedByUserId", NEW."CreatedAtUtc") IS DISTINCT FROM
                     (OLD."Number", OLD."CustomerId", OLD."CustomerCode", OLD."CustomerName", OLD."OrderDate",
                      OLD."ExpectedDate", OLD."WarehouseId", OLD."WarehouseCode", OLD."Currency", OLD."TotalAmount",
                      OLD."Description", OLD."CreatedByUserId", OLD."CreatedAtUtc") THEN
                    RAISE EXCEPTION 'Sales order snapshot is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER sales_order_snapshot_immutable BEFORE UPDATE ON sales."Orders"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_order_snapshot_change();
                CREATE FUNCTION sales.reject_allocation_snapshot_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (NEW."SalesLineId", NEW."InventoryReservationId", NEW."Quantity", NEW."CreatedAtUtc") IS DISTINCT FROM
                     (OLD."SalesLineId", OLD."InventoryReservationId", OLD."Quantity", OLD."CreatedAtUtc") THEN
                    RAISE EXCEPTION 'Sales allocation snapshot is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER sales_allocation_snapshot_immutable BEFORE UPDATE ON sales."Allocations"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_allocation_snapshot_change();
                CREATE TRIGGER sales_allocation_no_delete BEFORE DELETE ON sales."Allocations"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_event_change();
                CREATE TRIGGER sales_order_no_delete BEFORE DELETE ON sales."Orders"
                FOR EACH ROW EXECUTE FUNCTION sales.reject_event_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION sales.reject_allocation_snapshot_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION sales.reject_order_snapshot_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION sales.reject_line_snapshot_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION sales.reject_event_change() CASCADE;");
            migrationBuilder.DropTable(
                name: "Allocations",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "Events",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "Lines",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "Orders",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "Customers",
                schema: "sales");
        }
    }
}
