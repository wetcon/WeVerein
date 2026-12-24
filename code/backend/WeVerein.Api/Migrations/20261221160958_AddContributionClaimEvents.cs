using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221160958_AddContributionClaimEvents : Migration
{
    /// <summary>Ergänzt die Protokolltabelle für ausgeführte SEPA-Abbuchungen und Stornierungen.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ContributionClaimEvents",
            columns: table => new
            {
                ContributionClaimEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionClaimId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                Kind = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionClaimEvents", x => x.ContributionClaimEventId);
                table.ForeignKey(
                    name: "FK_ContributionClaimEvents_ContributionClaims_ContributionClaimId",
                    column: x => x.ContributionClaimId,
                    principalTable: "ContributionClaims",
                    principalColumn: "ContributionClaimId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ContributionClaimEvents_ContributionRuns_OrganizationId_ContributionRunId",
                    columns: x => new { x.OrganizationId, x.ContributionRunId },
                    principalTable: "ContributionRuns",
                    principalColumns: new[] { "OrganizationId", "ContributionRunId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaimEvents_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaimEvents_ContributionClaimId",
            table: "ContributionClaimEvents",
            column: "ContributionClaimId");

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaimEvents_OrganizationId_ContributionClaimId_OccurredAt",
            table: "ContributionClaimEvents",
            columns: new[] { "OrganizationId", "ContributionClaimId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaimEvents_OrganizationId_ContributionRunId",
            table: "ContributionClaimEvents",
            columns: new[] { "OrganizationId", "ContributionRunId" });
    }

    /// <summary>Entfernt die Protokolltabelle für SEPA-Abbuchungen und Stornierungen.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ContributionClaimEvents");
    }
}
