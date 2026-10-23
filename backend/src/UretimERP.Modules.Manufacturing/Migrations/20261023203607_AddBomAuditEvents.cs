using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UretimERP.Modules.Manufacturing.Migrations
{
    /// <inheritdoc />
    public partial class AddBomAuditEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BomAuditEvents",
                schema: "manufacturing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BomAuditEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BomAuditEvents_Boms_BomId",
                        column: x => x.BomId,
                        principalSchema: "manufacturing",
                        principalTable: "Boms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BomAuditEvents_BomId_OccurredAtUtc",
                schema: "manufacturing",
                table: "BomAuditEvents",
                columns: new[] { "BomId", "OccurredAtUtc" });

            migrationBuilder.Sql("""
                CREATE FUNCTION manufacturing.reject_audit_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'BOM audit is append-only' USING ERRCODE = '23514';
                END $$;
                CREATE TRIGGER reject_bom_audit_change BEFORE UPDATE OR DELETE ON manufacturing."BomAuditEvents"
                    FOR EACH ROW EXECUTE FUNCTION manufacturing.reject_audit_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BomAuditEvents",
                schema: "manufacturing");
            migrationBuilder.Sql("DROP FUNCTION manufacturing.reject_audit_change()");
        }
    }
}
