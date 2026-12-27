using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>
/// Vereinheitlicht bereits migrierte Kennungen von Tagesordnungspunkten und Beschlüssen auf das
/// von EF Core für SQLite verwendete Großschreibformat, damit Löschen, Umsortieren und Bezüge gültig bleiben.
/// </summary>
public partial class _20261227153500_NormalizeMeetingAgendaItemGuids : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("PRAGMA defer_foreign_keys = ON;");
        migrationBuilder.Sql("""
            UPDATE "MeetingAgendaItems"
            SET "AgendaItemId" = upper("AgendaItemId")
            WHERE "AgendaItemId" <> upper("AgendaItemId");
            """);
        migrationBuilder.Sql("""
            UPDATE "Resolutions"
            SET "AgendaItemId" = upper("AgendaItemId")
            WHERE "AgendaItemId" IS NOT NULL AND "AgendaItemId" <> upper("AgendaItemId");
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Normalisierte Kennungen bleiben gültig; eine Rückumstellung auf Kleinschreibung wäre fehlerhaft.
    }
}
