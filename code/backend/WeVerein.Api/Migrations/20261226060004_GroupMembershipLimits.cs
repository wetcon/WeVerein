using WeVerein.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Ergänzt bestehende Datenbanken um die Personengrenzen der Familienbeitrags-Auswertung.</summary>
[DbContext(typeof(WeVereinDbContext))]
[Migration("20261226060004_GroupMembershipLimits")]
public partial class _20261226060004_GroupMembershipLimits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "MaxAdults",
            table: "ContributionGroups",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "MaxPersonsUpTo18",
            table: "ContributionGroups",
            type: "INTEGER",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "MaxAdults",
            table: "ContributionGroups");

        migrationBuilder.DropColumn(
            name: "MaxPersonsUpTo18",
            table: "ContributionGroups");
    }
}
