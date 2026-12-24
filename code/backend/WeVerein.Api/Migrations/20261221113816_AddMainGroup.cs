using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221113816_AddMainGroup : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsMainGroup",
            table: "Groups",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_Groups_OrganizationId_MainGroup",
            table: "Groups",
            column: "OrganizationId",
            unique: true,
            filter: "\"IsMainGroup\" = true");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Groups_OrganizationId_MainGroup",
            table: "Groups");

        migrationBuilder.DropColumn(
            name: "IsMainGroup",
            table: "Groups");
    }
}
