using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InitialInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inventory");

            migrationBuilder.CreateTable(
                name: "Balances",
                schema: "inventory",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    OnHand = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    Reserved = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Balances", x => new { x.ItemId, x.WarehouseId });
                    table.CheckConstraint("CK_Balances_Nonnegative", "\"OnHand\" >= 0 AND \"Reserved\" >= 0 AND \"Reserved\" <= \"OnHand\"");
                });

            migrationBuilder.CreateTable(
                name: "Operations",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ResultJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReversesOperationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReservationId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Operations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Operations_Operations_ReversesOperationId",
                        column: x => x.ReversesOperationId,
                        principalSchema: "inventory",
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reservations",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    Remaining = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reservations", x => x.Id);
                    table.CheckConstraint("CK_Reservations_Amounts", "\"Quantity\" > 0 AND \"Remaining\" >= 0 AND \"Remaining\" <= \"Quantity\"");
                });

            migrationBuilder.CreateTable(
                name: "Entries",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SourceReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReversesEntryId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Entries", x => x.Id);
                    table.CheckConstraint("CK_Entries_Nonzero", "\"QuantityDelta\" <> 0");
                    table.ForeignKey(
                        name: "FK_Entries_Entries_ReversesEntryId",
                        column: x => x.ReversesEntryId,
                        principalSchema: "inventory",
                        principalTable: "Entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Entries_Operations_OperationId",
                        column: x => x.OperationId,
                        principalSchema: "inventory",
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReservationEvents",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationEvents", x => x.Id);
                    table.CheckConstraint("CK_ReservationEvents_Nonzero", "\"QuantityDelta\" <> 0");
                    table.ForeignKey(
                        name: "FK_ReservationEvents_Operations_OperationId",
                        column: x => x.OperationId,
                        principalSchema: "inventory",
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReservationEvents_Reservations_ReservationId",
                        column: x => x.ReservationId,
                        principalSchema: "inventory",
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Balances_WarehouseId",
                schema: "inventory",
                table: "Balances",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_Entries_ItemId_WarehouseId_OccurredAtUtc",
                schema: "inventory",
                table: "Entries",
                columns: new[] { "ItemId", "WarehouseId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Entries_OperationId_Sequence",
                schema: "inventory",
                table: "Entries",
                columns: new[] { "OperationId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Entries_ReversesEntryId",
                schema: "inventory",
                table: "Entries",
                column: "ReversesEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_Operations_IdempotencyKey",
                schema: "inventory",
                table: "Operations",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Operations_ReservationId",
                schema: "inventory",
                table: "Operations",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_Operations_ReversesOperationId",
                schema: "inventory",
                table: "Operations",
                column: "ReversesOperationId",
                unique: true,
                filter: "\"ReversesOperationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationEvents_OperationId",
                schema: "inventory",
                table: "ReservationEvents",
                column: "OperationId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationEvents_ReservationId",
                schema: "inventory",
                table: "ReservationEvents",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_ItemId_WarehouseId_Status",
                schema: "inventory",
                table: "Reservations",
                columns: new[] { "ItemId", "WarehouseId", "Status" });

            foreach (var (table, column, principal) in new[]
            {
                ("Balances", "ItemId", "Items"), ("Balances", "WarehouseId", "Warehouses"),
                ("Entries", "ItemId", "Items"), ("Entries", "WarehouseId", "Warehouses"), ("Entries", "UnitId", "Units"),
                ("Reservations", "ItemId", "Items"), ("Reservations", "WarehouseId", "Warehouses"), ("Reservations", "UnitId", "Units")
            })
                migrationBuilder.AddForeignKey(name: $"FK_{table}_Catalog_{column}", schema: "inventory", table: table,
                    column: column, principalSchema: "catalog", principalTable: principal, principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION inventory.reject_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  RAISE EXCEPTION 'Inventory history is append-only' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER entries_append_only BEFORE UPDATE OR DELETE ON inventory."Entries"
                FOR EACH ROW EXECUTE FUNCTION inventory.reject_history_change();
                CREATE TRIGGER reservation_events_append_only BEFORE UPDATE OR DELETE ON inventory."ReservationEvents"
                FOR EACH ROW EXECUTE FUNCTION inventory.reject_history_change();
                CREATE TRIGGER operations_append_only BEFORE UPDATE OR DELETE ON inventory."Operations"
                FOR EACH ROW EXECUTE FUNCTION inventory.reject_history_change();
                """);
            migrationBuilder.Sql("""
                CREATE FUNCTION inventory.reject_stock_unit_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."BaseUnitId" IS DISTINCT FROM OLD."BaseUnitId" AND
                     (EXISTS (SELECT 1 FROM inventory."Balances" WHERE "ItemId" = OLD."Id") OR
                      EXISTS (SELECT 1 FROM inventory."Entries" WHERE "ItemId" = OLD."Id") OR
                      EXISTS (SELECT 1 FROM inventory."Reservations" WHERE "ItemId" = OLD."Id")) THEN
                    RAISE EXCEPTION 'Item base unit has inventory history' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER inventory_item_unit_immutable BEFORE UPDATE OF "BaseUnitId" ON catalog."Items"
                FOR EACH ROW EXECUTE FUNCTION inventory.reject_stock_unit_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER inventory_item_unit_immutable ON catalog.\"Items\";");
            migrationBuilder.Sql("DROP FUNCTION inventory.reject_stock_unit_change();");
            migrationBuilder.Sql("DROP FUNCTION inventory.reject_history_change() CASCADE;");
            migrationBuilder.DropTable(
                name: "Balances",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "Entries",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "ReservationEvents",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "Operations",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "Reservations",
                schema: "inventory");
        }
    }
}
