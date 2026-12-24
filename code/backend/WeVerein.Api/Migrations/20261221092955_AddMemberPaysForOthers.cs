using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Ergänzt die Kennzeichnung eines Mitglieds als Zahler für andere Mitglieder.</summary>
public partial class _20261221092955_AddMemberPaysForOthers : Migration
{
    /// <summary>Fügt die boolesche Kennzeichnung mit Standardwert falsch hinzu.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "PaysForOthers",
            table: "Members",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    /// <summary>Entfernt die Kennzeichnung bei einer Rückmigration.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PaysForOthers",
            table: "Members");
    }
}
