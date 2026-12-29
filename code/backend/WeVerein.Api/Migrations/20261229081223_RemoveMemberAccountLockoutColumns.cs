using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261229081223_RemoveMemberAccountLockoutColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "FailedLogins",
            table: "MemberAccounts");

        migrationBuilder.DropColumn(
            name: "LockedUntil",
            table: "MemberAccounts");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "FailedLogins",
            table: "MemberAccounts",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "LockedUntil",
            table: "MemberAccounts",
            type: "INTEGER",
            nullable: true);
    }
}
