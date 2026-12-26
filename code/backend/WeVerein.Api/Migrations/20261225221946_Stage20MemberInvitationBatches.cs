using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261225221946_Stage20MemberInvitationBatches : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MemberInvitationBatches",
            columns: table => new
            {
                MemberInvitationBatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                RetryOfMemberInvitationBatchId = table.Column<Guid>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                StartedAt = table.Column<long>(type: "INTEGER", nullable: true),
                CompletedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberInvitationBatches", x => x.MemberInvitationBatchId);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatches_MemberInvitationBatches_RetryOfMemberInvitationBatchId",
                    column: x => x.RetryOfMemberInvitationBatchId,
                    principalTable: "MemberInvitationBatches",
                    principalColumn: "MemberInvitationBatchId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatches_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberInvitationBatchItems",
            columns: table => new
            {
                MemberInvitationBatchItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberInvitationBatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Reason = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ProcessedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberInvitationBatchItems", x => x.MemberInvitationBatchItemId);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatchItems_MemberInvitationBatches_MemberInvitationBatchId",
                    column: x => x.MemberInvitationBatchId,
                    principalTable: "MemberInvitationBatches",
                    principalColumn: "MemberInvitationBatchId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatchItems_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatches_OrganizationId_Status_CreatedAt",
            table: "MemberInvitationBatches",
            columns: new[] { "OrganizationId", "Status", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatches_RetryOfMemberInvitationBatchId",
            table: "MemberInvitationBatches",
            column: "RetryOfMemberInvitationBatchId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatchItems_MemberInvitationBatchId_Status",
            table: "MemberInvitationBatchItems",
            columns: new[] { "MemberInvitationBatchId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatchItems_OrganizationId_MemberId",
            table: "MemberInvitationBatchItems",
            columns: new[] { "OrganizationId", "MemberId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MemberInvitationBatchItems");

        migrationBuilder.DropTable(
            name: "MemberInvitationBatches");
    }
}
