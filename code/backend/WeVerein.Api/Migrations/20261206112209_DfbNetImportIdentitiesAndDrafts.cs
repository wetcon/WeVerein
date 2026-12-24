using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations
{
    /// <inheritdoc />
    public partial class DfbNetImportIdentitiesAndDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DfbNetImportDrafts",
                columns: table => new
                {
                    DfbNetImportDraftId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SourceData = table.Column<string>(type: "TEXT", nullable: false),
                    Issues = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DfbNetImportDrafts", x => x.DfbNetImportDraftId);
                    table.ForeignKey(
                        name: "FK_DfbNetImportDrafts_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DfbNetImportIdentities",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceData = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DfbNetImportIdentities", x => new { x.OrganizationId, x.ExternalNumber });
                    table.ForeignKey(
                        name: "FK_DfbNetImportIdentities_Members_OrganizationId_MemberId",
                        columns: x => new { x.OrganizationId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "OrganizationId", "MemberId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DfbNetImportDrafts_OrganizationId_ExternalNumber",
                table: "DfbNetImportDrafts",
                columns: new[] { "OrganizationId", "ExternalNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DfbNetImportIdentities_OrganizationId_MemberId",
                table: "DfbNetImportIdentities",
                columns: new[] { "OrganizationId", "MemberId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DfbNetImportDrafts");

            migrationBuilder.DropTable(
                name: "DfbNetImportIdentities");
        }
    }
}
