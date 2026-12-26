using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261226091554_AddHonors : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Honors",
            columns: table => new
            {
                HonorId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                FeeExemptionScope = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "None"),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Honors", x => x.HonorId);
                table.UniqueConstraint("AK_Honors_OrganizationId_HonorId", x => new { x.OrganizationId, x.HonorId });
                table.ForeignKey(
                    name: "FK_Honors_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberHonors",
            columns: table => new
            {
                MemberHonorId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                HonorId = table.Column<Guid>(type: "TEXT", nullable: false),
                AwardedAt = table.Column<DateOnly>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberHonors", x => x.MemberHonorId);
                table.ForeignKey(
                    name: "FK_MemberHonors_Honors_OrganizationId_HonorId",
                    columns: x => new { x.OrganizationId, x.HonorId },
                    principalTable: "Honors",
                    principalColumns: new[] { "OrganizationId", "HonorId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_MemberHonors_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberHonors_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddColumn<Guid>(
            name: "FeeExemptionHonorId",
            table: "ContributionClaims",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_FeeExemptionHonorId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "FeeExemptionHonorId" });

        migrationBuilder.CreateIndex(
            name: "IX_Honors_OrganizationId_Name",
            table: "Honors",
            columns: new[] { "OrganizationId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MemberHonors_OrganizationId_HonorId",
            table: "MemberHonors",
            columns: new[] { "OrganizationId", "HonorId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberHonors_OrganizationId_MemberId_HonorId",
            table: "MemberHonors",
            columns: new[] { "OrganizationId", "MemberId", "HonorId" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaims_Honors_OrganizationId_FeeExemptionHonorId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "FeeExemptionHonorId" },
            principalTable: "Honors",
            principalColumns: new[] { "OrganizationId", "HonorId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql("""
            INSERT INTO "Honors" ("HonorId", "OrganizationId", "Name", "Description", "FeeExemptionScope", "IsActive")
            SELECT
                upper(lower(hex(randomblob(4))) || '-' ||
                lower(hex(randomblob(2))) || '-4' ||
                substr(lower(hex(randomblob(2))), 2) || '-' ||
                substr('89ab', abs(random()) % 4 + 1, 1) ||
                substr(lower(hex(randomblob(2))), 2) || '-' ||
                lower(hex(randomblob(6)))),
                m."OrganizationId",
                substr(min(trim(j.value)), 1, 200),
                NULL,
                'None',
                1
            FROM "Members" AS m
            CROSS JOIN json_each(CASE WHEN json_valid(m."Honors") THEN m."Honors" ELSE '[]' END) AS j
            WHERE j.type = 'text' AND trim(j.value) <> ''
            GROUP BY m."OrganizationId", lower(trim(j.value));
            """);

        migrationBuilder.Sql("""
            INSERT INTO "MemberHonors" ("MemberHonorId", "OrganizationId", "MemberId", "HonorId", "AwardedAt")
            SELECT
                upper(lower(hex(randomblob(4))) || '-' ||
                lower(hex(randomblob(2))) || '-4' ||
                substr(lower(hex(randomblob(2))), 2) || '-' ||
                substr('89ab', abs(random()) % 4 + 1, 1) ||
                substr(lower(hex(randomblob(2))), 2) || '-' ||
                lower(hex(randomblob(6)))),
                m."OrganizationId",
                m."MemberId",
                h."HonorId",
                NULL
            FROM "Members" AS m
            CROSS JOIN json_each(CASE WHEN json_valid(m."Honors") THEN m."Honors" ELSE '[]' END) AS j
            JOIN "Honors" AS h
                ON h."OrganizationId" = m."OrganizationId"
                AND lower(h."Name") = lower(substr(trim(j.value), 1, 200))
            WHERE j.type = 'text' AND trim(j.value) <> ''
            GROUP BY m."OrganizationId", m."MemberId", h."HonorId";
            """);

        migrationBuilder.DropColumn(
            name: "Honors",
            table: "Members");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ContributionClaims_Honors_OrganizationId_FeeExemptionHonorId",
            table: "ContributionClaims");

        migrationBuilder.DropIndex(
            name: "IX_ContributionClaims_OrganizationId_FeeExemptionHonorId",
            table: "ContributionClaims");

        migrationBuilder.DropColumn(
            name: "FeeExemptionHonorId",
            table: "ContributionClaims");

        migrationBuilder.AddColumn<string>(
            name: "Honors",
            table: "Members",
            type: "TEXT",
            nullable: false,
            defaultValueSql: "'[]'");

        migrationBuilder.Sql("""
            UPDATE "Members"
            SET "Honors" = COALESCE((
                SELECT json_group_array(h."Name")
                FROM "MemberHonors" AS mh
                JOIN "Honors" AS h
                    ON h."OrganizationId" = mh."OrganizationId" AND h."HonorId" = mh."HonorId"
                WHERE mh."OrganizationId" = "Members"."OrganizationId"
                    AND mh."MemberId" = "Members"."MemberId"
            ), '[]');
            """);

        migrationBuilder.DropTable(
            name: "MemberHonors");

        migrationBuilder.DropTable(
            name: "Honors");
    }
}
