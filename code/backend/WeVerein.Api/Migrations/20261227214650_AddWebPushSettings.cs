using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Legt die organisationsgebundene Web-Push-Konfiguration mit verschlüsseltem privatem Schlüssel an.</summary>
public partial class _20261227214650_AddWebPushSettings : Migration
{
    /// <summary>Erstellt die Tabelle für VAPID-Einstellungen, ohne bestehende Vereinsdaten zu verändern.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OrganizationWebPushSettings",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                PublicKey = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                EncryptedPrivateKey = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                Subject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedBy = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationWebPushSettings", x => x.OrganizationId);
                table.ForeignKey(
                    name: "FK_OrganizationWebPushSettings_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <summary>Entfernt die gespeicherten VAPID-Einstellungen beim Zurückrollen der Migration.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OrganizationWebPushSettings");
    }
}
