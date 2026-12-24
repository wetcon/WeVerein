using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Ergänzt die Tabelle für Altersstufen von Beitragsgruppen.</summary>
public partial class _20261221132829_AddContributionAgeTiers : Migration
{
    /// <summary>Legt die Altersstufen mit Bezug zur Beitragsgruppe und eindeutigem Beginn an.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ContributionAgeTiers",
            columns: table => new
            {
                ContributionAgeTierId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                AgeFrom = table.Column<int>(type: "INTEGER", nullable: false),
                AgeTo = table.Column<int>(type: "INTEGER", nullable: true),
                AnnualAmount = table.Column<decimal>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionAgeTiers", x => x.ContributionAgeTierId);
                table.ForeignKey(
                    name: "FK_ContributionAgeTiers_ContributionGroups_OrganizationId_ContributionGroupId",
                    columns: x => new { x.OrganizationId, x.ContributionGroupId },
                    principalTable: "ContributionGroups",
                    principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionAgeTiers_OrganizationId_ContributionGroupId_AgeFrom",
            table: "ContributionAgeTiers",
            columns: new[] { "OrganizationId", "ContributionGroupId", "AgeFrom" },
            unique: true);
    }

    /// <summary>Entfernt die Tabelle der Altersstufen bei einer Rückmigration.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ContributionAgeTiers");
    }
}
