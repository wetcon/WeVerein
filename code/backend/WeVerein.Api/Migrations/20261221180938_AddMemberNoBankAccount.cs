using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221180938_AddMemberNoBankAccount : Migration
{
    /// <summary>Ersetzt die Zahlungsart durch die Markierung „Keine Bankverbindung“ und migriert bestehende Mitglieder ohne Bankverbindung mit abweichender Zahlungsart.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "HasNoBankAccount",
            table: "Members",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.Sql(
            """
            UPDATE "Members"
            SET "HasNoBankAccount" = 1
            WHERE (
                EXISTS (
                    SELECT 1 FROM "MemberBankAccounts" b
                    WHERE b."OrganizationId" = "Members"."OrganizationId"
                      AND b."PayerMemberId" = "Members"."MemberId"
                      AND TRIM(COALESCE(b."PaymentMethod", '')) <> ''
                      AND UPPER(TRIM(b."PaymentMethod")) NOT LIKE 'LASTSCHRIFT%'
                )
                OR EXISTS (
                    SELECT 1 FROM "DfbNetImportSources" s
                    WHERE s."OrganizationId" = "Members"."OrganizationId"
                      AND s."MemberId" = "Members"."MemberId"
                      AND TRIM(COALESCE(
                          json_extract(CASE WHEN json_valid(s."SourceData") THEN s."SourceData" ELSE '{}' END, '$.Zahlungsart'),
                          '')) <> ''
                      AND UPPER(TRIM(json_extract(
                          CASE WHEN json_valid(s."SourceData") THEN s."SourceData" ELSE '{}' END,
                          '$.Zahlungsart'))) NOT LIKE 'LASTSCHRIFT%'
                )
            )
            AND NOT EXISTS (
                SELECT 1 FROM "MemberBankAccounts" b
                WHERE b."OrganizationId" = "Members"."OrganizationId"
                  AND b."PayerMemberId" = "Members"."MemberId"
                  AND TRIM(COALESCE(b."Iban", '')) <> ''
            );
            """);

        migrationBuilder.DropColumn(
            name: "PaymentMethod",
            table: "MemberBankAccounts");
    }

    /// <summary>Führt die Zahlungsartsspalte wieder ein und entfernt die Markierung „Keine Bankverbindung“.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "HasNoBankAccount",
            table: "Members");

        migrationBuilder.AddColumn<string>(
            name: "PaymentMethod",
            table: "MemberBankAccounts",
            type: "TEXT",
            maxLength: 100,
            nullable: true);
    }
}
