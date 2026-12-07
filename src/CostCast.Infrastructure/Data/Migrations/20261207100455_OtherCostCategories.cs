using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Diğer gider kategorileri. Every existing other cost line gets a category: a line named like a category
    /// ("Seyahat", "Hizmet alımı" …) goes to it and its name is cleared; any other line goes to "Diğer" and keeps its
    /// name as the description. Prices do not change, so no offer changes.
    /// </summary>
    public partial class OtherCostCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OtherCostCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OtherCostCategories", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "OtherCostCategories",
                columns: new[] { "Id", "Active", "Name", "SortOrder" },
                values: new object[,]
                {
                    { 1, true, "Seyahat", 1 },
                    { 2, true, "Demirbaş", 2 },
                    { 3, true, "Donanım", 3 },
                    { 4, true, "Yazılım lisansı", 4 },
                    { 5, true, "Hizmet alımı", 5 },
                    { 6, true, "Sarf malzemesi", 6 },
                    { 7, true, "Diğer", 7 }
                });

            // Every existing line starts in "Diğer" (7) …
            migrationBuilder.AddColumn<int>(
                name: "CategoryId",
                table: "OtherCostLines",
                type: "integer",
                nullable: false,
                defaultValue: 7);
            migrationBuilder.Sql("ALTER TABLE \"OtherCostLines\" ALTER COLUMN \"CategoryId\" DROP DEFAULT;");
            // … unless it is named like a category: then it moves there and the name (now the description) is cleared.
            migrationBuilder.Sql(@"UPDATE ""OtherCostLines"" o SET ""CategoryId"" = c.""Id"", ""Name"" = ''
FROM ""OtherCostCategories"" c WHERE lower(btrim(o.""Name"")) = lower(c.""Name"");");

            migrationBuilder.CreateIndex(
                name: "IX_OtherCostLines_CategoryId",
                table: "OtherCostLines",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_OtherCostCategories_Name",
                table: "OtherCostCategories",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_OtherCostLines_OtherCostCategories_CategoryId",
                table: "OtherCostLines",
                column: "CategoryId",
                principalTable: "OtherCostCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Lines without a description get their category's name back (the old versions require a name).
            migrationBuilder.Sql(@"UPDATE ""OtherCostLines"" o SET ""Name"" = c.""Name""
FROM ""OtherCostCategories"" c WHERE o.""CategoryId"" = c.""Id"" AND btrim(o.""Name"") = '';");

            migrationBuilder.DropForeignKey(
                name: "FK_OtherCostLines_OtherCostCategories_CategoryId",
                table: "OtherCostLines");

            migrationBuilder.DropTable(
                name: "OtherCostCategories");

            migrationBuilder.DropIndex(
                name: "IX_OtherCostLines_CategoryId",
                table: "OtherCostLines");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "OtherCostLines");
        }
    }
}
