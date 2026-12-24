using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261207180807_MemberNumbers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "NextMemberNumber",
            table: "Organizations",
            type: "INTEGER",
            nullable: false,
            defaultValue: 1L);

        migrationBuilder.AddColumn<long>(
            name: "MemberNumber",
            table: "Members",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.Sql("""
            WITH numbered AS (
                SELECT "MemberId", ROW_NUMBER() OVER (PARTITION BY "OrganizationId" ORDER BY "MemberId") AS number
                FROM "Members"
            )
            UPDATE "Members" SET "MemberNumber" = (SELECT number FROM numbered WHERE numbered."MemberId" = "Members"."MemberId");
            UPDATE "Organizations" SET "NextMemberNumber" =
                1 + COALESCE((SELECT MAX("MemberNumber") FROM "Members" WHERE "Members"."OrganizationId" = "Organizations"."OrganizationId"), 0);
            """);

        migrationBuilder.Sql("""
            INSERT INTO "CustomFieldDefinitions"
                ("CustomFieldId", "OrganizationId", "EntityType", "Label", "FieldType", "IsRequired", "IsVisibleInPortal", "SortOrder", "IsDeleted")
            SELECT upper(substr(hex(randomblob(16)), 1, 8) || '-' || substr(hex(randomblob(16)), 1, 4) || '-' ||
                substr(hex(randomblob(16)), 1, 4) || '-' || substr(hex(randomblob(16)), 1, 4) || '-' || substr(hex(randomblob(16)), 1, 12)),
                o."OrganizationId", 'Member', 'Alte Mitgliedsnummer', 'Text', 0, 0, 0, 0
            FROM "Organizations" o
            WHERE EXISTS (SELECT 1 FROM "DfbNetImportIdentities" i WHERE i."OrganizationId" = o."OrganizationId")
              AND NOT EXISTS (SELECT 1 FROM "CustomFieldDefinitions" f WHERE f."OrganizationId" = o."OrganizationId"
                  AND f."EntityType" = 'Member' AND f."IsDeleted" = 0 AND lower(f."Label") = 'alte mitgliedsnummer');
            """);

        migrationBuilder.Sql("""
            UPDATE "Members" AS m SET "CustomFieldValues" = json_set(m."CustomFieldValues",
                '$."' || lower((SELECT f."CustomFieldId" FROM "CustomFieldDefinitions" f
                    WHERE f."OrganizationId" = m."OrganizationId" AND f."EntityType" = 'Member'
                      AND f."IsDeleted" = 0 AND lower(f."Label") = 'alte mitgliedsnummer')) || '"',
                (SELECT i."ExternalNumber" FROM "DfbNetImportIdentities" i
                    WHERE i."OrganizationId" = m."OrganizationId" AND i."MemberId" = m."MemberId"))
            WHERE (SELECT COUNT(*) FROM "DfbNetImportIdentities" i
                       WHERE i."OrganizationId" = m."OrganizationId" AND i."MemberId" = m."MemberId") = 1
              AND EXISTS (SELECT 1 FROM "CustomFieldDefinitions" f
                    WHERE f."OrganizationId" = m."OrganizationId" AND f."EntityType" = 'Member'
                      AND f."IsDeleted" = 0 AND lower(f."Label") = 'alte mitgliedsnummer' AND f."FieldType" = 'Text'
                      AND COALESCE(json_extract(m."CustomFieldValues", '$."' || lower(f."CustomFieldId") || '"'), '') = '')
              AND (SELECT COUNT(*) FROM "CustomFieldDefinitions" f WHERE f."OrganizationId" = m."OrganizationId"
                    AND f."EntityType" = 'Member' AND f."IsDeleted" = 0 AND lower(f."Label") = 'alte mitgliedsnummer') = 1;
            """);

        migrationBuilder.Sql("""
            INSERT INTO "DataQualityIssues"
                ("DataQualityIssueId", "OrganizationId", "EntityType", "EntityId", "Code", "Description", "IsResolved", "DetectedAt", "ResolvedAt")
            SELECT upper(substr(hex(randomblob(16)), 1, 8) || '-' || substr(hex(randomblob(16)), 1, 4) || '-' ||
                    substr(hex(randomblob(16)), 1, 4) || '-' || substr(hex(randomblob(16)), 1, 4) || '-' || substr(hex(randomblob(16)), 1, 12)),
                i."OrganizationId", 'Member', i."MemberId", 'DfbNetOldNumberConflict',
                'Historische DFBNet-Nummern konnten nicht vollständig in das Freifeld Alte Mitgliedsnummer übernommen werden: ' ||
                    group_concat(i."ExternalNumber", ', ') || '. Bitte prüfen.',
                0, 621355968000000000 + unixepoch() * 10000000, NULL
            FROM "DfbNetImportIdentities" i JOIN "Members" m ON m."MemberId" = i."MemberId" AND m."OrganizationId" = i."OrganizationId"
            WHERE (SELECT COUNT(*) FROM "CustomFieldDefinitions" f WHERE f."OrganizationId" = i."OrganizationId"
                    AND f."EntityType" = 'Member' AND f."IsDeleted" = 0 AND lower(f."Label") = 'alte mitgliedsnummer') != 1
              OR NOT EXISTS (SELECT 1 FROM "CustomFieldDefinitions" f
                WHERE f."OrganizationId" = i."OrganizationId" AND f."EntityType" = 'Member' AND f."IsDeleted" = 0
                  AND lower(f."Label") = 'alte mitgliedsnummer' AND f."FieldType" = 'Text'
                  AND json_extract(m."CustomFieldValues", '$."' || lower(f."CustomFieldId") || '"') = i."ExternalNumber")
            GROUP BY i."OrganizationId", i."MemberId";
            """);

        migrationBuilder.CreateIndex(
            name: "IX_Members_OrganizationId_MemberNumber",
            table: "Members",
            columns: new[] { "OrganizationId", "MemberNumber" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Members_OrganizationId_MemberNumber",
            table: "Members");

        migrationBuilder.DropColumn(
            name: "NextMemberNumber",
            table: "Organizations");

        migrationBuilder.DropColumn(
            name: "MemberNumber",
            table: "Members");
    }
}
