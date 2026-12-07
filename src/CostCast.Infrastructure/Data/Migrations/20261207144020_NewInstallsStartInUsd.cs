using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <summary>
    /// A new installation starts in USD. The installation's title-cost table (Seed) was entered in TL before the switch
    /// to USD; in a database that has no Rev yet nothing is priced with it, so every TL table is converted to whole
    /// dollars at the default rate and marked USD. Databases that already have Revs keep their TL tables (each Rev
    /// converts them at its own rate), so their numbers do not change.
    /// </summary>
    public partial class NewInstallsStartInUsd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE ""TitleCostEntries"" e SET ""MonthlyCost"" = round(e.""MonthlyCost"" / s.""UsdRate"", 0)
FROM ""TitleCostTables"" t, ""AppSettings"" s
WHERE t.""Id"" = e.""TableId"" AND t.""Currency"" = 'TRY' AND s.""UsdRate"" > 0
  AND NOT EXISTS (SELECT 1 FROM ""Revs"");
UPDATE ""TitleCostTables"" SET ""Currency"" = 'USD'
WHERE ""Currency"" = 'TRY' AND EXISTS (SELECT 1 FROM ""AppSettings"" WHERE ""UsdRate"" > 0)
  AND NOT EXISTS (SELECT 1 FROM ""Revs"");");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: only a database without Revs was changed, and its tables stay valid in USD.
        }
    }
}
