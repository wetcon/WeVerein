using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261224133426_Stage19ClubAssociationRelevant : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsClubAssociationRelevant",
            table: "Groups",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.Sql(
            """
            UPDATE "Groups" SET "IsClubAssociationRelevant" = 0 WHERE "IsMainGroup" = 1;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsClubAssociationRelevant",
            table: "Groups");
    }
}
