using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221221200_Stage10Files : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FileFolders",
            columns: table => new
            {
                FileFolderId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileFolders", x => x.FileFolderId);
                table.UniqueConstraint("AK_FileFolders_OrganizationId_FileFolderId", x => new { x.OrganizationId, x.FileFolderId });
                table.ForeignKey(
                    name: "FK_FileFolders_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FileEntries",
            columns: table => new
            {
                FileEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FolderId = table.Column<Guid>(type: "TEXT", nullable: true),
                Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                StorageKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                MimeType = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                Content = table.Column<byte[]>(type: "BLOB", nullable: false),
                UploadedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                Visibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "Private"),
                IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileEntries", x => x.FileEntryId);
                table.UniqueConstraint("AK_FileEntries_OrganizationId_FileEntryId", x => new { x.OrganizationId, x.FileEntryId });
                table.ForeignKey(
                    name: "FK_FileEntries_FileFolders_OrganizationId_FolderId",
                    columns: x => new { x.OrganizationId, x.FolderId },
                    principalTable: "FileFolders",
                    principalColumns: new[] { "OrganizationId", "FileFolderId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FileEntries_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FileShares",
            columns: table => new
            {
                FileShareId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                TargetType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                TargetId = table.Column<Guid>(type: "TEXT", nullable: true),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                Permission = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false, defaultValue: "Read"),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileShares", x => x.FileShareId);
                table.ForeignKey(
                    name: "FK_FileShares_FileEntries_OrganizationId_FileEntryId",
                    columns: x => new { x.OrganizationId, x.FileEntryId },
                    principalTable: "FileEntries",
                    principalColumns: new[] { "OrganizationId", "FileEntryId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FileShares_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_OrganizationId_FolderId",
            table: "FileEntries",
            columns: new[] { "OrganizationId", "FolderId" });

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_OrganizationId_IsArchived",
            table: "FileEntries",
            columns: new[] { "OrganizationId", "IsArchived" });

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_StorageKey",
            table: "FileEntries",
            column: "StorageKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileFolders_OrganizationId_Name",
            table: "FileFolders",
            columns: new[] { "OrganizationId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_OrganizationId_FileEntryId",
            table: "FileShares",
            columns: new[] { "OrganizationId", "FileEntryId" });

        migrationBuilder.Sql(
            """
            INSERT INTO "AspNetUserClaims" ("UserId", "ClaimType", "ClaimValue")
            SELECT u."Id", 'permission', 'files.read'
            FROM "AspNetUsers" u
            WHERE EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'administration.write')
              AND NOT EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'files.read');

            INSERT INTO "AspNetUserClaims" ("UserId", "ClaimType", "ClaimValue")
            SELECT u."Id", 'permission', 'files.write'
            FROM "AspNetUsers" u
            WHERE EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'administration.write')
              AND NOT EXISTS (
                SELECT 1 FROM "AspNetUserClaims" c
                WHERE c."UserId" = u."Id" AND c."ClaimType" = 'permission' AND c."ClaimValue" = 'files.write');
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FileShares");

        migrationBuilder.DropTable(
            name: "FileEntries");

        migrationBuilder.DropTable(
            name: "FileFolders");
    }
}
