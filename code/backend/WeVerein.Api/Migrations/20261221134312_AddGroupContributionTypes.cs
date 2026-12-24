using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221134312_AddGroupContributionTypes : Migration
{
    /// <summary>Ergänzt die Beitragsgruppe an Gruppen und die Gruppenzuordnung von Beitragsgruppen am Mitglied.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_ContributionGroupId_ValidFrom",
            table: "ContributionGroupAssignments");

        migrationBuilder.AddColumn<Guid>(
            name: "ContributionGroupId",
            table: "Groups",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "GroupId",
            table: "ContributionGroupAssignments",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Groups_OrganizationId_ContributionGroupId",
            table: "Groups",
            columns: new[] { "OrganizationId", "ContributionGroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_GroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_GroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "MemberId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_GroupId_ContributionGroupId_ValidFrom",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "MemberId", "GroupId", "ContributionGroupId", "ValidFrom" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionGroupAssignments_Groups_OrganizationId_GroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_Groups_ContributionGroups_OrganizationId_ContributionGroupId",
            table: "Groups",
            columns: new[] { "OrganizationId", "ContributionGroupId" },
            principalTable: "ContributionGroups",
            principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <summary>Entfernt die Beitragsgruppe an Gruppen und die Gruppenzuordnung von Beitragsgruppen am Mitglied.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ContributionGroupAssignments_Groups_OrganizationId_GroupId",
            table: "ContributionGroupAssignments");

        migrationBuilder.DropForeignKey(
            name: "FK_Groups_ContributionGroups_OrganizationId_ContributionGroupId",
            table: "Groups");

        migrationBuilder.DropIndex(
            name: "IX_Groups_OrganizationId_ContributionGroupId",
            table: "Groups");

        migrationBuilder.DropIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_GroupId",
            table: "ContributionGroupAssignments");

        migrationBuilder.DropIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_GroupId",
            table: "ContributionGroupAssignments");

        migrationBuilder.DropIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_GroupId_ContributionGroupId_ValidFrom",
            table: "ContributionGroupAssignments");

        migrationBuilder.DropColumn(
            name: "ContributionGroupId",
            table: "Groups");

        migrationBuilder.DropColumn(
            name: "GroupId",
            table: "ContributionGroupAssignments");

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_ContributionGroupId_ValidFrom",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "MemberId", "ContributionGroupId", "ValidFrom" },
            unique: true);
    }
}
