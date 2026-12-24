using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221212609_Stage9TasksDashboard : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OrganizationTasks_OrganizationId_Status_DueDate",
            table: "OrganizationTasks");

        migrationBuilder.RenameColumn(
            name: "DueDate",
            table: "OrganizationTasks",
            newName: "DueAt");

        migrationBuilder.AddColumn<string>(
            name: "AssigneeIds",
            table: "OrganizationTasks",
            type: "TEXT",
            nullable: false,
            defaultValueSql: "'[]'");

        migrationBuilder.AddColumn<Guid>(
            name: "CreatedBy",
            table: "OrganizationTasks",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<string>(
            name: "Description",
            table: "OrganizationTasks",
            type: "TEXT",
            maxLength: 5000,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "GroupId",
            table: "OrganizationTasks",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_OrganizationTasks_OrganizationId_TaskId",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "TaskId" });

        migrationBuilder.CreateTable(
            name: "TaskComments",
            columns: table => new
            {
                TaskCommentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                TaskId = table.Column<Guid>(type: "TEXT", nullable: false),
                AuthorId = table.Column<Guid>(type: "TEXT", nullable: false),
                Body = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskComments", x => x.TaskCommentId);
                table.ForeignKey(
                    name: "FK_TaskComments_OrganizationTasks_OrganizationId_TaskId",
                    columns: x => new { x.OrganizationId, x.TaskId },
                    principalTable: "OrganizationTasks",
                    principalColumns: new[] { "OrganizationId", "TaskId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TaskComments_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationTasks_OrganizationId_GroupId",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationTasks_OrganizationId_Status_DueAt",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "Status", "DueAt" });

        migrationBuilder.CreateIndex(
            name: "IX_TaskComments_OrganizationId_TaskId_CreatedAt",
            table: "TaskComments",
            columns: new[] { "OrganizationId", "TaskId", "CreatedAt" });

        migrationBuilder.AddForeignKey(
            name: "FK_OrganizationTasks_Groups_OrganizationId_GroupId",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql(
            """
            INSERT INTO "AspNetUserClaims" ("UserId", "ClaimType", "ClaimValue")
            SELECT u."Id", 'permission', 'tasks.read'
            FROM "AspNetUsers" u
            WHERE EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'administration.write')
              AND NOT EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'tasks.read');

            INSERT INTO "AspNetUserClaims" ("UserId", "ClaimType", "ClaimValue")
            SELECT u."Id", 'permission', 'tasks.write'
            FROM "AspNetUsers" u
            WHERE (
                EXISTS (
                    SELECT 1 FROM "AspNetUserClaims" c
                    WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'tasks.read')
                OR EXISTS (
                    SELECT 1 FROM "AspNetUserClaims" c
                    WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'administration.write'))
              AND NOT EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'tasks.write');
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_OrganizationTasks_Groups_OrganizationId_GroupId",
            table: "OrganizationTasks");

        migrationBuilder.DropTable(
            name: "TaskComments");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_OrganizationTasks_OrganizationId_TaskId",
            table: "OrganizationTasks");

        migrationBuilder.DropIndex(
            name: "IX_OrganizationTasks_OrganizationId_GroupId",
            table: "OrganizationTasks");

        migrationBuilder.DropIndex(
            name: "IX_OrganizationTasks_OrganizationId_Status_DueAt",
            table: "OrganizationTasks");

        migrationBuilder.DropColumn(
            name: "AssigneeIds",
            table: "OrganizationTasks");

        migrationBuilder.DropColumn(
            name: "CreatedBy",
            table: "OrganizationTasks");

        migrationBuilder.DropColumn(
            name: "Description",
            table: "OrganizationTasks");

        migrationBuilder.DropColumn(
            name: "GroupId",
            table: "OrganizationTasks");

        migrationBuilder.RenameColumn(
            name: "DueAt",
            table: "OrganizationTasks",
            newName: "DueDate");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationTasks_OrganizationId_Status_DueDate",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "Status", "DueDate" });
    }
}
