using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostCast.Infrastructure.Data.Migrations
{
    /// <summary>
    /// A changed article's answer covers cost and time in one question: "Yes" (affects the cost) becomes "Cost";
    /// "Time" and "CostAndTime" are new. No column changes.
    /// </summary>
    public partial class ChangeImpactCostAndTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"ContractChanges\" SET \"Impact\" = 'Cost' WHERE \"Impact\" = 'Yes';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old answer only knew cost: any effect becomes "Yes" (an effect on time alone is kept as "Yes" too,
            // so it is not lost as "No").
            migrationBuilder.Sql("UPDATE \"ContractChanges\" SET \"Impact\" = 'Yes' WHERE \"Impact\" IN ('Cost', 'Time', 'CostAndTime');");
        }
    }
}
