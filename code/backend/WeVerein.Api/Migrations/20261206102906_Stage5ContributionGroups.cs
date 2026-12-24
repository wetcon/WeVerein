using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations
{
    /// <inheritdoc />
    public partial class Stage5ContributionGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContributionGroups",
                columns: table => new
                {
                    ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    AnnualAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                    EntryRule = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    SourceAmount = table.Column<decimal>(type: "TEXT", nullable: true),
                    SourceInterval = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContributionGroups", x => x.ContributionGroupId);
                    table.UniqueConstraint("AK_ContributionGroups_OrganizationId_ContributionGroupId", x => new { x.OrganizationId, x.ContributionGroupId });
                    table.ForeignKey(
                        name: "FK_ContributionGroups_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExternalPayers",
                columns: table => new
                {
                    ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                    Phone = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Address = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalPayers", x => x.ExternalPayerId);
                    table.UniqueConstraint("AK_ExternalPayers_OrganizationId_ExternalPayerId", x => new { x.OrganizationId, x.ExternalPayerId });
                    table.ForeignKey(
                        name: "FK_ExternalPayers_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContributionGroupAssignments",
                columns: table => new
                {
                    ContributionGroupAssignmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    AnnualAmountAtAssignment = table.Column<decimal>(type: "TEXT", nullable: false),
                    EntryRuleAtAssignment = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    CurrencyAtAssignment = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                    IsChange = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContributionGroupAssignments", x => x.ContributionGroupAssignmentId);
                    table.ForeignKey(
                        name: "FK_ContributionGroupAssignments_ContributionGroups_OrganizationId_ContributionGroupId",
                        columns: x => new { x.OrganizationId, x.ContributionGroupId },
                        principalTable: "ContributionGroups",
                        principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContributionGroupAssignments_Members_OrganizationId_MemberId",
                        columns: x => new { x.OrganizationId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "OrganizationId", "MemberId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContributionPayerAssignments",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContributionPayerAssignments", x => new { x.OrganizationId, x.MemberId });
                    table.CheckConstraint("CK_ContributionPayerAssignments_ExactlyOnePayer", "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ContributionPayerAssignments_ExternalPayers_OrganizationId_ExternalPayerId",
                        columns: x => new { x.OrganizationId, x.ExternalPayerId },
                        principalTable: "ExternalPayers",
                        principalColumns: new[] { "OrganizationId", "ExternalPayerId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContributionPayerAssignments_Members_OrganizationId_MemberId",
                        columns: x => new { x.OrganizationId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "OrganizationId", "MemberId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ContributionPayerAssignments_Members_OrganizationId_PayerMemberId",
                        columns: x => new { x.OrganizationId, x.PayerMemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "OrganizationId", "MemberId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContributionGroupAssignments_OrganizationId_ContributionGroupId",
                table: "ContributionGroupAssignments",
                columns: new[] { "OrganizationId", "ContributionGroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_ContributionGroupId_ValidFrom",
                table: "ContributionGroupAssignments",
                columns: new[] { "OrganizationId", "MemberId", "ContributionGroupId", "ValidFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContributionGroups_OrganizationId_Name",
                table: "ContributionGroups",
                columns: new[] { "OrganizationId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContributionPayerAssignments_OrganizationId_ExternalPayerId",
                table: "ContributionPayerAssignments",
                columns: new[] { "OrganizationId", "ExternalPayerId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContributionPayerAssignments_OrganizationId_PayerMemberId",
                table: "ContributionPayerAssignments",
                columns: new[] { "OrganizationId", "PayerMemberId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContributionGroupAssignments");

            migrationBuilder.DropTable(
                name: "ContributionPayerAssignments");

            migrationBuilder.DropTable(
                name: "ContributionGroups");

            migrationBuilder.DropTable(
                name: "ExternalPayers");
        }
    }
}
