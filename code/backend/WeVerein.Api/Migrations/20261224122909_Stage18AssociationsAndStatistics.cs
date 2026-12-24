using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261224122909_Stage18AssociationsAndStatistics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BlsvDivisionImports",
            columns: table => new
            {
                BlsvDivisionImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ImportedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ImportedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                RowCount = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlsvDivisionImports", x => x.BlsvDivisionImportId);
                table.ForeignKey(
                    name: "FK_BlsvDivisionImports_AspNetUsers_OrganizationId_ImportedBy",
                    columns: x => new { x.OrganizationId, x.ImportedBy },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BlsvDivisionImports_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberStatisticEvaluations",
            columns: table => new
            {
                MemberStatisticEvaluationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberStatisticTemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                TemplateName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                TemplateDefinition = table.Column<string>(type: "TEXT", nullable: false),
                CutoffDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                Scope = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Groups = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                Result = table.Column<string>(type: "TEXT", nullable: false),
                DataNotes = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberStatisticEvaluations", x => x.MemberStatisticEvaluationId);
                table.ForeignKey(
                    name: "FK_MemberStatisticEvaluations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberStatisticTemplates",
            columns: table => new
            {
                MemberStatisticTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                CalculationMethod = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IncludeGenderBreakdown = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberStatisticTemplates", x => x.MemberStatisticTemplateId);
                table.ForeignKey(
                    name: "FK_MemberStatisticTemplates_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BlsvDivisionEntries",
            columns: table => new
            {
                BlsvDivisionEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                BlsvDivisionImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                SportName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                AssociationName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                DivisionCode = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlsvDivisionEntries", x => x.BlsvDivisionEntryId);
                table.ForeignKey(
                    name: "FK_BlsvDivisionEntries_BlsvDivisionImports_BlsvDivisionImportId",
                    column: x => x.BlsvDivisionImportId,
                    principalTable: "BlsvDivisionImports",
                    principalColumn: "BlsvDivisionImportId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BlsvGroupMatchResults",
            columns: table => new
            {
                BlsvGroupMatchResultId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                BlsvDivisionImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                MatchedSportName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                MatchedAssociationName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                MatchedDivisionCode = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                Candidates = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlsvGroupMatchResults", x => x.BlsvGroupMatchResultId);
                table.ForeignKey(
                    name: "FK_BlsvGroupMatchResults_BlsvDivisionImports_BlsvDivisionImportId",
                    column: x => x.BlsvDivisionImportId,
                    principalTable: "BlsvDivisionImports",
                    principalColumn: "BlsvDivisionImportId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_BlsvGroupMatchResults_Groups_OrganizationId_GroupId",
                    columns: x => new { x.OrganizationId, x.GroupId },
                    principalTable: "Groups",
                    principalColumns: new[] { "OrganizationId", "GroupId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberStatisticAgeTiers",
            columns: table => new
            {
                MemberStatisticAgeTierId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberStatisticTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                AgeFrom = table.Column<int>(type: "INTEGER", nullable: false),
                AgeTo = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberStatisticAgeTiers", x => x.MemberStatisticAgeTierId);
                table.ForeignKey(
                    name: "FK_MemberStatisticAgeTiers_MemberStatisticTemplates_MemberStatisticTemplateId",
                    column: x => x.MemberStatisticTemplateId,
                    principalTable: "MemberStatisticTemplates",
                    principalColumn: "MemberStatisticTemplateId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionEntries_BlsvDivisionImportId",
            table: "BlsvDivisionEntries",
            column: "BlsvDivisionImportId");

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionEntries_OrganizationId_BlsvDivisionImportId",
            table: "BlsvDivisionEntries",
            columns: new[] { "OrganizationId", "BlsvDivisionImportId" });

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionImports_OrganizationId",
            table: "BlsvDivisionImports",
            column: "OrganizationId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionImports_OrganizationId_ImportedBy",
            table: "BlsvDivisionImports",
            columns: new[] { "OrganizationId", "ImportedBy" });

        migrationBuilder.CreateIndex(
            name: "IX_BlsvGroupMatchResults_BlsvDivisionImportId_GroupId",
            table: "BlsvGroupMatchResults",
            columns: new[] { "BlsvDivisionImportId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BlsvGroupMatchResults_OrganizationId_GroupId",
            table: "BlsvGroupMatchResults",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticAgeTiers_MemberStatisticTemplateId",
            table: "MemberStatisticAgeTiers",
            column: "MemberStatisticTemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticAgeTiers_OrganizationId_MemberStatisticTemplateId_AgeFrom",
            table: "MemberStatisticAgeTiers",
            columns: new[] { "OrganizationId", "MemberStatisticTemplateId", "AgeFrom" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticEvaluations_OrganizationId_CreatedAt",
            table: "MemberStatisticEvaluations",
            columns: new[] { "OrganizationId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticTemplates_OrganizationId_Name",
            table: "MemberStatisticTemplates",
            columns: new[] { "OrganizationId", "Name" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BlsvDivisionEntries");

        migrationBuilder.DropTable(
            name: "BlsvGroupMatchResults");

        migrationBuilder.DropTable(
            name: "MemberStatisticAgeTiers");

        migrationBuilder.DropTable(
            name: "MemberStatisticEvaluations");

        migrationBuilder.DropTable(
            name: "BlsvDivisionImports");

        migrationBuilder.DropTable(
            name: "MemberStatisticTemplates");
    }
}
