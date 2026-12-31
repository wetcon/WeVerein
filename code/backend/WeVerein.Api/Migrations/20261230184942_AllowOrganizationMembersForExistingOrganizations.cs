using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261230184942_AllowOrganizationMembersForExistingOrganizations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE "Organizations"
            SET "Settings" = json_set("Settings", '$.allowOrganizationMembers', json('true'))
            WHERE json_extract("Settings", '$.allowOrganizationMembers') IS NULL
              AND EXISTS (
                  SELECT 1 FROM "Members"
                  WHERE "Members"."OrganizationId" = "Organizations"."OrganizationId"
                    AND "Members"."MemberType" = 'Company'
                    AND "Members"."IsDeleted" = 0
              )
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE "Organizations"
            SET "Settings" = json_remove("Settings", '$.allowOrganizationMembers')
            WHERE json_extract("Settings", '$.allowOrganizationMembers') IS NOT NULL
            """);
    }
}
