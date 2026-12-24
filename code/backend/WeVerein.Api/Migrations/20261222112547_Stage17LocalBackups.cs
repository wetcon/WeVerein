using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222112547_Stage17LocalBackups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BackupPolicies",
            columns: table => new
            {
                BackupPolicyId = table.Column<Guid>(type: "TEXT", nullable: false),
                DatabaseReference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                TargetPath = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                Schedule = table.Column<int>(type: "INTEGER", nullable: false),
                RetentionPeriod = table.Column<int>(type: "INTEGER", nullable: false),
                RestoreTestSchedule = table.Column<int>(type: "INTEGER", nullable: false),
                RecoveryPointObjective = table.Column<int>(type: "INTEGER", nullable: false),
                RecoveryTimeObjective = table.Column<int>(type: "INTEGER", nullable: false),
                FreeSpaceWarningBytes = table.Column<long>(type: "INTEGER", nullable: false),
                NotificationEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BackupPolicies", x => x.BackupPolicyId);
            });

        migrationBuilder.CreateTable(
            name: "OperationAuditEntries",
            columns: table => new
            {
                OperationAuditEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Action = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                Actor = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                DatabaseReference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Summary = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OperationAuditEntries", x => x.OperationAuditEntryId);
            });

        migrationBuilder.CreateTable(
            name: "BackupRuns",
            columns: table => new
            {
                BackupRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                BackupPolicyId = table.Column<Guid>(type: "TEXT", nullable: false),
                StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                CompletedAt = table.Column<long>(type: "INTEGER", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                StorageReference = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                Checksum = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: true),
                RetainUntil = table.Column<long>(type: "INTEGER", nullable: true),
                FailureReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                FreeSpaceBytes = table.Column<long>(type: "INTEGER", nullable: true),
                LowDiskSpaceWarning = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BackupRuns", x => x.BackupRunId);
                table.ForeignKey(
                    name: "FK_BackupRuns_BackupPolicies_BackupPolicyId",
                    column: x => x.BackupPolicyId,
                    principalTable: "BackupPolicies",
                    principalColumn: "BackupPolicyId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "RestoreOperations",
            columns: table => new
            {
                RestoreOperationId = table.Column<Guid>(type: "TEXT", nullable: false),
                BackupRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                RequestedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                TargetEnvironment = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                CompletedAt = table.Column<long>(type: "INTEGER", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                FailureReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ReplacedDatabasePath = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                DatabasePath = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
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
            name: "IX_BackupPolicies_DatabaseReference",
            table: "BackupPolicies",
            column: "DatabaseReference",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BackupRuns_BackupPolicyId_StartedAt",
            table: "BackupRuns",
            columns: new[] { "BackupPolicyId", "StartedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_OperationAuditEntries_OccurredAt",
            table: "OperationAuditEntries",
            column: "OccurredAt");

        migrationBuilder.CreateIndex(
            name: "IX_RestoreOperations_BackupRunId_StartedAt",
            table: "RestoreOperations",
            columns: new[] { "BackupRunId", "StartedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OperationAuditEntries");

        migrationBuilder.DropTable(
            name: "RestoreOperations");

        migrationBuilder.DropTable(
            name: "BackupRuns");

        migrationBuilder.DropTable(
            name: "BackupPolicies");
    }
}
