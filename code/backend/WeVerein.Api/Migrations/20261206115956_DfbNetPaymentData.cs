using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations
{
    /// <inheritdoc />
    public partial class DfbNetPaymentData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MemberBankAccounts",
                columns: table => new
                {
                    MemberBankAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    AccountHolder = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Iban = table.Column<string>(type: "TEXT", maxLength: 34, nullable: false),
                    Bic = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    BankName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    PaymentMethod = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemberBankAccounts", x => x.MemberBankAccountId);
                    table.UniqueConstraint("AK_MemberBankAccounts_OrganizationId_MemberBankAccountId", x => new { x.OrganizationId, x.MemberBankAccountId });
                    table.CheckConstraint("CK_MemberBankAccounts_ExactlyOnePayer", "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MemberBankAccounts_ExternalPayers_OrganizationId_ExternalPayerId",
                        columns: x => new { x.OrganizationId, x.ExternalPayerId },
                        principalTable: "ExternalPayers",
                        principalColumns: new[] { "OrganizationId", "ExternalPayerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MemberBankAccounts_Members_OrganizationId_PayerMemberId",
                        columns: x => new { x.OrganizationId, x.PayerMemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "OrganizationId", "MemberId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DirectDebitMandates",
                columns: table => new
                {
                    DirectDebitMandateId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    MemberBankAccountId = table.Column<Guid>(type: "TEXT", nullable: true),
                    MandateReference = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    GrantedAt = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ValidFrom = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    AuthorizationEvidence = table.Column<string>(type: "TEXT", nullable: true),
                    SourceIndicator = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    RequiresReview = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DirectDebitMandates", x => x.DirectDebitMandateId);
                    table.CheckConstraint("CK_DirectDebitMandates_ExactlyOnePayer", "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_DirectDebitMandates_ExternalPayers_OrganizationId_ExternalPayerId",
                        columns: x => new { x.OrganizationId, x.ExternalPayerId },
                        principalTable: "ExternalPayers",
                        principalColumns: new[] { "OrganizationId", "ExternalPayerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DirectDebitMandates_MemberBankAccounts_OrganizationId_MemberBankAccountId",
                        columns: x => new { x.OrganizationId, x.MemberBankAccountId },
                        principalTable: "MemberBankAccounts",
                        principalColumns: new[] { "OrganizationId", "MemberBankAccountId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DirectDebitMandates_Members_OrganizationId_PayerMemberId",
                        columns: x => new { x.OrganizationId, x.PayerMemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "OrganizationId", "MemberId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DirectDebitMandates_OrganizationId_ExternalPayerId",
                table: "DirectDebitMandates",
                columns: new[] { "OrganizationId", "ExternalPayerId" });

            migrationBuilder.CreateIndex(
                name: "IX_DirectDebitMandates_OrganizationId_MandateReference",
                table: "DirectDebitMandates",
                columns: new[] { "OrganizationId", "MandateReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DirectDebitMandates_OrganizationId_MemberBankAccountId",
                table: "DirectDebitMandates",
                columns: new[] { "OrganizationId", "MemberBankAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_DirectDebitMandates_OrganizationId_PayerMemberId",
                table: "DirectDebitMandates",
                columns: new[] { "OrganizationId", "PayerMemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_MemberBankAccounts_OrganizationId_ExternalPayerId_Iban",
                table: "MemberBankAccounts",
                columns: new[] { "OrganizationId", "ExternalPayerId", "Iban" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MemberBankAccounts_OrganizationId_PayerMemberId_Iban",
                table: "MemberBankAccounts",
                columns: new[] { "OrganizationId", "PayerMemberId", "Iban" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DirectDebitMandates");

            migrationBuilder.DropTable(
                name: "MemberBankAccounts");
        }
    }
}
