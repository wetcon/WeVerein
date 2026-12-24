using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations
{
    /// <inheritdoc />
    public partial class AllowUnspecifiedContributionAmounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "AnnualAmount",
                table: "ContributionGroups",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "TEXT");

            migrationBuilder.AlterColumn<decimal>(
                name: "AnnualAmountAtAssignment",
                table: "ContributionGroupAssignments",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "TEXT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Ein Downgrade erfordert eine manuelle Migration offener Beitragsbeträge; fehlende Beträge dürfen nicht als null Euro übernommen werden.");
        }
    }
}
