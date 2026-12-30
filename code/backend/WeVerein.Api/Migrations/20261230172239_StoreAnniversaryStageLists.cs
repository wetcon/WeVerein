using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261230172239_StoreAnniversaryStageLists : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AgeStages",
            table: "AnniversaryStages",
            type: "TEXT",
            nullable: false,
            defaultValue: "[30,35,40,45,50,55,60,65,70,75,80,85,90,95,100,105,110,115,120,125,130,135,140,145,150]");

        migrationBuilder.AddColumn<string>(
            name: "MembershipYearStages",
            table: "AnniversaryStages",
            type: "TEXT",
            nullable: false,
            defaultValue: "[10,15,20,25,30,35,40,45,50,55,60,65,70,75,80,85,90,95,100]");

        // Übernimmt bestehende Mindestwerte als aufsteigende Stufenlisten im bisherigen Fünf-Jahres-Abstand.
        migrationBuilder.Sql("""
            UPDATE "AnniversaryStages"
            SET "AgeStages" = (
                WITH RECURSIVE "Stages"("Value") AS (
                    SELECT "AgeMinimum"
                    UNION ALL
                    SELECT "Value" + 5 FROM "Stages" WHERE "Value" + 5 <= 150
                )
                SELECT '[' || group_concat("Value", ',') || ']' FROM "Stages"
            )
            """);

        migrationBuilder.Sql("""
            UPDATE "AnniversaryStages"
            SET "MembershipYearStages" = (
                WITH RECURSIVE "Stages"("Value") AS (
                    SELECT "MembershipYearMinimum"
                    UNION ALL
                    SELECT "Value" + 5 FROM "Stages" WHERE "Value" + 5 <= 100
                )
                SELECT '[' || group_concat("Value", ',') || ']' FROM "Stages"
            )
            """);

        migrationBuilder.DropColumn(
            name: "AgeMinimum",
            table: "AnniversaryStages");

        migrationBuilder.DropColumn(
            name: "MembershipYearMinimum",
            table: "AnniversaryStages");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AgeStages",
            table: "AnniversaryStages");

        migrationBuilder.DropColumn(
            name: "MembershipYearStages",
            table: "AnniversaryStages");

        migrationBuilder.AddColumn<int>(
            name: "AgeMinimum",
            table: "AnniversaryStages",
            type: "INTEGER",
            nullable: false,
            defaultValue: 30);

        migrationBuilder.AddColumn<int>(
            name: "MembershipYearMinimum",
            table: "AnniversaryStages",
            type: "INTEGER",
            nullable: false,
            defaultValue: 10);
    }
}
