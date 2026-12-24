using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221140012_AddContributionGroupScope : Migration
{
    /// <summary>Ergänzt den Geltungsbereich der Beitragsgruppe und ordnet bestehende importierte Gruppen dem Gruppenbeitrag zu.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Scope",
            table: "ContributionGroups",
            type: "TEXT",
            maxLength: 20,
            nullable: false,
            defaultValue: "Main");
        migrationBuilder.Sql(
            """
            UPDATE "ContributionGroups"
            SET "Scope" = 'Main'
            WHERE EXISTS (SELECT 1 FROM "Groups" g
                          WHERE g."OrganizationId" = "ContributionGroups"."OrganizationId"
                            AND g."ContributionGroupId" = "ContributionGroups"."ContributionGroupId"
                            AND g."IsMainGroup" = 1);
            UPDATE "ContributionGroups"
            SET "Scope" = 'Group'
            WHERE "Scope" <> 'Main'
              AND ("CreatedFromDfbNet" = 1
                OR EXISTS (SELECT 1 FROM "Groups" g
                           WHERE g."OrganizationId" = "ContributionGroups"."OrganizationId"
                             AND g."ContributionGroupId" = "ContributionGroups"."ContributionGroupId")
                OR EXISTS (SELECT 1 FROM "ContributionGroupAssignments" a
                           WHERE a."OrganizationId" = "ContributionGroups"."OrganizationId"
                             AND a."ContributionGroupId" = "ContributionGroups"."ContributionGroupId"
                             AND a."GroupId" IS NOT NULL));
            """);
    }

    /// <summary>Entfernt den Geltungsbereich der Beitragsgruppe bei einer Rückmigration.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Scope",
            table: "ContributionGroups");
    }
}
