using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Ergänzt Terminabsagen, Einladungsnachweise und persönliche Push-Aufträge.</summary>
public partial class _20261227205023_EventNotifications : Migration
{
    /// <summary>Erhält bestehende Termine und erstellt die Tabellen ohne rückwirkende Hinweise.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CancellationReason",
            table: "Events",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "CancelledAt",
            table: "Events",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "Revision",
            table: "Events",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.CreateTable(
            name: "EventInvitationRecipients",
            columns: table => new
            {
                EventInvitationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventInvitationRecipients", x => new { x.EventInvitationId, x.MemberId });
                table.ForeignKey(
                    name: "FK_EventInvitationRecipients_EventInvitations_EventInvitationId",
                    column: x => x.EventInvitationId,
                    principalTable: "EventInvitations",
                    principalColumn: "EventInvitationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "EventNotices",
            columns: table => new
            {
                EventNoticeId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventKey = table.Column<Guid>(type: "TEXT", nullable: false),
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                Changes = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ReadAt = table.Column<long>(type: "INTEGER", nullable: true),
                ShowInInbox = table.Column<bool>(type: "INTEGER", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventNotices", x => x.EventNoticeId);
                table.ForeignKey(
                    name: "FK_EventNotices_Events_EventId",
                    column: x => x.EventId,
                    principalTable: "Events",
                    principalColumn: "EventId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EventNotices_MemberAccounts_MemberAccountId",
                    column: x => x.MemberAccountId,
                    principalTable: "MemberAccounts",
                    principalColumn: "MemberAccountId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PushDevices",
            columns: table => new
            {
                PushDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                Label = table.Column<string>(type: "TEXT", nullable: false),
                EndpointHash = table.Column<string>(type: "TEXT", nullable: false),
                ProtectedSubscription = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Simulated = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PushDevices", x => x.PushDeviceId);
                table.ForeignKey(
                    name: "FK_PushDevices_MemberAccounts_MemberAccountId",
                    column: x => x.MemberAccountId,
                    principalTable: "MemberAccounts",
                    principalColumn: "MemberAccountId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PushDeliveries",
            columns: table => new
            {
                PushDeliveryId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventNoticeId = table.Column<Guid>(type: "TEXT", nullable: false),
                PushDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", nullable: false),
                Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                NextAttemptAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PushDeliveries", x => x.PushDeliveryId);
                table.ForeignKey(
                    name: "FK_PushDeliveries_EventNotices_EventNoticeId",
                    column: x => x.EventNoticeId,
                    principalTable: "EventNotices",
                    principalColumn: "EventNoticeId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PushDeliveries_PushDevices_PushDeviceId",
                    column: x => x.PushDeviceId,
                    principalTable: "PushDevices",
                    principalColumn: "PushDeviceId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EventNotices_EventId",
            table: "EventNotices",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_EventNotices_MemberAccountId_EventKey",
            table: "EventNotices",
            columns: new[] { "MemberAccountId", "EventKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PushDeliveries_EventNoticeId_PushDeviceId",
            table: "PushDeliveries",
            columns: new[] { "EventNoticeId", "PushDeviceId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PushDeliveries_PushDeviceId",
            table: "PushDeliveries",
            column: "PushDeviceId");

        migrationBuilder.CreateIndex(
            name: "IX_PushDeliveries_Status_NextAttemptAt",
            table: "PushDeliveries",
            columns: new[] { "Status", "NextAttemptAt" });

        migrationBuilder.CreateIndex(
            name: "IX_PushDevices_EndpointHash",
            table: "PushDevices",
            column: "EndpointHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PushDevices_MemberAccountId",
            table: "PushDevices",
            column: "MemberAccountId");
    }

    /// <summary>Entfernt die neuen Tabellen und Absagefelder in umgekehrter Abhängigkeitsfolge.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EventInvitationRecipients");

        migrationBuilder.DropTable(
            name: "PushDeliveries");

        migrationBuilder.DropTable(
            name: "EventNotices");

        migrationBuilder.DropTable(
            name: "PushDevices");

        migrationBuilder.DropColumn(
            name: "CancellationReason",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "CancelledAt",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "Revision",
            table: "Events");
    }
}
