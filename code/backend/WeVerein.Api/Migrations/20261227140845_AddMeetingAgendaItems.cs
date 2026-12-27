using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261227140845_AddMeetingAgendaItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "AgendaItemId",
            table: "Resolutions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "MeetingAgendaItems",
            columns: table => new
            {
                AgendaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                Minutes = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MeetingAgendaItems", x => x.AgendaItemId);
                table.UniqueConstraint("AK_MeetingAgendaItems_OrganizationId_MeetingId_AgendaItemId", x => new { x.OrganizationId, x.MeetingId, x.AgendaItemId });
                table.ForeignKey(
                    name: "FK_MeetingAgendaItems_Meetings_OrganizationId_MeetingId",
                    columns: x => new { x.OrganizationId, x.MeetingId },
                    principalTable: "Meetings",
                    principalColumns: new[] { "OrganizationId", "MeetingId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MeetingAgendaItems_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Resolutions_AgendaItemId",
            table: "Resolutions",
            column: "AgendaItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Resolutions_OrganizationId_MeetingId_AgendaItemId",
            table: "Resolutions",
            columns: new[] { "OrganizationId", "MeetingId", "AgendaItemId" });

        migrationBuilder.CreateIndex(
            name: "IX_MeetingAgendaItems_OrganizationId_MeetingId_SortOrder",
            table: "MeetingAgendaItems",
            columns: new[] { "OrganizationId", "MeetingId", "SortOrder" });

        migrationBuilder.AddForeignKey(
            name: "FK_Resolutions_MeetingAgendaItems_OrganizationId_MeetingId_AgendaItemId",
            table: "Resolutions",
            columns: new[] { "OrganizationId", "MeetingId", "AgendaItemId" },
            principalTable: "MeetingAgendaItems",
            principalColumns: new[] { "OrganizationId", "MeetingId", "AgendaItemId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql("""
            INSERT INTO "MeetingAgendaItems" ("AgendaItemId", "OrganizationId", "MeetingId", "Title", "SortOrder", "Minutes")
            SELECT upper(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' || substr(hex(randomblob(2)), 2) || '-' || substr('89AB', abs(random()) % 4 + 1, 1) || substr(hex(randomblob(2)), 2) || '-' || hex(randomblob(6))), m."OrganizationId", m."MeetingId", trim(j.value), CAST(j.key AS INTEGER), NULL
            FROM "Meetings" m, json_each(m."Agenda") j
            WHERE json_valid(m."Agenda") AND json_type(m."Agenda") = 'array'
              AND j.type = 'text' AND trim(j.value) <> '';
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Resolutions_MeetingAgendaItems_OrganizationId_MeetingId_AgendaItemId",
            table: "Resolutions");

        migrationBuilder.DropTable(
            name: "MeetingAgendaItems");

        migrationBuilder.DropIndex(
            name: "IX_Resolutions_AgendaItemId",
            table: "Resolutions");

        migrationBuilder.DropIndex(
            name: "IX_Resolutions_OrganizationId_MeetingId_AgendaItemId",
            table: "Resolutions");

        migrationBuilder.DropColumn(
            name: "AgendaItemId",
            table: "Resolutions");
    }
}
