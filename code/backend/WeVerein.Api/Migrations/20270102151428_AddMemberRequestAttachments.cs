using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20270102151428_AddMemberRequestAttachments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MemberRequestAttachments",
            columns: table => new
            {
                MemberRequestAttachmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberRequestId = table.Column<Guid>(type: "TEXT", nullable: true),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                MimeType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                Content = table.Column<byte[]>(type: "BLOB", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                RetainUntil = table.Column<DateOnly>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberRequestAttachments", x => x.MemberRequestAttachmentId);
                table.ForeignKey(
                    name: "FK_MemberRequestAttachments_MemberRequests_MemberRequestId",
                    column: x => x.MemberRequestId,
                    principalTable: "MemberRequests",
                    principalColumn: "MemberRequestId",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MemberRequestAttachments_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequestAttachments_MemberRequestId",
            table: "MemberRequestAttachments",
            column: "MemberRequestId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequestAttachments_OrganizationId_MemberRequestId",
            table: "MemberRequestAttachments",
            columns: new[] { "OrganizationId", "MemberRequestId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequestAttachments_OrganizationId_RetainUntil",
            table: "MemberRequestAttachments",
            columns: new[] { "OrganizationId", "RetainUntil" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MemberRequestAttachments");
    }
}
