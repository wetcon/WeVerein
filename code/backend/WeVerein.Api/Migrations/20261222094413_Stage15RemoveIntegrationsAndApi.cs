using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222094413_Stage15RemoveIntegrationsAndApi : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApiCredentials");

        migrationBuilder.DropTable(
            name: "IntegrationEvents");

        migrationBuilder.DropTable(
            name: "Integrations");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApiCredentials",
            columns: table => new
            {
                ApiCredentialId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                RevokedAt = table.Column<long>(type: "INTEGER", nullable: true),
                Scopes = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                SecretHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                SecretPreview = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApiCredentials", x => x.ApiCredentialId);
                table.ForeignKey(
                    name: "FK_ApiCredentials_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Integrations",
            columns: table => new
            {
                IntegrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ConfigurationReference = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                LastSyncAt = table.Column<long>(type: "INTEGER", nullable: true),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Provider = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Integrations", x => x.IntegrationId);
                table.ForeignKey(
                    name: "FK_Integrations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "IntegrationEvents",
            columns: table => new
            {
                IntegrationEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                EventType = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                IntegrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IntegrationEvents", x => x.IntegrationEventId);
                table.ForeignKey(
                    name: "FK_IntegrationEvents_Integrations_IntegrationId",
                    column: x => x.IntegrationId,
                    principalTable: "Integrations",
                    principalColumn: "IntegrationId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_IntegrationEvents_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ApiCredentials_OrganizationId_Name",
            table: "ApiCredentials",
            columns: new[] { "OrganizationId", "Name" });

        migrationBuilder.CreateIndex(
            name: "IX_ApiCredentials_SecretHash",
            table: "ApiCredentials",
            column: "SecretHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_IntegrationEvents_IntegrationId",
            table: "IntegrationEvents",
            column: "IntegrationId");

        migrationBuilder.CreateIndex(
            name: "IX_IntegrationEvents_OrganizationId_IntegrationId_OccurredAt",
            table: "IntegrationEvents",
            columns: new[] { "OrganizationId", "IntegrationId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Integrations_OrganizationId_Provider",
            table: "Integrations",
            columns: new[] { "OrganizationId", "Provider" });
    }
}
