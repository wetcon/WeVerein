using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261229134426_AddAnniversaryStages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AnniversaryStages",
            columns: table => new
            {
                AnniversaryStagesId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AgeMinimum = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 30),
                AgeEnabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                MembershipYearMinimum = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 10),
                MembershipYearsEnabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AnniversaryStages", x => x.AnniversaryStagesId);
                table.ForeignKey(
                    name: "FK_AnniversaryStages_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AnniversaryStages_OrganizationId",
            table: "AnniversaryStages",
            column: "OrganizationId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AnniversaryStages");
    }
}
