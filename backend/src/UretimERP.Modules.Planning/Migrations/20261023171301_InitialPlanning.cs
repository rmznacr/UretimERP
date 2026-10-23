using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Planning.Migrations
{
    /// <inheritdoc />
    public partial class InitialPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "planning");

            migrationBuilder.CreateTable(
                name: "ItemPolicies",
                schema: "planning",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseLeadDays = table.Column<int>(type: "integer", nullable: true),
                    ProductionLeadDays = table.Column<int>(type: "integer", nullable: true),
                    PreferredSupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemPolicies", x => x.ItemId);
                    table.CheckConstraint("CK_ItemPolicies_LeadDays", "(\"PurchaseLeadDays\" IS NULL OR \"PurchaseLeadDays\" BETWEEN 0 AND 365) AND (\"ProductionLeadDays\" IS NULL OR \"ProductionLeadDays\" BETWEEN 0 AND 365)");
                });

            migrationBuilder.CreateTable(
                name: "Runs",
                schema: "planning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PoolWarehouses = table.Column<bool>(type: "boolean", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Runs", x => x.Id);
                    table.CheckConstraint("CK_PlanningRun_Horizon", "\"EndDate\" >= \"StartDate\"");
                });

            migrationBuilder.CreateTable(
                name: "Buckets",
                schema: "planning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanningRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    GrossRequirements = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    CoveredByReservations = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    AvailableInventory = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    ScheduledReceipts = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    NetRequirements = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    PlannedOrderReceipts = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    PlannedOrderReleases = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    ProjectedAvailable = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Buckets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Buckets_Runs_PlanningRunId",
                        column: x => x.PlanningRunId,
                        principalSchema: "planning",
                        principalTable: "Runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Recommendations",
                schema: "planning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanningRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: false),
                    NeedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReleaseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    BomId = table.Column<Guid>(type: "uuid", nullable: true),
                    BomCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    BomVersion = table.Column<int>(type: "integer", nullable: true),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    SupplierCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    PeggingJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recommendations", x => x.Id);
                    table.CheckConstraint("CK_Recommendation_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_Recommendations_Runs_PlanningRunId",
                        column: x => x.PlanningRunId,
                        principalSchema: "planning",
                        principalTable: "Runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Warnings",
                schema: "planning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanningRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Warnings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Warnings_Runs_PlanningRunId",
                        column: x => x.PlanningRunId,
                        principalSchema: "planning",
                        principalTable: "Runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Buckets_PlanningRunId_ItemId_WarehouseId_Date",
                schema: "planning",
                table: "Buckets",
                columns: new[] { "PlanningRunId", "ItemId", "WarehouseId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_PlanningRunId_ItemId",
                schema: "planning",
                table: "Recommendations",
                columns: new[] { "PlanningRunId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_Recommendations_PlanningRunId_Kind_NeedDate",
                schema: "planning",
                table: "Recommendations",
                columns: new[] { "PlanningRunId", "Kind", "NeedDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Runs_CreatedAtUtc",
                schema: "planning",
                table: "Runs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Runs_SourceHash",
                schema: "planning",
                table: "Runs",
                column: "SourceHash");

            migrationBuilder.CreateIndex(
                name: "IX_Warnings_PlanningRunId_Code",
                schema: "planning",
                table: "Warnings",
                columns: new[] { "PlanningRunId", "Code" });

            foreach (var (table, column, principal) in new[]
            {
                ("ItemPolicies", "ItemId", "Items"),
                ("ItemPolicies", "PreferredSupplierId", "Suppliers"),
                ("Buckets", "ItemId", "Items"),
                ("Buckets", "WarehouseId", "Warehouses"),
                ("Buckets", "UnitId", "Units"),
                ("Recommendations", "ItemId", "Items"),
                ("Recommendations", "WarehouseId", "Warehouses"),
                ("Recommendations", "UnitId", "Units"),
                ("Recommendations", "SupplierId", "Suppliers")
            })
            {
                migrationBuilder.AddForeignKey(name: $"FK_Planning_{table}_{column}", schema: "planning",
                    table: table, column: column, principalSchema: "catalog", principalTable: principal,
                    principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                if (column != "ItemId")
                    migrationBuilder.CreateIndex(name: $"IX_Planning_{table}_{column}", schema: "planning",
                        table: table, column: column);
            }

            migrationBuilder.Sql("""
                CREATE FUNCTION planning.reject_run_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  RAISE EXCEPTION 'Completed planning results are immutable' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER planning_runs_immutable BEFORE UPDATE OR DELETE ON planning."Runs"
                FOR EACH ROW EXECUTE FUNCTION planning.reject_run_change();
                CREATE TRIGGER planning_buckets_immutable BEFORE UPDATE OR DELETE ON planning."Buckets"
                FOR EACH ROW EXECUTE FUNCTION planning.reject_run_change();
                CREATE TRIGGER planning_recommendations_immutable BEFORE UPDATE OR DELETE ON planning."Recommendations"
                FOR EACH ROW EXECUTE FUNCTION planning.reject_run_change();
                CREATE TRIGGER planning_warnings_immutable BEFORE UPDATE OR DELETE ON planning."Warnings"
                FOR EACH ROW EXECUTE FUNCTION planning.reject_run_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION planning.reject_run_change() CASCADE;");
            migrationBuilder.DropTable(
                name: "Buckets",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "ItemPolicies",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "Recommendations",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "Warnings",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "Runs",
                schema: "planning");
        }
    }
}
