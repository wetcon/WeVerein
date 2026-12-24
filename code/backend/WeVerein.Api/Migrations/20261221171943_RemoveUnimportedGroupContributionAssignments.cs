using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221171943_RemoveUnimportedGroupContributionAssignments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM "ContributionGroupAssignments"
            WHERE "GroupId" IS NOT NULL
              AND EXISTS (
                  SELECT 1
                  FROM "ContributionGroups" cg
                  WHERE cg."OrganizationId" = "ContributionGroupAssignments"."OrganizationId"
                    AND cg."ContributionGroupId" = "ContributionGroupAssignments"."ContributionGroupId"
                    AND cg."Scope" = 'Group'
              )
              AND NOT EXISTS (
                  SELECT 1
                  FROM "DfbNetImportSources" s, json_each(s."SourceData") j
                  WHERE s."OrganizationId" = "ContributionGroupAssignments"."OrganizationId"
                    AND s."MemberId" = "ContributionGroupAssignments"."MemberId"
                    AND j.key LIKE 'Beitragsbezeichnung_%'
                    AND j.value = (
                        SELECT cg."Name"
                        FROM "ContributionGroups" cg
                        WHERE cg."OrganizationId" = "ContributionGroupAssignments"."OrganizationId"
                          AND cg."ContributionGroupId" = "ContributionGroupAssignments"."ContributionGroupId"
                    )
              );
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {

    }
}
