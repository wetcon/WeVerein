using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <summary>Erlaubt Bankverbindungen, deren Kontoinhaber ohne Kontokennung bekannt ist.</summary>
public partial class _20261207191135_AllowIncompleteBankAccounts : Migration
{
    /// <summary>Erweitert die Kennungsprüfung um den gespeicherten Kontoinhaber.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_MemberBankAccounts_Identifier",
            table: "MemberBankAccounts");

        migrationBuilder.AddCheckConstraint(
            name: "CK_MemberBankAccounts_Identifier",
            table: "MemberBankAccounts",
            sql: "\"Iban\" IS NOT NULL OR (\"BankCode\" IS NOT NULL AND \"AccountNumber\" IS NOT NULL) OR \"AccountHolder\" IS NOT NULL");
    }

    /// <summary>Verhindert eine Rückmigration, die unvollständige Bankverbindungen verlieren könnte.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new InvalidOperationException("Bankverbindungen ohne Kontokennung können nicht verlustfrei zurückmigriert werden.");
    }
}
