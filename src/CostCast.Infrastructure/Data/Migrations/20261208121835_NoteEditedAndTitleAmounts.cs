using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NoteEditedAndTitleAmounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EditedAt",
                table: "Notes",
                type: "timestamp with time zone",
                nullable: true);

            // A title added later used to get an amount only in the latest table. Every table gets one now: the amount of
            // the nearest table that has it (later first), converted at the default rate between TL and USD tables.
            migrationBuilder.Sql("""
                INSERT INTO "TitleCostEntries" ("TableId", "TitleId", "MonthlyCost")
                SELECT t."Id", ti."Id",
                       round(CASE WHEN src."Currency" = t."Currency" THEN src."MonthlyCost"
                                  WHEN t."Currency" = 'TRY' THEN src."MonthlyCost" * s."UsdRate"
                                  ELSE src."MonthlyCost" / s."UsdRate" END, 2)
                FROM "TitleCostTables" t
                CROSS JOIN "Titles" ti
                CROSS JOIN "AppSettings" s
                CROSS JOIN LATERAL (
                    SELECT e."MonthlyCost", x."Currency"
                    FROM "TitleCostEntries" e JOIN "TitleCostTables" x ON x."Id" = e."TableId"
                    WHERE e."TitleId" = ti."Id"
                    ORDER BY (x."EffectiveFrom" < t."EffectiveFrom"), abs(x."EffectiveFrom" - t."EffectiveFrom")
                    LIMIT 1) src
                WHERE s."UsdRate" > 0
                  AND NOT EXISTS (SELECT 1 FROM "TitleCostEntries" y WHERE y."TableId" = t."Id" AND y."TitleId" = ti."Id");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EditedAt",
                table: "Notes");
        }
    }
}
