using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221165044_AddContributionGroupDepartment : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "GroupId",
            table: "ContributionGroups",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroups_OrganizationId_GroupId",
            table: "ContributionGroups",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionGroups_Groups_OrganizationId_GroupId",
            table: "ContributionGroups",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql("""
            UPDATE "ContributionGroups"
            SET "GroupId" = (
                SELECT g."GroupId"
                FROM "Groups" g
                WHERE g."OrganizationId" = "ContributionGroups"."OrganizationId"
                  AND g."ContributionGroupId" = "ContributionGroups"."ContributionGroupId"
                  AND g."IsDeleted" = 0
                ORDER BY g."IsMainGroup" ASC, g."Name" ASC
                LIMIT 1
            )
            WHERE "Scope" = 'Group' AND "GroupId" IS NULL;
            """);

        migrationBuilder.Sql("""
            UPDATE "ContributionGroups"
            SET "GroupId" = (
                SELECT a."GroupId"
                FROM "ContributionGroupAssignments" a
                JOIN "Groups" g ON g."OrganizationId" = a."OrganizationId" AND g."GroupId" = a."GroupId"
                WHERE a."OrganizationId" = "ContributionGroups"."OrganizationId"
                  AND a."ContributionGroupId" = "ContributionGroups"."ContributionGroupId"
                  AND a."GroupId" IS NOT NULL AND g."IsDeleted" = 0
                ORDER BY a."ValidFrom" DESC
                LIMIT 1
            )
            WHERE "Scope" = 'Group' AND "GroupId" IS NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ContributionGroups_Groups_OrganizationId_GroupId",
            table: "ContributionGroups");

        migrationBuilder.DropIndex(
            name: "IX_ContributionGroups_OrganizationId_GroupId",
            table: "ContributionGroups");

        migrationBuilder.DropColumn(
            name: "GroupId",
            table: "ContributionGroups");
    }
}
