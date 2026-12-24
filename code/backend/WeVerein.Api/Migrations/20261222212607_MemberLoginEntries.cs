using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222212607_MemberLoginEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MemberLoginEntries",
            columns: table => new
            {
                MemberLoginEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Result = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Device = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberLoginEntries", x => x.MemberLoginEntryId);
                table.ForeignKey(
                    name: "FK_MemberLoginEntries_MemberAccounts_MemberAccountId",
                    column: x => x.MemberAccountId,
                    principalTable: "MemberAccounts",
                    principalColumn: "MemberAccountId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MemberLoginEntries_MemberAccountId",
            table: "MemberLoginEntries",
            column: "MemberAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberLoginEntries_OrganizationId_OccurredAt",
            table: "MemberLoginEntries",
            columns: new[] { "OrganizationId", "OccurredAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MemberLoginEntries");
    }
}
