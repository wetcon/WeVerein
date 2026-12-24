using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222082603_Stage15OnlineAdmissionIntegrations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdmissionForms",
            columns: table => new
            {
                AdmissionFormId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Fields = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                TargetGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                IsPublished = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                ConfirmationTemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdmissionForms", x => x.AdmissionFormId);
                table.ForeignKey(
                    name: "FK_AdmissionForms_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AdmissionRequests",
            columns: table => new
            {
                AdmissionRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdmissionFormId = table.Column<Guid>(type: "TEXT", nullable: true),
                TargetGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                MemberData = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                SubmittedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                ReviewedBy = table.Column<Guid>(type: "TEXT", nullable: true),
                ReviewedAt = table.Column<long>(type: "INTEGER", nullable: true),
                DecisionNote = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                SubmissionKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdmissionRequests", x => x.AdmissionRequestId);
                table.ForeignKey(
                    name: "FK_AdmissionRequests_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ApiCredentials",
            columns: table => new
            {
                ApiCredentialId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Scopes = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                RevokedAt = table.Column<long>(type: "INTEGER", nullable: true),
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
            name: "IdentityProviders",
            columns: table => new
            {
                IdentityProviderId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ProviderName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Issuer = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                ClientReference = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                LastTestedAt = table.Column<long>(type: "INTEGER", nullable: true),
                LastTestSucceeded = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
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

        migrationBuilder.CreateTable(
            name: "Integrations",
            columns: table => new
            {
                IntegrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Provider = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                ConfigurationReference = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                LastSyncAt = table.Column<long>(type: "INTEGER", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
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
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                IntegrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventType = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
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
            name: "IX_AdmissionForms_OrganizationId_Name",
            table: "AdmissionForms",
            columns: new[] { "OrganizationId", "Name" });

        migrationBuilder.CreateIndex(
            name: "IX_AdmissionRequests_OrganizationId_Status_SubmittedAt",
            table: "AdmissionRequests",
            columns: new[] { "OrganizationId", "Status", "SubmittedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AdmissionRequests_OrganizationId_SubmissionKey",
            table: "AdmissionRequests",
            columns: new[] { "OrganizationId", "SubmissionKey" },
            unique: true,
            filter: "\"SubmissionKey\" IS NOT NULL");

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
            name: "IX_IdentityProviders_OrganizationId_ProviderName",
            table: "IdentityProviders",
            columns: new[] { "OrganizationId", "ProviderName" });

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

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AdmissionForms");

        migrationBuilder.DropTable(
            name: "AdmissionRequests");

        migrationBuilder.DropTable(
            name: "ApiCredentials");

        migrationBuilder.DropTable(
            name: "IdentityProviders");

        migrationBuilder.DropTable(
            name: "IntegrationEvents");

        migrationBuilder.DropTable(
            name: "Integrations");
    }
}
