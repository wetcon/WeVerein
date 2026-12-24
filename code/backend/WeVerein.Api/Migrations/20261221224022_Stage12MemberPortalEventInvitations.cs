using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221224022_Stage12MemberPortalEventInvitations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EventInvitations",
            columns: table => new
            {
                EventInvitationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                RequestedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                InvitedAt = table.Column<long>(type: "INTEGER", nullable: false),
                RecipientCount = table.Column<int>(type: "INTEGER", nullable: false),
                SkippedCount = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventInvitations", x => x.EventInvitationId);
                table.ForeignKey(
                    name: "FK_EventInvitations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberRequests",
            columns: table => new
            {
                MemberRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                RequestType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Payload = table.Column<string>(type: "TEXT", nullable: false),
                SubmittedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                ReviewedBy = table.Column<Guid>(type: "TEXT", nullable: true),
                ReviewedAt = table.Column<long>(type: "INTEGER", nullable: true),
                DecisionNote = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberRequests", x => x.MemberRequestId);
                table.ForeignKey(
                    name: "FK_MemberRequests_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberRequests_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PortalPreferences",
            columns: table => new
            {
                PortalPreferenceId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                NotificationSettings = table.Column<string>(type: "TEXT", nullable: false),
                VisibleProfileFields = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PortalPreferences", x => x.PortalPreferenceId);
                table.ForeignKey(
                    name: "FK_PortalPreferences_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PortalPreferences_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EventInvitations_OrganizationId_EventId_InvitedAt",
            table: "EventInvitations",
            columns: new[] { "OrganizationId", "EventId", "InvitedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequests_OrganizationId_MemberId_SubmittedAt",
            table: "MemberRequests",
            columns: new[] { "OrganizationId", "MemberId", "SubmittedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequests_OrganizationId_Status",
            table: "MemberRequests",
            columns: new[] { "OrganizationId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_PortalPreferences_OrganizationId_MemberId",
            table: "PortalPreferences",
            columns: new[] { "OrganizationId", "MemberId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EventInvitations");

        migrationBuilder.DropTable(
            name: "MemberRequests");

        migrationBuilder.DropTable(
            name: "PortalPreferences");
    }
}
