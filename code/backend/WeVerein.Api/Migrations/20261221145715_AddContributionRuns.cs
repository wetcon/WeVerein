using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261221145715_AddContributionRuns : Migration
{
    /// <summary>Ergänzt Tabellen und Indizes für Beitragsläufe, Jahresforderungen, Vorabinformationen und SEPA-Dateien.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ContributionRuns",
            columns: table => new
            {
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionYear = table.Column<int>(type: "INTEGER", nullable: false),
                GroupingMode = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                PlannedCollectionDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                PreNotificationLeadDays = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionRuns", x => x.ContributionRunId);
                table.UniqueConstraint("AK_ContributionRuns_OrganizationId_ContributionRunId", x => new { x.OrganizationId, x.ContributionRunId });
                table.ForeignKey(
                    name: "FK_ContributionRuns_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ContributionClaims",
            columns: table => new
            {
                ContributionClaimId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionYear = table.Column<int>(type: "INTEGER", nullable: false),
                PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: true),
                Amount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                RequiresApproval = table.Column<bool>(type: "INTEGER", nullable: false),
                ContributionAgeTierId = table.Column<Guid>(type: "TEXT", nullable: true),
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                PaidAt = table.Column<long>(type: "INTEGER", nullable: true),
                ReturnedAt = table.Column<long>(type: "INTEGER", nullable: true),
                FailureReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionClaims", x => x.ContributionClaimId);
                table.ForeignKey(
                    name: "FK_ContributionClaims_ContributionGroups_OrganizationId_ContributionGroupId",
                    columns: x => new { x.OrganizationId, x.ContributionGroupId },
                    principalTable: "ContributionGroups",
                    principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaims_ContributionRuns_OrganizationId_ContributionRunId",
                    columns: x => new { x.OrganizationId, x.ContributionRunId },
                    principalTable: "ContributionRuns",
                    principalColumns: new[] { "OrganizationId", "ContributionRunId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaims_ExternalPayers_OrganizationId_ExternalPayerId",
                    columns: x => new { x.OrganizationId, x.ExternalPayerId },
                    principalTable: "ExternalPayers",
                    principalColumns: new[] { "OrganizationId", "ExternalPayerId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaims_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaims_Members_OrganizationId_PayerMemberId",
                    columns: x => new { x.OrganizationId, x.PayerMemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaims_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ContributionRunPreNotifications",
            columns: table => new
            {
                ContributionRunPreNotificationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: true),
                PayerName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                RecipientEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                ErrorReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionRunPreNotifications", x => x.ContributionRunPreNotificationId);
                table.CheckConstraint("CK_ContributionRunPreNotifications_ExactlyOnePayer", "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_ContributionRunPreNotifications_ContributionRuns_OrganizationId_ContributionRunId",
                    columns: x => new { x.OrganizationId, x.ContributionRunId },
                    principalTable: "ContributionRuns",
                    principalColumns: new[] { "OrganizationId", "ContributionRunId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionRunPreNotifications_ExternalPayers_OrganizationId_ExternalPayerId",
                    columns: x => new { x.OrganizationId, x.ExternalPayerId },
                    principalTable: "ExternalPayers",
                    principalColumns: new[] { "OrganizationId", "ExternalPayerId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionRunPreNotifications_Members_OrganizationId_PayerMemberId",
                    columns: x => new { x.OrganizationId, x.PayerMemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionRunPreNotifications_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PaymentFiles",
            columns: table => new
            {
                PaymentFileId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                PaymentType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                TransactionCount = table.Column<int>(type: "INTEGER", nullable: false),
                TotalAmount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                FileData = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PaymentFiles", x => x.PaymentFileId);
                table.ForeignKey(
                    name: "FK_PaymentFiles_ContributionRuns_OrganizationId_ContributionRunId",
                    columns: x => new { x.OrganizationId, x.ContributionRunId },
                    principalTable: "ContributionRuns",
                    principalColumns: new[] { "OrganizationId", "ContributionRunId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_PaymentFiles_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_ContributionGroupId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "ContributionGroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_ContributionRunId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "ContributionRunId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_ContributionYear_Status",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "ContributionYear", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_ExternalPayerId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "ExternalPayerId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_MemberId_ContributionGroupId_ContributionYear",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "MemberId", "ContributionGroupId", "ContributionYear" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_PayerMemberId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "PayerMemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionRunPreNotifications_OrganizationId_ContributionRunId",
            table: "ContributionRunPreNotifications",
            columns: new[] { "OrganizationId", "ContributionRunId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionRunPreNotifications_OrganizationId_ExternalPayerId",
            table: "ContributionRunPreNotifications",
            columns: new[] { "OrganizationId", "ExternalPayerId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionRunPreNotifications_OrganizationId_PayerMemberId",
            table: "ContributionRunPreNotifications",
            columns: new[] { "OrganizationId", "PayerMemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionRuns_OrganizationId_ContributionYear",
            table: "ContributionRuns",
            columns: new[] { "OrganizationId", "ContributionYear" });

        migrationBuilder.CreateIndex(
            name: "IX_PaymentFiles_OrganizationId_ContributionRunId",
            table: "PaymentFiles",
            columns: new[] { "OrganizationId", "ContributionRunId" },
            unique: true,
            filter: "\"ContributionRunId\" IS NOT NULL");
    }

    /// <summary>Entfernt die Tabellen für Beitragsläufe, Jahresforderungen, Vorabinformationen und SEPA-Dateien.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ContributionClaims");

        migrationBuilder.DropTable(
            name: "ContributionRunPreNotifications");

        migrationBuilder.DropTable(
            name: "PaymentFiles");

        migrationBuilder.DropTable(
            name: "ContributionRuns");
    }
}
