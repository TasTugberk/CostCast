using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SalaryRaiseMonths : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Assumptions_SalaryRaiseMonths",
                table: "Revs",
                type: "integer",
                nullable: false,
                defaultValue: 65); // Ocak and Temmuz, as every existing Rev was calculated

            migrationBuilder.AddColumn<int>(
                name: "SalaryRaiseMonths",
                table: "AppSettings",
                type: "integer",
                nullable: false,
                defaultValue: 65); // Ocak and Temmuz, as every existing Rev was calculated

            migrationBuilder.UpdateData(
                table: "AppSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "SalaryRaiseMonths",
                value: 65);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Assumptions_SalaryRaiseMonths",
                table: "Revs");

            migrationBuilder.DropColumn(
                name: "SalaryRaiseMonths",
                table: "AppSettings");
        }
    }
}
