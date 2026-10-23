using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Catalog.Migrations
{
    /// <inheritdoc />
    public partial class AddItemAuditEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ItemAuditEvents",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemAuditEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItemAuditEvents_Items_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "catalog",
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ItemAuditEvents_ItemId_OccurredAtUtc",
                schema: "catalog",
                table: "ItemAuditEvents",
                columns: new[] { "ItemId", "OccurredAtUtc" });

            migrationBuilder.Sql("""
                CREATE FUNCTION catalog.reject_audit_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Catalog audit is append-only' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER reject_item_audit_change BEFORE UPDATE OR DELETE ON catalog."ItemAuditEvents"
                    FOR EACH ROW EXECUTE FUNCTION catalog.reject_audit_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ItemAuditEvents",
                schema: "catalog");
            migrationBuilder.Sql("DROP FUNCTION catalog.reject_audit_change()");
        }
    }
}
