using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UtcTimestamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "TitleCostTables",
                keyColumn: "Id",
                keyValue: 1,
                column: "SavedAt",
                value: new DateTimeOffset(new DateTime(2026, 12, 2, 21, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "TitleCostTables",
                keyColumn: "Id",
                keyValue: 1,
                column: "SavedAt",
                value: new DateTimeOffset(new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 3, 0, 0, 0)));
        }
    }
}
