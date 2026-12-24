using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221201513_Stage8EventsMeetings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Minutes",
            table: "Meetings",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Capacity",
            table: "Events",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Description",
            table: "Events",
            type: "TEXT",
            maxLength: 5000,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "LocationId",
            table: "Events",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "OrganizerId",
            table: "Events",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TargetGroupIds",
            table: "Events",
            type: "TEXT",
            nullable: false,
            defaultValueSql: "'[]'");

        migrationBuilder.AddColumn<string>(
            name: "Visibility",
            table: "Events",
            type: "TEXT",
            maxLength: 20,
            nullable: false,
            defaultValue: "Internal");

        migrationBuilder.AddUniqueConstraint(
            name: "AK_Meetings_OrganizationId_MeetingId",
            table: "Meetings",
            columns: new[] { "OrganizationId", "MeetingId" });

        migrationBuilder.CreateTable(
            name: "EventParticipations",
            columns: table => new
            {
                EventParticipationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                RespondedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventParticipations", x => x.EventParticipationId);
                table.ForeignKey(
                    name: "FK_EventParticipations_Events_OrganizationId_EventId",
                    columns: x => new { x.OrganizationId, x.EventId },
                    principalTable: "Events",
                    principalColumns: new[] { "OrganizationId", "EventId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EventParticipations_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EventParticipations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Locations",
            columns: table => new
            {
                LocationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Address = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                Capacity = table.Column<int>(type: "INTEGER", nullable: true),
                IsBookable = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Locations", x => x.LocationId);
                table.UniqueConstraint("AK_Locations_OrganizationId_LocationId", x => new { x.OrganizationId, x.LocationId });
                table.ForeignKey(
                    name: "FK_Locations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MeetingAttachments",
            columns: table => new
            {
                MeetingAttachmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                FileData = table.Column<byte[]>(type: "BLOB", nullable: false),
                UploadedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UploadedBy = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MeetingAttachments", x => x.MeetingAttachmentId);
                table.ForeignKey(
                    name: "FK_MeetingAttachments_Meetings_OrganizationId_MeetingId",
                    columns: x => new { x.OrganizationId, x.MeetingId },
                    principalTable: "Meetings",
                    principalColumns: new[] { "OrganizationId", "MeetingId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MeetingAttachments_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Resolutions",
            columns: table => new
            {
                ResolutionId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                Text = table.Column<string>(type: "text", nullable: false),
                Result = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                DecidedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Resolutions", x => x.ResolutionId);
                table.ForeignKey(
                    name: "FK_Resolutions_Meetings_OrganizationId_MeetingId",
                    columns: x => new { x.OrganizationId, x.MeetingId },
                    principalTable: "Meetings",
                    principalColumns: new[] { "OrganizationId", "MeetingId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Resolutions_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Events_OrganizationId_LocationId",
            table: "Events",
            columns: new[] { "OrganizationId", "LocationId" });

        migrationBuilder.CreateIndex(
            name: "IX_Events_OrganizationId_StartsAt",
            table: "Events",
            columns: new[] { "OrganizationId", "StartsAt" });

        migrationBuilder.CreateIndex(
            name: "IX_EventParticipations_OrganizationId_EventId_MemberId",
            table: "EventParticipations",
            columns: new[] { "OrganizationId", "EventId", "MemberId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EventParticipations_OrganizationId_MemberId",
            table: "EventParticipations",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_Locations_OrganizationId_Name",
            table: "Locations",
            columns: new[] { "OrganizationId", "Name" });

        migrationBuilder.CreateIndex(
            name: "IX_MeetingAttachments_OrganizationId_MeetingId",
            table: "MeetingAttachments",
            columns: new[] { "OrganizationId", "MeetingId" });

        migrationBuilder.CreateIndex(
            name: "IX_Resolutions_OrganizationId_MeetingId",
            table: "Resolutions",
            columns: new[] { "OrganizationId", "MeetingId" });

        migrationBuilder.AddForeignKey(
            name: "FK_Events_Locations_OrganizationId_LocationId",
            table: "Events",
            columns: new[] { "OrganizationId", "LocationId" },
            principalTable: "Locations",
            principalColumns: new[] { "OrganizationId", "LocationId" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Events_Locations_OrganizationId_LocationId",
            table: "Events");

        migrationBuilder.DropTable(
            name: "EventParticipations");

        migrationBuilder.DropTable(
            name: "Locations");

        migrationBuilder.DropTable(
            name: "MeetingAttachments");

        migrationBuilder.DropTable(
            name: "Resolutions");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_Meetings_OrganizationId_MeetingId",
            table: "Meetings");

        migrationBuilder.DropIndex(
            name: "IX_Events_OrganizationId_LocationId",
            table: "Events");

        migrationBuilder.DropIndex(
            name: "IX_Events_OrganizationId_StartsAt",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "Capacity",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "Description",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "LocationId",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "OrganizerId",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "TargetGroupIds",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "Visibility",
            table: "Events");

        migrationBuilder.AlterColumn<string>(
            name: "Minutes",
            table: "Meetings",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);
    }
}
