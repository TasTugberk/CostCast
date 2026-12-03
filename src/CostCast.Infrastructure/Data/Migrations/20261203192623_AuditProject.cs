using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditProject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ProjectId",
                table: "AuditEntries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RevNumber",
                table: "AuditEntries",
                type: "integer",
                nullable: true);

            // Existing entries: link them to their project (and Rev number) where the record had an id.
            migrationBuilder.Sql("""
                UPDATE "AuditEntries" SET "ProjectId" = "EntityId" WHERE "Entity" = 'Project' AND "EntityId" IN (SELECT "Id" FROM "Projects");
                UPDATE "AuditEntries" a SET "ProjectId" = r."ProjectId", "RevNumber" = r."Number" FROM "Revs" r WHERE a."Entity" = 'Rev' AND a."EntityId" = r."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_ProjectId_At",
                table: "AuditEntries",
                columns: new[] { "ProjectId", "At" });

            migrationBuilder.AddForeignKey(
                name: "FK_AuditEntries_Projects_ProjectId",
                table: "AuditEntries",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AuditEntries_Projects_ProjectId",
                table: "AuditEntries");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_ProjectId_At",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "RevNumber",
                table: "AuditEntries");
        }
    }
}
