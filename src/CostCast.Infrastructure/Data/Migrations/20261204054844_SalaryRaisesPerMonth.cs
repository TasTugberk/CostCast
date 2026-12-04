using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <summary>
    /// One raise percent + a month mask become a percent per calendar month ("12;0;0;0;0;0;12;0;0;0;0;0").
    /// Every Rev and the default rates keep exactly what they had, so no offer changes.
    /// </summary>
    public partial class SalaryRaisesPerMonth : Migration
    {
        private const string NoRaise = "0;0;0;0;0;0;0;0;0;0;0;0";

        // The old percent in every month of the old mask (bit 0 = Ocak), 0 elsewhere.
        private static string ToSchedule(string percent, string mask) =>
            $"(SELECT string_agg(CASE WHEN ((\"{mask}\" >> (m - 1)) & 1) = 1 THEN \"{percent}\"::text ELSE '0' END, ';' ORDER BY m) FROM generate_series(1, 12) AS m)";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Assumptions_SalaryRaises",
                table: "Revs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: NoRaise);

            migrationBuilder.AddColumn<string>(
                name: "SalaryRaises",
                table: "AppSettings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: NoRaise);

            migrationBuilder.Sql($"UPDATE \"Revs\" SET \"Assumptions_SalaryRaises\" = {ToSchedule("Assumptions_SalaryRaisePercent", "Assumptions_SalaryRaiseMonths")};");
            migrationBuilder.Sql($"UPDATE \"AppSettings\" SET \"SalaryRaises\" = {ToSchedule("SalaryRaisePercent", "SalaryRaiseMonths")};");

            migrationBuilder.DropColumn(name: "Assumptions_SalaryRaiseMonths", table: "Revs");
            migrationBuilder.DropColumn(name: "Assumptions_SalaryRaisePercent", table: "Revs");
            migrationBuilder.DropColumn(name: "SalaryRaiseMonths", table: "AppSettings");
            migrationBuilder.DropColumn(name: "SalaryRaisePercent", table: "AppSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(name: "Assumptions_SalaryRaiseMonths", table: "Revs", type: "integer", nullable: false, defaultValue: 65);
            migrationBuilder.AddColumn<decimal>(name: "Assumptions_SalaryRaisePercent", table: "Revs", type: "numeric", nullable: false, defaultValue: 12m);
            migrationBuilder.AddColumn<int>(name: "SalaryRaiseMonths", table: "AppSettings", type: "integer", nullable: false, defaultValue: 65);
            migrationBuilder.AddColumn<decimal>(name: "SalaryRaisePercent", table: "AppSettings", type: "numeric", nullable: false, defaultValue: 12m);

            // Back to one percent: the months that have a raise, with the highest of their percents (different
            // percents per month cannot be kept by the old columns). No raise at all becomes %0 in Ocak.
            foreach (var (table, schedule, percent, mask) in new[]
            {
                ("Revs", "Assumptions_SalaryRaises", "Assumptions_SalaryRaisePercent", "Assumptions_SalaryRaiseMonths"),
                ("AppSettings", "SalaryRaises", "SalaryRaisePercent", "SalaryRaiseMonths")
            })
            {
                migrationBuilder.Sql($@"UPDATE ""{table}"" SET
    ""{percent}"" = COALESCE((SELECT max(v::numeric) FROM unnest(string_to_array(""{schedule}"", ';')) AS v), 0),
    ""{mask}"" = COALESCE(NULLIF((SELECT sum(1 << (i::int - 1)) FROM unnest(string_to_array(""{schedule}"", ';')) WITH ORDINALITY AS t(v, i) WHERE v::numeric <> 0), 0), 1);");
            }

            migrationBuilder.DropColumn(name: "Assumptions_SalaryRaises", table: "Revs");
            migrationBuilder.DropColumn(name: "SalaryRaises", table: "AppSettings");
        }
    }
}
