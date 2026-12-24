using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Ergänzt die Ablage für hochgeladene Mandatsformulare.</summary>
public partial class _20261221113828_AddDirectDebitMandateDocument : Migration
{
    /// <summary>Erstellt die Tabelle für Mandatsformulare mit Bezug zum Mandat.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DirectDebitMandateDocuments",
            columns: table => new
            {
                DirectDebitMandateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                FileData = table.Column<byte[]>(type: "BLOB", nullable: false),
                UploadedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DirectDebitMandateDocuments", x => x.DirectDebitMandateId);
                table.ForeignKey(
                    name: "FK_DirectDebitMandateDocuments_DirectDebitMandates_DirectDebitMandateId",
                    column: x => x.DirectDebitMandateId,
                    principalTable: "DirectDebitMandates",
                    principalColumn: "DirectDebitMandateId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DirectDebitMandateDocuments_OrganizationId",
            table: "DirectDebitMandateDocuments",
            column: "OrganizationId");
    }

    /// <summary>Entfernt die Ablage für Mandatsformulare bei einer Rückmigration.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DirectDebitMandateDocuments");
    }
}
