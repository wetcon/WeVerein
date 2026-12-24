using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222114643_Stage17BackupSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_BackupRuns_BackupPolicies_BackupPolicyId",
            table: "BackupRuns");

        migrationBuilder.DropTable(
            name: "BackupPolicies");

        migrationBuilder.DropTable(
            name: "RestoreOperations");

        migrationBuilder.DropIndex(
            name: "IX_BackupRuns_BackupPolicyId_StartedAt",
            table: "BackupRuns");

        migrationBuilder.DropColumn(
            name: "BackupPolicyId",
            table: "BackupRuns");

        migrationBuilder.AddColumn<string>(
            name: "DatabaseReference",
            table: "BackupRuns",
            type: "TEXT",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "IX_BackupRuns_DatabaseReference_StartedAt",
            table: "BackupRuns",
            columns: new[] { "DatabaseReference", "StartedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_BackupRuns_DatabaseReference_StartedAt",
            table: "BackupRuns");

        migrationBuilder.DropColumn(
            name: "DatabaseReference",
            table: "BackupRuns");

        migrationBuilder.AddColumn<Guid>(
            name: "BackupPolicyId",
            table: "BackupRuns",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.CreateTable(
            name: "BackupPolicies",
            columns: table => new
            {
                BackupPolicyId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                DatabaseReference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                FreeSpaceWarningBytes = table.Column<long>(type: "INTEGER", nullable: false),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                NotificationEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                RecoveryPointObjective = table.Column<int>(type: "INTEGER", nullable: false),
                RecoveryTimeObjective = table.Column<int>(type: "INTEGER", nullable: false),
                RestoreTestSchedule = table.Column<int>(type: "INTEGER", nullable: false),
                RetentionPeriod = table.Column<int>(type: "INTEGER", nullable: false),
                Schedule = table.Column<int>(type: "INTEGER", nullable: false),
                TargetPath = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BackupPolicies", x => x.BackupPolicyId);
            });

        migrationBuilder.CreateTable(
            name: "RestoreOperations",
            columns: table => new
            {
                RestoreOperationId = table.Column<Guid>(type: "TEXT", nullable: false),
                BackupRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                CompletedAt = table.Column<long>(type: "INTEGER", nullable: true),
                DatabasePath = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                FailureReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ReplacedDatabasePath = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                RequestedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                TargetEnvironment = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RestoreOperations", x => x.RestoreOperationId);
                table.ForeignKey(
                    name: "FK_RestoreOperations_BackupRuns_BackupRunId",
                    column: x => x.BackupRunId,
                    principalTable: "BackupRuns",
                    principalColumn: "BackupRunId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BackupRuns_BackupPolicyId_StartedAt",
            table: "BackupRuns",
            columns: new[] { "BackupPolicyId", "StartedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_BackupPolicies_DatabaseReference",
            table: "BackupPolicies",
            column: "DatabaseReference",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RestoreOperations_BackupRunId_StartedAt",
            table: "RestoreOperations",
            columns: new[] { "BackupRunId", "StartedAt" });

        migrationBuilder.AddForeignKey(
            name: "FK_BackupRuns_BackupPolicies_BackupPolicyId",
            table: "BackupRuns",
            column: "BackupPolicyId",
            principalTable: "BackupPolicies",
            principalColumn: "BackupPolicyId",
            onDelete: ReferentialAction.Restrict);
    }
}
