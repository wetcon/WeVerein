using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221190143_Stage6EmailCommunication : Migration
{
    /// <summary>Ergänzt Einwilligungsfelder, SMTP-Einstellungen und Tabellen für Vorlagen, Kampagnen und Automatisierungen.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "AutomatedEmailsEnabled",
            table: "Members",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "EmailConsentStatus",
            table: "Members",
            type: "TEXT",
            maxLength: 20,
            nullable: false,
            defaultValue: "Unknown");

        migrationBuilder.AddColumn<string>(
            name: "ErrorMessage",
            table: "EmailLogs",
            type: "TEXT",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmailConsentStatus",
            table: "Contacts",
            type: "TEXT",
            maxLength: 20,
            nullable: false,
            defaultValue: "Unknown");

        migrationBuilder.CreateTable(
            name: "EmailTemplates",
            columns: table => new
            {
                EmailTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                Subject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Body = table.Column<string>(type: "text", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmailTemplates", x => x.EmailTemplateId);
                table.ForeignKey(
                    name: "FK_EmailTemplates_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationSmtpSettings",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Host = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                Port = table.Column<int>(type: "INTEGER", nullable: false),
                From = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                PublicBaseUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Username = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                EncryptedPassword = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedBy = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationSmtpSettings", x => x.OrganizationId);
                table.ForeignKey(
                    name: "FK_OrganizationSmtpSettings_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AutomatedEmailRules",
            columns: table => new
            {
                AutomatedEmailRuleId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                TriggerType = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                TemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                SendOffsetDays = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AutomatedEmailRules", x => x.AutomatedEmailRuleId);
                table.ForeignKey(
                    name: "FK_AutomatedEmailRules_EmailTemplates_TemplateId",
                    column: x => x.TemplateId,
                    principalTable: "EmailTemplates",
                    principalColumn: "EmailTemplateId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AutomatedEmailRules_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EmailCampaigns",
            columns: table => new
            {
                EmailCampaignId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                EmailTemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                Subject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Body = table.Column<string>(type: "text", nullable: false),
                RecipientFilter = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                ScheduledAt = table.Column<long>(type: "INTEGER", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmailCampaigns", x => x.EmailCampaignId);
                table.ForeignKey(
                    name: "FK_EmailCampaigns_EmailTemplates_EmailTemplateId",
                    column: x => x.EmailTemplateId,
                    principalTable: "EmailTemplates",
                    principalColumn: "EmailTemplateId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EmailCampaigns_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AutomatedEmailDispatches",
            columns: table => new
            {
                AutomatedEmailDispatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AutomatedEmailRuleId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                TriggerType = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                OccasionDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                ScheduledSendDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ProcessedAt = table.Column<long>(type: "INTEGER", nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AutomatedEmailDispatches", x => x.AutomatedEmailDispatchId);
                table.ForeignKey(
                    name: "FK_AutomatedEmailDispatches_AutomatedEmailRules_AutomatedEmailRuleId",
                    column: x => x.AutomatedEmailRuleId,
                    principalTable: "AutomatedEmailRules",
                    principalColumn: "AutomatedEmailRuleId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AutomatedEmailDispatches_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AutomatedEmailDispatches_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailDispatches_AutomatedEmailRuleId",
            table: "AutomatedEmailDispatches",
            column: "AutomatedEmailRuleId");

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailDispatches_OrganizationId_MemberId_TriggerType_OccasionDate",
            table: "AutomatedEmailDispatches",
            columns: new[] { "OrganizationId", "MemberId", "TriggerType", "OccasionDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailDispatches_OrganizationId_Status_ScheduledSendDate",
            table: "AutomatedEmailDispatches",
            columns: new[] { "OrganizationId", "Status", "ScheduledSendDate" });

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailRules_OrganizationId_TriggerType",
            table: "AutomatedEmailRules",
            columns: new[] { "OrganizationId", "TriggerType" },
            unique: true,
            filter: "\"IsActive\" = 1");

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailRules_TemplateId",
            table: "AutomatedEmailRules",
            column: "TemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_EmailCampaigns_EmailTemplateId",
            table: "EmailCampaigns",
            column: "EmailTemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_EmailCampaigns_OrganizationId_Status_ScheduledAt",
            table: "EmailCampaigns",
            columns: new[] { "OrganizationId", "Status", "ScheduledAt" });

        migrationBuilder.CreateIndex(
            name: "IX_EmailTemplates_OrganizationId_Name",
            table: "EmailTemplates",
            columns: new[] { "OrganizationId", "Name" },
            unique: true);

        migrationBuilder.Sql(
            """
            INSERT INTO "AspNetUserClaims" ("UserId", "ClaimType", "ClaimValue")
            SELECT u."Id", 'permission', 'communications.read'
            FROM "AspNetUsers" u
            WHERE EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'administration.write')
              AND NOT EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'communications.read');

            INSERT INTO "AspNetUserClaims" ("UserId", "ClaimType", "ClaimValue")
            SELECT u."Id", 'permission', 'communications.write'
            FROM "AspNetUsers" u
            WHERE EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'administration.write')
              AND NOT EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'communications.write');
            """);
    }

    /// <summary>Entfernt die Tabellen und Einwilligungsfelder der Stufe 6.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AutomatedEmailDispatches");

        migrationBuilder.DropTable(
            name: "EmailCampaigns");

        migrationBuilder.DropTable(
            name: "OrganizationSmtpSettings");

        migrationBuilder.DropTable(
            name: "AutomatedEmailRules");

        migrationBuilder.DropTable(
            name: "EmailTemplates");

        migrationBuilder.DropColumn(
            name: "AutomatedEmailsEnabled",
            table: "Members");

        migrationBuilder.DropColumn(
            name: "EmailConsentStatus",
            table: "Members");

        migrationBuilder.DropColumn(
            name: "ErrorMessage",
            table: "EmailLogs");

        migrationBuilder.DropColumn(
            name: "EmailConsentStatus",
            table: "Contacts");
    }
}
