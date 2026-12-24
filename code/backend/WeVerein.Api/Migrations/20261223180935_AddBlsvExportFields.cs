using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261223180935_AddBlsvExportFields : Migration
{
    /// <summary>Ergänzt Geschlecht und Spartenkennzeichen und übernimmt das Geschlecht aus den zuletzt gespeicherten DFBNet-Quelldaten.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Gender",
            table: "Members",
            type: "TEXT",
            maxLength: 1,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SportDivisionCode",
            table: "Groups",
            type: "TEXT",
            maxLength: 50,
            nullable: true);

        migrationBuilder.Sql(
            """
            UPDATE "Members"
            SET "Gender" = (
                SELECT CASE LOWER(source."Value")
                    WHEN 'm' THEN 'm' WHEN 'männlich' THEN 'm'
                    WHEN 'w' THEN 'w' WHEN 'weiblich' THEN 'w'
                    WHEN 'd' THEN 'd' WHEN 'divers' THEN 'd'
                END
                FROM (
                    SELECT s."OrganizationId", s."MemberId", s."ImportedAt",
                        TRIM(COALESCE(json_extract(
                            CASE WHEN json_valid(s."SourceData") THEN s."SourceData" ELSE '{}' END,
                            '$.Geschlecht'), '')) AS "Value"
                    FROM "DfbNetImportSources" s
                ) source
                WHERE source."OrganizationId" = "Members"."OrganizationId"
                  AND source."MemberId" = "Members"."MemberId"
                  AND source."Value" <> ''
                ORDER BY source."ImportedAt" DESC
                LIMIT 1
            )
            WHERE "MemberType" = 'Person';
            """);
    }

    /// <summary>Entfernt Geschlecht und Spartenkennzeichen.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Gender",
            table: "Members");

        migrationBuilder.DropColumn(
            name: "SportDivisionCode",
            table: "Groups");
    }
}
