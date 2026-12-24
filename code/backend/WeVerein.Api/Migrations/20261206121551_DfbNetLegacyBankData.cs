using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations
{
    /// <inheritdoc />
    public partial class DfbNetLegacyBankData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Iban",
                table: "MemberBankAccounts",
                type: "TEXT",
                maxLength: 34,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 34);

            migrationBuilder.AddColumn<string>(
                name: "AccountNumber",
                table: "MemberBankAccounts",
                type: "TEXT",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankCode",
                table: "MemberBankAccounts",
                type: "TEXT",
                maxLength: 8,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MemberBankAccounts_OrganizationId_ExternalPayerId_BankCode_AccountNumber",
                table: "MemberBankAccounts",
                columns: new[] { "OrganizationId", "ExternalPayerId", "BankCode", "AccountNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MemberBankAccounts_OrganizationId_PayerMemberId_BankCode_AccountNumber",
                table: "MemberBankAccounts",
                columns: new[] { "OrganizationId", "PayerMemberId", "BankCode", "AccountNumber" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MemberBankAccounts_Identifier",
                table: "MemberBankAccounts",
                sql: "\"Iban\" IS NOT NULL OR (\"BankCode\" IS NOT NULL AND \"AccountNumber\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new InvalidOperationException("Bankverbindungen ohne IBAN können nicht verlustfrei zurückmigriert werden.");
        }
    }
}
