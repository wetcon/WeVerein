using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Vereinheitlicht aus der Migration übernommene Ehrungskennungen auf die von EF Core verwendete Großschreibung.</summary>
public partial class _20261226104104_NormalizeHonorIds : Migration
{
    /// <summary>Wandelt bestehende kleingeschriebene Kennungen in Ehrungen und Zuordnungen bei aufgeschobener Fremdschlüsselprüfung in Großschreibung um.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("PRAGMA defer_foreign_keys = ON;");
        migrationBuilder.Sql(
            """
            UPDATE "Honors"
            SET "HonorId" = upper("HonorId")
            WHERE "HonorId" <> upper("HonorId");

            UPDATE "MemberHonors"
            SET "MemberHonorId" = upper("MemberHonorId"),
                "HonorId" = upper("HonorId")
            WHERE "MemberHonorId" <> upper("MemberHonorId")
               OR "HonorId" <> upper("HonorId");

            UPDATE "ContributionClaims"
            SET "FeeExemptionHonorId" = upper("FeeExemptionHonorId")
            WHERE "FeeExemptionHonorId" IS NOT NULL
              AND "FeeExemptionHonorId" <> upper("FeeExemptionHonorId");
            """);
    }

    /// <summary>Lässt die Kennungen bei einer Rückmigration unverändert.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
