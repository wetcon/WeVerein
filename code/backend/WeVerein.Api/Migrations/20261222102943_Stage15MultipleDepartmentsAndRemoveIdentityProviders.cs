using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222102943_Stage15MultipleDepartmentsAndRemoveIdentityProviders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "IdentityProviders");

        migrationBuilder.AddColumn<string>(
            name: "DepartmentIds",
            table: "AdmissionRequests",
            type: "TEXT",
            nullable: false,
            defaultValueSql: "'[]'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DepartmentIds",
            table: "AdmissionRequests");

        migrationBuilder.CreateTable(
            name: "IdentityProviders",
            columns: table => new
            {
                IdentityProviderId = table.Column<Guid>(type: "TEXT", nullable: false),
                ClientReference = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                Issuer = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                LastTestSucceeded = table.Column<bool>(type: "INTEGER", nullable: false),
                LastTestedAt = table.Column<long>(type: "INTEGER", nullable: true),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ProviderName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IdentityProviders", x => x.IdentityProviderId);
                table.ForeignKey(
                    name: "FK_IdentityProviders_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_IdentityProviders_OrganizationId_ProviderName",
            table: "IdentityProviders",
            columns: new[] { "OrganizationId", "ProviderName" });
    }
}
