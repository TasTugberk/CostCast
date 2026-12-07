using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Amounts are entered and calculated in USD. Every TL amount stored so far is converted at its own Rev's rate
    /// (Assumptions_UsdRate), so a Rev's TL equivalent (USD × rate) stays exactly what it was:
    /// <list type="bullet">
    /// <item>Title-cost tables keep their TL amounts and are marked TRY; each Rev converts them at its rate.</item>
    /// <item>Other cost prices, the Pazarlık target, scenario prices and offer letters' amounts are divided by the rate.</item>
    /// </list>
    /// </summary>
    public partial class AmountsInUsd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing tables are TL; tables saved from now on are USD (the app sets it).
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "TitleCostTables",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "TRY");
            migrationBuilder.Sql("ALTER TABLE \"TitleCostTables\" ALTER COLUMN \"Currency\" DROP DEFAULT;");

            // More decimals first, so the converted amounts keep their exact TL value.
            migrationBuilder.AlterColumn<decimal>(
                name: "TargetOffer",
                table: "Revs",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                table: "OtherCostLines",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "OfferAmount",
                table: "Documents",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.Sql(Convert("/"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to TL at each Rev's rate. Tables saved in USD become TL at the default rate (the old versions only
            // know TL tables); a Rev that used such a table may then differ slightly from what it showed in USD.
            migrationBuilder.Sql(Convert("*"));
            migrationBuilder.Sql(@"UPDATE ""TitleCostEntries"" e SET ""MonthlyCost"" = round(e.""MonthlyCost"" * s.""UsdRate"", 2)
FROM ""TitleCostTables"" t, ""AppSettings"" s WHERE t.""Id"" = e.""TableId"" AND t.""Currency"" = 'USD';");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "TitleCostTables");

            migrationBuilder.AlterColumn<decimal>(
                name: "TargetOffer",
                table: "Revs",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                table: "OtherCostLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)",
                oldPrecision: 18,
                oldScale: 6);

            migrationBuilder.AlterColumn<decimal>(
                name: "OfferAmount",
                table: "Documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);
        }

        /// <summary>Divides (TL → USD) or multiplies (USD → TL) every stored amount by its Rev's rate.</summary>
        private static string Convert(string op)
        {
            var scale = op == "/" ? 6 : 2;
            return $@"
UPDATE ""OtherCostLines"" o SET ""Price"" = round(o.""Price"" {op} r.""Assumptions_UsdRate"", {scale})
FROM ""Revs"" r WHERE r.""Id"" = o.""RevId"" AND r.""Assumptions_UsdRate"" > 0;

UPDATE ""Revs"" SET ""TargetOffer"" = round(""TargetOffer"" {op} ""Assumptions_UsdRate"", {(op == "/" ? 4 : 0)})
WHERE ""TargetOffer"" IS NOT NULL AND ""Assumptions_UsdRate"" > 0;

UPDATE ""Documents"" d SET ""OfferAmount"" = round(d.""OfferAmount"" {op} r.""Assumptions_UsdRate"", {(op == "/" ? 4 : 0)})
FROM ""Revs"" r WHERE r.""Id"" = d.""RevId"" AND d.""OfferAmount"" IS NOT NULL AND r.""Assumptions_UsdRate"" > 0;

UPDATE ""Scenarios"" s SET ""Changes"" = jsonb_set(s.""Changes"", '{{prices}}',
    (SELECT COALESCE(jsonb_object_agg(p.key, round(p.value::numeric {op} r.""Assumptions_UsdRate"", {scale})), '{{}}'::jsonb)
     FROM jsonb_each_text(s.""Changes""->'prices') AS p))
FROM ""Revs"" r WHERE r.""Id"" = s.""RevId"" AND r.""Assumptions_UsdRate"" > 0 AND jsonb_typeof(s.""Changes""->'prices') = 'object';";
        }
    }
}
