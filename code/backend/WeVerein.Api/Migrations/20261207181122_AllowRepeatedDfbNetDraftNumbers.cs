using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261207181122_AllowRepeatedDfbNetDraftNumbers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DfbNetImportDrafts_OrganizationId_ExternalNumber",
            table: "DfbNetImportDrafts");

        migrationBuilder.CreateIndex(
            name: "IX_DfbNetImportDrafts_OrganizationId_ExternalNumber",
            table: "DfbNetImportDrafts",
            columns: new[] { "OrganizationId", "ExternalNumber" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DfbNetImportDrafts_OrganizationId_ExternalNumber",
            table: "DfbNetImportDrafts");

        migrationBuilder.CreateIndex(
            name: "IX_DfbNetImportDrafts_OrganizationId_ExternalNumber",
            table: "DfbNetImportDrafts",
            columns: new[] { "OrganizationId", "ExternalNumber" },
            unique: true);
    }
}
