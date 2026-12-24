using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Stellt Dateien auf verschachtelte Ordner, Gruppenfreigaben, Ablaufdatum und öffentliche Links um.</summary>
public partial class _20261222203120_NestedFoldersAndGroupShares : Migration
{
    /// <summary>Übernimmt vorhandene Dateien, unbefristete Gruppenfreigaben, Archivstatus und öffentliche Links.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_FileShares_OrganizationId_FileEntryId",
            table: "FileShares");

        migrationBuilder.DropIndex(
            name: "IX_FileFolders_OrganizationId_Name",
            table: "FileFolders");

        migrationBuilder.DropIndex(
            name: "IX_FileEntries_OrganizationId_FolderId",
            table: "FileEntries");

        migrationBuilder.DropIndex(
            name: "IX_FileEntries_OrganizationId_IsArchived",
            table: "FileEntries");

        migrationBuilder.AddColumn<long>(
            name: "ModifiedAt",
            table: "FileFolders",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<Guid>(
            name: "ParentFolderId",
            table: "FileFolders",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "ExpiresOn",
            table: "FileEntries",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PublicToken",
            table: "FileEntries",
            type: "TEXT",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "ModifiedAt",
            table: "FileEntries",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<Guid>(
            name: "FileFolderId",
            table: "FileShares",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "GroupId",
            table: "FileShares",
            type: "TEXT",
            nullable: true);

        migrationBuilder.Sql(
            """
            UPDATE "FileFolders" SET "ModifiedAt" = "CreatedAt";

            -- Archivierte Dateien gelten als abgelaufen; zwei Tage Abstand decken alle Zeitzonen ab.
            UPDATE "FileEntries"
            SET "ModifiedAt" = "CreatedAt",
                "ExpiresOn" = CASE WHEN "IsArchived" = 1 THEN date('now', '-2 days') END,
                "PublicToken" = CASE WHEN "Visibility" = 'Public' THEN lower("FileEntryId") END;

            -- Nur unbefristete Gruppenfreigaben vorhandener Gruppen bleiben einmalig erhalten.
            UPDATE "FileShares" SET "GroupId" = "TargetId" WHERE "TargetType" = 'Group';
            DELETE FROM "FileShares"
            WHERE "GroupId" IS NULL OR "ExpiresAt" IS NOT NULL
               OR "GroupId" NOT IN (SELECT "GroupId" FROM "Groups");
            DELETE FROM "FileShares"
            WHERE rowid NOT IN (SELECT MIN(rowid) FROM "FileShares" GROUP BY "FileEntryId", "GroupId");

            -- Gleichnamige Dateien eines Ordners erhalten vor der Dateiendung die nächsten freien Nummern.
            CREATE TEMP TABLE "FileRenames" AS
            WITH RECURSIVE
            named AS (
                SELECT "FileEntryId" AS id, "OrganizationId" AS org, "FolderId" AS folder, "Name" AS name,
                       CASE WHEN instr("Name", '.') > 0 THEN rtrim("Name", replace("Name", '.', '')) ELSE '' END AS dotted,
                       ROW_NUMBER() OVER (PARTITION BY "OrganizationId", "FolderId", "Name" COLLATE NOCASE
                                          ORDER BY "CreatedAt", "FileEntryId") - 1 AS position
                FROM "FileEntries"
            ),
            duplicates AS (
                SELECT id, org, folder, position,
                       CASE WHEN length(dotted) > 1 THEN substr(dotted, 1, length(dotted) - 1) ELSE name END AS stem,
                       CASE WHEN length(dotted) > 1 THEN substr(name, length(dotted)) ELSE '' END AS extension
                FROM named WHERE position > 0
            ),
            numbers(value) AS (
                SELECT 2
                UNION ALL
                SELECT value + 1 FROM numbers WHERE value <= (SELECT COUNT(*) + 1 FROM "FileEntries")
            ),
            candidates AS (
                SELECT d.id, d.position, d.stem || ' (' || n.value || ')' || d.extension AS name,
                       ROW_NUMBER() OVER (PARTITION BY d.id ORDER BY n.value) AS free_position
                FROM duplicates d CROSS JOIN numbers n
                WHERE NOT EXISTS (
                    SELECT 1 FROM "FileEntries" f
                    WHERE f."OrganizationId" = d.org AND f."FolderId" IS d.folder
                      AND f."Name" = d.stem || ' (' || n.value || ')' || d.extension COLLATE NOCASE)
            )
            SELECT id, name FROM candidates WHERE free_position = position;
            UPDATE "FileEntries"
            SET "Name" = (SELECT name FROM "FileRenames" WHERE id = "FileEntryId")
            WHERE "FileEntryId" IN (SELECT id FROM "FileRenames");
            DROP TABLE "FileRenames";
            """);

        migrationBuilder.DropColumn(
            name: "Visibility",
            table: "FileEntries");

        migrationBuilder.DropColumn(
            name: "IsArchived",
            table: "FileEntries");

        migrationBuilder.DropColumn(
            name: "TargetId",
            table: "FileShares");

        migrationBuilder.AlterColumn<Guid>(
            name: "GroupId",
            table: "FileShares",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.DropColumn(
            name: "ExpiresAt",
            table: "FileShares");

        migrationBuilder.DropColumn(
            name: "Permission",
            table: "FileShares");

        migrationBuilder.DropColumn(
            name: "TargetType",
            table: "FileShares");

        migrationBuilder.AlterColumn<Guid>(
            name: "FileEntryId",
            table: "FileShares",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "TEXT");

        migrationBuilder.AlterColumn<string>(
            name: "Name",
            table: "FileEntries",
            type: "TEXT",
            maxLength: 300,
            nullable: false,
            collation: "NOCASE",
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldMaxLength: 300);

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_GroupId",
            table: "FileShares",
            column: "GroupId");

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_OrganizationId_FileEntryId_GroupId",
            table: "FileShares",
            columns: new[] { "OrganizationId", "FileEntryId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_OrganizationId_FileFolderId_GroupId",
            table: "FileShares",
            columns: new[] { "OrganizationId", "FileFolderId", "GroupId" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_FileShares_Target",
            table: "FileShares",
            sql: "(\"FileEntryId\" IS NULL) <> (\"FileFolderId\" IS NULL)");

        migrationBuilder.CreateIndex(
            name: "IX_FileFolders_OrganizationId_Name",
            table: "FileFolders",
            columns: new[] { "OrganizationId", "Name" },
            unique: true,
            filter: "\"ParentFolderId\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FileFolders_OrganizationId_ParentFolderId_Name",
            table: "FileFolders",
            columns: new[] { "OrganizationId", "ParentFolderId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_OrganizationId_FolderId_Name",
            table: "FileEntries",
            columns: new[] { "OrganizationId", "FolderId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_OrganizationId_Name",
            table: "FileEntries",
            columns: new[] { "OrganizationId", "Name" },
            unique: true,
            filter: "\"FolderId\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_PublicToken",
            table: "FileEntries",
            column: "PublicToken",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_FileFolders_FileFolders_OrganizationId_ParentFolderId",
            table: "FileFolders",
            columns: new[] { "OrganizationId", "ParentFolderId" },
            principalTable: "FileFolders",
            principalColumns: new[] { "OrganizationId", "FileFolderId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_FileShares_FileFolders_OrganizationId_FileFolderId",
            table: "FileShares",
            columns: new[] { "OrganizationId", "FileFolderId" },
            principalTable: "FileFolders",
            principalColumns: new[] { "OrganizationId", "FileFolderId" },
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_FileShares_Groups_GroupId",
            table: "FileShares",
            column: "GroupId",
            principalTable: "Groups",
            principalColumn: "GroupId",
            onDelete: ReferentialAction.Cascade);
    }

    /// <summary>Verweigert die Rückmigration, weil Unterordner und Ordnerfreigaben im alten Schema nicht darstellbar sind.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Diese Umstellung der Dateiverwaltung kann nur über eine Datensicherung rückgängig gemacht werden.");
}
