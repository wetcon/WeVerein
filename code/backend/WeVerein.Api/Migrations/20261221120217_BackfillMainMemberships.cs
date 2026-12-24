using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Ergänzt bestehende Mitgliedschaften und Hauptvereinszuordnungen aus dem Eintrittsdatum.</summary>
public partial class _20261221120217_BackfillMainMemberships : Migration
{
    /// <summary>Hebt die bestehende Hauptvereinsgruppe hervor und erzeugt fehlende Mitgliedschaften und Zuordnungen.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "Groups"
            SET "IsMainGroup" = 1
            WHERE rowid IN (
                SELECT MIN(g.rowid)
                FROM "Groups" g
                WHERE g."IsDeleted" = 0
                  AND g."Name" = 'Hauptverein'
                  AND NOT EXISTS (
                      SELECT 1 FROM "Groups" m
                      WHERE m."OrganizationId" = g."OrganizationId" AND m."IsMainGroup" = 1
                  )
                GROUP BY g."OrganizationId"
            );
            """);

        migrationBuilder.Sql(
            """
            INSERT INTO "Groups" ("GroupId", "OrganizationId", "Name", "Description", "ParentGroupId", "IsActive", "IsDeleted", "IsMainGroup")
            SELECT upper(lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-4' ||
                   substr(lower(hex(randomblob(2))), 2) || '-' ||
                   substr('89ab', abs(random()) % 4 + 1, 1) || substr(lower(hex(randomblob(2))), 2) || '-' ||
                   lower(hex(randomblob(6)))),
                   o."OrganizationId", 'Hauptverein',
                   'Vereinsmitgliedschaft; die Zugehörigkeit folgt dem Eintritts- und Austrittsdatum.',
                   NULL, 1, 0, 1
            FROM "Organizations" o
            WHERE NOT EXISTS (
                SELECT 1 FROM "Groups" g
                WHERE g."OrganizationId" = o."OrganizationId" AND g."IsMainGroup" = 1
            );
            """);

        migrationBuilder.Sql(
            """
            INSERT INTO "Memberships" ("MembershipId", "OrganizationId", "MemberId", "StartDate", "EndDate", "Status", "GroupIds", "FeePlanId")
            SELECT upper(lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-4' ||
                   substr(lower(hex(randomblob(2))), 2) || '-' ||
                   substr('89ab', abs(random()) % 4 + 1, 1) || substr(lower(hex(randomblob(2))), 2) || '-' ||
                   lower(hex(randomblob(6)))),
                   m."OrganizationId", m."MemberId", m."EntryDate", m."ExitDate",
                   CASE WHEN m."ExitDate" IS NOT NULL OR m."Status" <> 'Active' THEN 'Ended' ELSE 'Active' END,
                   '[]', NULL
            FROM "Members" m
            WHERE m."EntryDate" IS NOT NULL
              AND m."IsDeleted" = 0
              AND NOT EXISTS (
                  SELECT 1 FROM "Memberships" ms
                  WHERE ms."OrganizationId" = m."OrganizationId" AND ms."MemberId" = m."MemberId"
              );
            """);

        migrationBuilder.Sql(
            """
            UPDATE "GroupAssignments"
            SET "ValidFrom" = (
                    SELECT m."EntryDate" FROM "Members" m
                    WHERE m."OrganizationId" = "GroupAssignments"."OrganizationId" AND m."MemberId" = "GroupAssignments"."MemberId"
                ),
                "ValidUntil" = (
                    SELECT m."ExitDate" FROM "Members" m
                    WHERE m."OrganizationId" = "GroupAssignments"."OrganizationId" AND m."MemberId" = "GroupAssignments"."MemberId"
                )
            WHERE "GroupId" IN (SELECT "GroupId" FROM "Groups" WHERE "IsMainGroup" = 1)
              AND "MemberId" IN (SELECT "MemberId" FROM "Members" WHERE "EntryDate" IS NOT NULL AND "IsDeleted" = 0);
            """);

        migrationBuilder.Sql(
            """
            INSERT INTO "GroupAssignments" ("GroupAssignmentId", "OrganizationId", "GroupId", "MemberId", "AdministratorId", "ValidFrom", "ValidUntil")
            SELECT upper(lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-4' ||
                   substr(lower(hex(randomblob(2))), 2) || '-' ||
                   substr('89ab', abs(random()) % 4 + 1, 1) || substr(lower(hex(randomblob(2))), 2) || '-' ||
                   lower(hex(randomblob(6)))),
                   m."OrganizationId", g."GroupId", m."MemberId", NULL, m."EntryDate", m."ExitDate"
            FROM "Members" m
            JOIN "Groups" g ON g."OrganizationId" = m."OrganizationId" AND g."IsMainGroup" = 1
            WHERE m."EntryDate" IS NOT NULL
              AND m."IsDeleted" = 0
              AND NOT EXISTS (
                  SELECT 1 FROM "GroupAssignments" ga
                  WHERE ga."OrganizationId" = m."OrganizationId" AND ga."GroupId" = g."GroupId" AND ga."MemberId" = m."MemberId"
              );
            """);
    }

    /// <summary>Lässt bestehende Mitgliedschafts- und Zuordnungsdaten bei einer Rückmigration unverändert.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
