using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TitleCostDecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TitleCostBaseTableId",
                table: "Revs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TitleCostDecisionTableId",
                table: "Revs",
                type: "integer",
                nullable: true);

            // Existing decisions: "use new" pinned the then-newest table; "keep" was made against the newest table at
            // the time, assumed here to be today's newest. A table saved after this asks again, as intended.
            migrationBuilder.Sql("""
                UPDATE "Revs" SET "TitleCostDecisionTableId" = "Assumptions_TitleCostTableId" WHERE "UsesNewTitleCosts" = TRUE;
                UPDATE "Revs" SET "TitleCostDecisionTableId" = (SELECT "Id" FROM "TitleCostTables" ORDER BY "EffectiveFrom" DESC LIMIT 1) WHERE "UsesNewTitleCosts" = FALSE;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TitleCostBaseTableId",
                table: "Revs");

            migrationBuilder.DropColumn(
                name: "TitleCostDecisionTableId",
                table: "Revs");
        }
    }
}
