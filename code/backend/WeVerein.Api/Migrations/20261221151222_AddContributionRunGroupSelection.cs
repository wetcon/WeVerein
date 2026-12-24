using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221151222_AddContributionRunGroupSelection : Migration
{
    /// <summary>Ergänzt die Auswahl von Abteilung oder Hauptverein an Beitragsläufen und Forderungen.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ContributionClaims_OrganizationId_MemberId_ContributionGroupId_ContributionYear",
            table: "ContributionClaims");

        migrationBuilder.AddColumn<Guid>(
            name: "GroupId",
            table: "ContributionRuns",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "GroupId",
            table: "ContributionClaims",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionRuns_OrganizationId_GroupId",
            table: "ContributionRuns",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_GroupId_MemberId_ContributionGroupId_ContributionYear",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "GroupId", "MemberId", "ContributionGroupId", "ContributionYear" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_MemberId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaims_Groups_OrganizationId_GroupId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionRuns_Groups_OrganizationId_GroupId",
            table: "ContributionRuns",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <summary>Entfernt die Gruppenzuordnung von Beitragsläufen und Forderungen wieder.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ContributionClaims_Groups_OrganizationId_GroupId",
            table: "ContributionClaims");

        migrationBuilder.DropForeignKey(
            name: "FK_ContributionRuns_Groups_OrganizationId_GroupId",
            table: "ContributionRuns");

        migrationBuilder.DropIndex(
            name: "IX_ContributionRuns_OrganizationId_GroupId",
            table: "ContributionRuns");

        migrationBuilder.DropIndex(
            name: "IX_ContributionClaims_OrganizationId_GroupId_MemberId_ContributionGroupId_ContributionYear",
            table: "ContributionClaims");

        migrationBuilder.DropIndex(
            name: "IX_ContributionClaims_OrganizationId_MemberId",
            table: "ContributionClaims");

        migrationBuilder.DropColumn(
            name: "GroupId",
            table: "ContributionRuns");

        migrationBuilder.DropColumn(
            name: "GroupId",
            table: "ContributionClaims");

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_MemberId_ContributionGroupId_ContributionYear",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "MemberId", "ContributionGroupId", "ContributionYear" },
            unique: true);
    }
}
