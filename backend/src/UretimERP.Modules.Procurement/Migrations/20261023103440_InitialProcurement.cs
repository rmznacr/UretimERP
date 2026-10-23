using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class InitialProcurement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "procurement");

            migrationBuilder.CreateTable(
                name: "Orders",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SupplierName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.CheckConstraint("CK_Purchase_Total", "\"TotalAmount\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "Events",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReceiptReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    InventoryOperationIdsJson = table.Column<string>(type: "jsonb", nullable: false),
                    ResultJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Events_Orders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalSchema: "procurement",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Lines",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    LineTotal = table.Column<decimal>(type: "numeric(28,4)", precision: 28, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lines", x => x.Id);
                    table.CheckConstraint("CK_PurchaseLine_Amounts", "\"Quantity\" > 0 AND \"ReceivedQuantity\" >= 0 AND \"ReceivedQuantity\" <= \"Quantity\" AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0");
                    table.ForeignKey(
                        name: "FK_Lines_Orders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalSchema: "procurement",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Events_IdempotencyKey",
                schema: "procurement",
                table: "Events",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_PurchaseOrderId_OccurredAtUtc",
                schema: "procurement",
                table: "Events",
                columns: new[] { "PurchaseOrderId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_ReceiptReference",
                schema: "procurement",
                table: "Events",
                column: "ReceiptReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Lines_ItemId",
                schema: "procurement",
                table: "Lines",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Lines_PurchaseOrderId_Position",
                schema: "procurement",
                table: "Lines",
                columns: new[] { "PurchaseOrderId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Number",
                schema: "procurement",
                table: "Orders",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status_OrderDate",
                schema: "procurement",
                table: "Orders",
                columns: new[] { "Status", "OrderDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_SupplierId",
                schema: "procurement",
                table: "Orders",
                column: "SupplierId");

            foreach (var (table, column, principalTable) in new[]
            {
                ("Orders", "SupplierId", "Suppliers"),
                ("Orders", "WarehouseId", "Warehouses"),
                ("Lines", "ItemId", "Items"),
                ("Lines", "UnitId", "Units")
            })
            {
                migrationBuilder.AddForeignKey(name: $"FK_Procurement_{table}_{column}", schema: "procurement",
                    table: table, column: column, principalSchema: "catalog", principalTable: principalTable,
                    principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                if (column is "WarehouseId" or "UnitId")
                    migrationBuilder.CreateIndex(name: $"IX_Procurement_{table}_{column}", schema: "procurement",
                        table: table, column: column);
            }

            migrationBuilder.Sql("""
                CREATE FUNCTION procurement.reject_event_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  RAISE EXCEPTION 'Purchase history is immutable' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER procurement_events_immutable BEFORE UPDATE OR DELETE ON procurement."Events"
                FOR EACH ROW EXECUTE FUNCTION procurement.reject_event_change();
                CREATE FUNCTION procurement.reject_line_snapshot_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (NEW."PurchaseOrderId", NEW."Position", NEW."ItemId", NEW."Sku", NEW."UnitId", NEW."UnitCode",
                      NEW."Quantity", NEW."UnitPrice", NEW."LineTotal") IS DISTINCT FROM
                     (OLD."PurchaseOrderId", OLD."Position", OLD."ItemId", OLD."Sku", OLD."UnitId", OLD."UnitCode",
                      OLD."Quantity", OLD."UnitPrice", OLD."LineTotal") THEN
                    RAISE EXCEPTION 'Purchase line snapshot is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER procurement_line_snapshot_immutable BEFORE UPDATE ON procurement."Lines"
                FOR EACH ROW EXECUTE FUNCTION procurement.reject_line_snapshot_change();
                CREATE TRIGGER procurement_line_no_delete BEFORE DELETE ON procurement."Lines"
                FOR EACH ROW EXECUTE FUNCTION procurement.reject_event_change();
                CREATE FUNCTION procurement.reject_order_snapshot_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF (NEW."Number", NEW."SupplierId", NEW."SupplierCode", NEW."SupplierName", NEW."OrderDate",
                      NEW."ExpectedDate", NEW."WarehouseId", NEW."WarehouseCode", NEW."Currency", NEW."TotalAmount",
                      NEW."Description", NEW."CreatedByUserId", NEW."CreatedAtUtc") IS DISTINCT FROM
                     (OLD."Number", OLD."SupplierId", OLD."SupplierCode", OLD."SupplierName", OLD."OrderDate",
                      OLD."ExpectedDate", OLD."WarehouseId", OLD."WarehouseCode", OLD."Currency", OLD."TotalAmount",
                      OLD."Description", OLD."CreatedByUserId", OLD."CreatedAtUtc") THEN
                    RAISE EXCEPTION 'Purchase order snapshot is immutable' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER procurement_order_snapshot_immutable BEFORE UPDATE ON procurement."Orders"
                FOR EACH ROW EXECUTE FUNCTION procurement.reject_order_snapshot_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION procurement.reject_order_snapshot_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION procurement.reject_line_snapshot_change() CASCADE;");
            migrationBuilder.Sql("DROP FUNCTION procurement.reject_event_change() CASCADE;");
            migrationBuilder.DropTable(
                name: "Events",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "Lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "Orders",
                schema: "procurement");
        }
    }
}
