using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Legt die Zuordnungstabelle für Vorlagen von Systembenachrichtigungen an.</summary>
public partial class _20261228174117_AddNotificationEmailTemplates : Migration
{
    /// <summary>Erstellt die Tabelle samt Eindeutigkeit je Organisation und Benachrichtigungsart.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "NotificationEmailTemplates",
            columns: table => new
            {
                NotificationEmailTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                NotificationType = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                EmailTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NotificationEmailTemplates", x => x.NotificationEmailTemplateId);
                table.ForeignKey(
                    name: "FK_NotificationEmailTemplates_EmailTemplates_EmailTemplateId",
                    column: x => x.EmailTemplateId,
                    principalTable: "EmailTemplates",
                    principalColumn: "EmailTemplateId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_NotificationEmailTemplates_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_NotificationEmailTemplates_EmailTemplateId",
            table: "NotificationEmailTemplates",
            column: "EmailTemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_NotificationEmailTemplates_OrganizationId_EmailTemplateId",
            table: "NotificationEmailTemplates",
            columns: new[] { "OrganizationId", "EmailTemplateId" });

        migrationBuilder.CreateIndex(
            name: "IX_NotificationEmailTemplates_OrganizationId_NotificationType",
            table: "NotificationEmailTemplates",
            columns: new[] { "OrganizationId", "NotificationType" },
            unique: true);
    }

    /// <summary>Entfernt die Zuordnungstabelle beim Zurückrollen der Migration.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "NotificationEmailTemplates");
    }
}
