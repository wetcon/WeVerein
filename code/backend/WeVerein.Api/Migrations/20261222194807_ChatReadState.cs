using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222194807_ChatReadState : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "LastReadAt",
            table: "ChatMemberships",
            type: "INTEGER",
            nullable: true);

        // Vorhandene Verläufe gelten beim Update als gelesen; das Format entspricht UtcDateTimeOffsetConverter (UTC-Ticks).
        migrationBuilder.Sql("UPDATE ChatMemberships SET LastReadAt = CAST(strftime('%s', 'now') AS INTEGER) * 10000000 + 621355968000000000;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LastReadAt",
            table: "ChatMemberships");
    }
}
