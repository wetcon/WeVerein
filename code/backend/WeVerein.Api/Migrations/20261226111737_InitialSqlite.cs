using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261226111737_InitialSqlite : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AspNetRoles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "BackupRuns",
            columns: table => new
            {
                BackupRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                DatabaseReference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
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
            name: "Organizations",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Abbreviation = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                LegalName = table.Column<string>(type: "TEXT", maxLength: 250, nullable: true),
                Address = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ContactEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                TimeZone = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, defaultValue: "UTC"),
                Language = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false, defaultValue: "de"),
                Settings = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                NextMemberNumber = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Organizations", x => x.OrganizationId);
            });

        migrationBuilder.CreateTable(
            name: "AspNetRoleClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false),
                ClaimType = table.Column<string>(type: "TEXT", nullable: true),
                ClaimValue = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AdmissionForms",
            columns: table => new
            {
                AdmissionFormId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Fields = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                FreeText = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                TargetGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                IsPublished = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                ConfirmationTemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdmissionForms", x => x.AdmissionFormId);
                table.ForeignKey(
                    name: "FK_AdmissionForms_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AdmissionRequests",
            columns: table => new
            {
                AdmissionRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdmissionFormId = table.Column<Guid>(type: "TEXT", nullable: true),
                TargetGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                DepartmentIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                MemberData = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                SubmittedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                ReviewedBy = table.Column<Guid>(type: "TEXT", nullable: true),
                ReviewedAt = table.Column<long>(type: "INTEGER", nullable: true),
                DecisionNote = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                SubmissionKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdmissionRequests", x => x.AdmissionRequestId);
                table.ForeignKey(
                    name: "FK_AdmissionRequests_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUsers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FirstName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LastName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false, defaultValue: "Active"),
                LastLoginAt = table.Column<long>(type: "INTEGER", nullable: true),
                UserName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                NormalizedUserName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                Email = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                NormalizedEmail = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                EmailConfirmed = table.Column<bool>(type: "INTEGER", nullable: false),
                PasswordHash = table.Column<string>(type: "TEXT", nullable: true),
                SecurityStamp = table.Column<string>(type: "TEXT", nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "TEXT", nullable: true),
                PhoneNumber = table.Column<string>(type: "TEXT", nullable: true),
                PhoneNumberConfirmed = table.Column<bool>(type: "INTEGER", nullable: false),
                TwoFactorEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                LockoutEnd = table.Column<long>(type: "INTEGER", nullable: true),
                LockoutEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                AccessFailedCount = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                table.UniqueConstraint("AK_AspNetUsers_OrganizationId_Id", x => new { x.OrganizationId, x.Id });
                table.ForeignKey(
                    name: "FK_AspNetUsers_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AssistantWebSources",
            columns: table => new
            {
                AssistantWebSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Url = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                LastIndexedAt = table.Column<long>(type: "INTEGER", nullable: true),
                LastIndexError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AssistantWebSources", x => x.AssistantWebSourceId);
                table.ForeignKey(
                    name: "FK_AssistantWebSources_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CustomFieldDefinitions",
            columns: table => new
            {
                CustomFieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Label = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                FieldType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IsRequired = table.Column<bool>(type: "INTEGER", nullable: false),
                IsVisibleInPortal = table.Column<bool>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomFieldDefinitions", x => x.CustomFieldId);
                table.UniqueConstraint("AK_CustomFieldDefinitions_OrganizationId_CustomFieldId", x => new { x.OrganizationId, x.CustomFieldId });
                table.ForeignKey(
                    name: "FK_CustomFieldDefinitions_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DataQualityIssues",
            columns: table => new
            {
                DataQualityIssueId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                Code = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                IsResolved = table.Column<bool>(type: "INTEGER", nullable: false),
                DetectedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ResolvedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataQualityIssues", x => x.DataQualityIssueId);
                table.ForeignKey(
                    name: "FK_DataQualityIssues_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DfbNetImportDrafts",
            columns: table => new
            {
                DfbNetImportDraftId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ExternalNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                SourceData = table.Column<string>(type: "TEXT", nullable: false),
                Issues = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DfbNetImportDrafts", x => x.DfbNetImportDraftId);
                table.ForeignKey(
                    name: "FK_DfbNetImportDrafts_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EmailLogs",
            columns: table => new
            {
                EmailLogId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Recipient = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                Subject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                SentAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Module = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                RelatedEntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                RelatedEntityId = table.Column<Guid>(type: "TEXT", nullable: true),
                Body = table.Column<string>(type: "text", nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmailLogs", x => x.EmailLogId);
                table.ForeignKey(
                    name: "FK_EmailLogs_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EmailTemplates",
            columns: table => new
            {
                EmailTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                Subject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Body = table.Column<string>(type: "text", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmailTemplates", x => x.EmailTemplateId);
                table.ForeignKey(
                    name: "FK_EmailTemplates_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EventInvitations",
            columns: table => new
            {
                EventInvitationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                RequestedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                InvitedAt = table.Column<long>(type: "INTEGER", nullable: false),
                RecipientCount = table.Column<int>(type: "INTEGER", nullable: false),
                SkippedCount = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventInvitations", x => x.EventInvitationId);
                table.ForeignKey(
                    name: "FK_EventInvitations_Organizations_OrganizationId",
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
            name: "FeePlans",
            columns: table => new
            {
                FeePlanId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                BillingInterval = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                ProrationRule = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeePlans", x => x.FeePlanId);
                table.UniqueConstraint("AK_FeePlans_OrganizationId_FeePlanId", x => new { x.OrganizationId, x.FeePlanId });
                table.ForeignKey(
                    name: "FK_FeePlans_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FileFolders",
            columns: table => new
            {
                FileFolderId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ParentFolderId = table.Column<Guid>(type: "TEXT", nullable: true),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE"),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ModifiedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileFolders", x => x.FileFolderId);
                table.UniqueConstraint("AK_FileFolders_OrganizationId_FileFolderId", x => new { x.OrganizationId, x.FileFolderId });
                table.ForeignKey(
                    name: "FK_FileFolders_FileFolders_OrganizationId_ParentFolderId",
                    columns: x => new { x.OrganizationId, x.ParentFolderId },
                    principalTable: "FileFolders",
                    principalColumns: new[] { "OrganizationId", "FileFolderId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FileFolders_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FinancialAccounts",
            columns: table => new
            {
                FinancialAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                AccountType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                OpeningBalance = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FinancialAccounts", x => x.FinancialAccountId);
                table.UniqueConstraint("AK_FinancialAccounts_OrganizationId_FinancialAccountId", x => new { x.OrganizationId, x.FinancialAccountId });
                table.ForeignKey(
                    name: "FK_FinancialAccounts_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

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
            name: "Locations",
            columns: table => new
            {
                LocationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Address = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                Capacity = table.Column<int>(type: "INTEGER", nullable: true),
                IsBookable = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Locations", x => x.LocationId);
                table.UniqueConstraint("AK_Locations_OrganizationId_LocationId", x => new { x.OrganizationId, x.LocationId });
                table.ForeignKey(
                    name: "FK_Locations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberInvitationBatches",
            columns: table => new
            {
                MemberInvitationBatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                RetryOfMemberInvitationBatchId = table.Column<Guid>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                StartedAt = table.Column<long>(type: "INTEGER", nullable: true),
                CompletedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberInvitationBatches", x => x.MemberInvitationBatchId);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatches_MemberInvitationBatches_RetryOfMemberInvitationBatchId",
                    column: x => x.RetryOfMemberInvitationBatchId,
                    principalTable: "MemberInvitationBatches",
                    principalColumn: "MemberInvitationBatchId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatches_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Members",
            columns: table => new
            {
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberNumber = table.Column<long>(type: "INTEGER", nullable: true),
                MemberType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                FirstName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LastName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                CompanyName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                BirthDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                Gender = table.Column<string>(type: "TEXT", maxLength: 1, nullable: true),
                AddressStreet = table.Column<string>(type: "TEXT", nullable: true),
                AddressCity = table.Column<string>(type: "TEXT", nullable: true),
                AddressPostalCode = table.Column<string>(type: "TEXT", nullable: true),
                PrimaryEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                Phone = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Mobile = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                EntryDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                ExitDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CustomFieldValues = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                GroupIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                PaysForOthers = table.Column<bool>(type: "INTEGER", nullable: false),
                HasNoBankAccount = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                EmailConsentStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "Unknown"),
                AutomatedEmailsEnabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Members", x => x.MemberId);
                table.UniqueConstraint("AK_Members_OrganizationId_MemberId", x => new { x.OrganizationId, x.MemberId });
                table.ForeignKey(
                    name: "FK_Members_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberStatisticEvaluations",
            columns: table => new
            {
                MemberStatisticEvaluationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberStatisticTemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                TemplateName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                TemplateDefinition = table.Column<string>(type: "TEXT", nullable: false),
                CutoffDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                Scope = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Groups = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                Result = table.Column<string>(type: "TEXT", nullable: false),
                DataNotes = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberStatisticEvaluations", x => x.MemberStatisticEvaluationId);
                table.ForeignKey(
                    name: "FK_MemberStatisticEvaluations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberStatisticTemplates",
            columns: table => new
            {
                MemberStatisticTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                CalculationMethod = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IncludeGenderBreakdown = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberStatisticTemplates", x => x.MemberStatisticTemplateId);
                table.ForeignKey(
                    name: "FK_MemberStatisticTemplates_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "NotificationLogs",
            columns: table => new
            {
                NotificationLogId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                RecipientId = table.Column<Guid>(type: "TEXT", nullable: false),
                Channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                RelatedEntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                RelatedEntityId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NotificationLogs", x => x.NotificationLogId);
                table.ForeignKey(
                    name: "FK_NotificationLogs_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationLogos",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                ImageData = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationLogos", x => x.OrganizationId);
                table.ForeignKey(
                    name: "FK_OrganizationLogos_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationOllamaSettings",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                BaseUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Model = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                EmbeddingModel = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedBy = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationOllamaSettings", x => x.OrganizationId);
                table.ForeignKey(
                    name: "FK_OrganizationOllamaSettings_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationRoles",
            columns: table => new
            {
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Permissions = table.Column<string>(type: "TEXT", nullable: false),
                IsSystemRole = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationRoles", x => x.RoleId);
                table.UniqueConstraint("AK_OrganizationRoles_OrganizationId_RoleId", x => new { x.OrganizationId, x.RoleId });
                table.ForeignKey(
                    name: "FK_OrganizationRoles_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationSmtpSettings",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Host = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                Port = table.Column<int>(type: "INTEGER", nullable: false),
                From = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                PublicBaseUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Username = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                EncryptedPassword = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedBy = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationSmtpSettings", x => x.OrganizationId);
                table.ForeignKey(
                    name: "FK_OrganizationSmtpSettings_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Participants",
            columns: table => new
            {
                ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FirstName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LastName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                CompanyName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                Phone = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                AddressStreet = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                AddressCity = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                AddressPostalCode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                ContactDeletedAt = table.Column<long>(type: "INTEGER", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Participants", x => x.ParticipantId);
                table.UniqueConstraint("AK_Participants_OrganizationId_ParticipantId", x => new { x.OrganizationId, x.ParticipantId });
                table.ForeignKey(
                    name: "FK_Participants_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PasswordResetTokens",
            columns: table => new
            {
                PasswordResetTokenId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AccountType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                TokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PasswordResetTokens", x => x.PasswordResetTokenId);
                table.ForeignKey(
                    name: "FK_PasswordResetTokens_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Polls",
            columns: table => new
            {
                PollId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                SelectionMode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Visibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                TargetGroupIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                OpensAt = table.Column<long>(type: "INTEGER", nullable: false),
                ClosesAt = table.Column<long>(type: "INTEGER", nullable: false),
                ResultVisibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                IsAnonymous = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Polls", x => x.PollId);
                table.UniqueConstraint("AK_Polls_OrganizationId_PollId", x => new { x.OrganizationId, x.PollId });
                table.ForeignKey(
                    name: "FK_Polls_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AdministratorInvitations",
            columns: table => new
            {
                AdministratorInvitationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                FirstName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LastName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                InvitedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                TokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                RoleIds = table.Column<string>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false),
                AcceptedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdministratorInvitations", x => x.AdministratorInvitationId);
                table.ForeignKey(
                    name: "FK_AdministratorInvitations_AspNetUsers_OrganizationId_InvitedBy",
                    columns: x => new { x.OrganizationId, x.InvitedBy },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AdministratorInvitations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                ClaimType = table.Column<string>(type: "TEXT", nullable: true),
                ClaimValue = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserLogins",
            columns: table => new
            {
                LoginProvider = table.Column<string>(type: "TEXT", nullable: false),
                ProviderKey = table.Column<string>(type: "TEXT", nullable: false),
                ProviderDisplayName = table.Column<string>(type: "TEXT", nullable: true),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                table.ForeignKey(
                    name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserRoles",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserTokens",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                LoginProvider = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                table.ForeignKey(
                    name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AuditEntries",
            columns: table => new
            {
                AuditEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: false),
                Action = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                ChangeSummary = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEntries", x => x.AuditEntryId);
                table.ForeignKey(
                    name: "FK_AuditEntries_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AuditEntries_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BlsvDivisionImports",
            columns: table => new
            {
                BlsvDivisionImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ImportedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ImportedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                RowCount = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlsvDivisionImports", x => x.BlsvDivisionImportId);
                table.ForeignKey(
                    name: "FK_BlsvDivisionImports_AspNetUsers_OrganizationId_ImportedBy",
                    columns: x => new { x.OrganizationId, x.ImportedBy },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BlsvDivisionImports_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DashboardPreferences",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: false),
                Widgets = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DashboardPreferences", x => new { x.OrganizationId, x.AdministratorId });
                table.ForeignKey(
                    name: "FK_DashboardPreferences_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "LoginEntries",
            columns: table => new
            {
                LoginEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Result = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Device = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LoginEntries", x => x.LoginEntryId);
                table.ForeignKey(
                    name: "FK_LoginEntries_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberTablePreferences",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: false),
                VisibleColumns = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                SortField = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                SortDirection = table.Column<string>(type: "TEXT", maxLength: 4, nullable: false),
                PageSize = table.Column<int>(type: "INTEGER", nullable: false),
                FrozenColumn = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberTablePreferences", x => new { x.OrganizationId, x.AdministratorId });
                table.ForeignKey(
                    name: "FK_MemberTablePreferences_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RecycleBinEntries",
            columns: table => new
            {
                RecycleBinEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                EntityData = table.Column<string>(type: "TEXT", nullable: false),
                DeletedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<long>(type: "INTEGER", nullable: false),
                IsPermanentlyDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecycleBinEntries", x => x.RecycleBinEntryId);
                table.ForeignKey(
                    name: "FK_RecycleBinEntries_AspNetUsers_OrganizationId_DeletedBy",
                    columns: x => new { x.OrganizationId, x.DeletedBy },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AssistantKnowledgeChunks",
            columns: table => new
            {
                AssistantKnowledgeChunkId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                Url = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Content = table.Column<string>(type: "text", nullable: false),
                Embedding = table.Column<string>(type: "text", nullable: true),
                IndexedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AssistantKnowledgeChunks", x => x.AssistantKnowledgeChunkId);
                table.ForeignKey(
                    name: "FK_AssistantKnowledgeChunks_AssistantWebSources_SourceId",
                    column: x => x.SourceId,
                    principalTable: "AssistantWebSources",
                    principalColumn: "AssistantWebSourceId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AssistantKnowledgeChunks_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CustomFieldValues",
            columns: table => new
            {
                CustomFieldValueId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CustomFieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                EntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                Value = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomFieldValues", x => x.CustomFieldValueId);
                table.ForeignKey(
                    name: "FK_CustomFieldValues_CustomFieldDefinitions_OrganizationId_CustomFieldId",
                    columns: x => new { x.OrganizationId, x.CustomFieldId },
                    principalTable: "CustomFieldDefinitions",
                    principalColumns: new[] { "OrganizationId", "CustomFieldId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AutomatedEmailRules",
            columns: table => new
            {
                AutomatedEmailRuleId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                TriggerType = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                TemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                SendOffsetDays = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AutomatedEmailRules", x => x.AutomatedEmailRuleId);
                table.ForeignKey(
                    name: "FK_AutomatedEmailRules_EmailTemplates_TemplateId",
                    column: x => x.TemplateId,
                    principalTable: "EmailTemplates",
                    principalColumn: "EmailTemplateId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AutomatedEmailRules_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EmailCampaigns",
            columns: table => new
            {
                EmailCampaignId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                EmailTemplateId = table.Column<Guid>(type: "TEXT", nullable: true),
                Subject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Body = table.Column<string>(type: "text", nullable: false),
                RecipientFilter = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                ScheduledAt = table.Column<long>(type: "INTEGER", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmailCampaigns", x => x.EmailCampaignId);
                table.ForeignKey(
                    name: "FK_EmailCampaigns_EmailTemplates_EmailTemplateId",
                    column: x => x.EmailTemplateId,
                    principalTable: "EmailTemplates",
                    principalColumn: "EmailTemplateId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EmailCampaigns_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FileEntries",
            columns: table => new
            {
                FileEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FolderId = table.Column<Guid>(type: "TEXT", nullable: true),
                Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false, collation: "NOCASE"),
                StorageKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                MimeType = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                Content = table.Column<byte[]>(type: "BLOB", nullable: false),
                UploadedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                ExpiresOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                PublicToken = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ModifiedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileEntries", x => x.FileEntryId);
                table.UniqueConstraint("AK_FileEntries_OrganizationId_FileEntryId", x => new { x.OrganizationId, x.FileEntryId });
                table.ForeignKey(
                    name: "FK_FileEntries_FileFolders_OrganizationId_FolderId",
                    columns: x => new { x.OrganizationId, x.FolderId },
                    principalTable: "FileFolders",
                    principalColumns: new[] { "OrganizationId", "FileFolderId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FileEntries_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FinancialTransactions",
            columns: table => new
            {
                TransactionId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FinancialAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                BookingDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                Direction = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Purpose = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FinancialTransactions", x => x.TransactionId);
                table.ForeignKey(
                    name: "FK_FinancialTransactions_FinancialAccounts_OrganizationId_FinancialAccountId",
                    columns: x => new { x.OrganizationId, x.FinancialAccountId },
                    principalTable: "FinancialAccounts",
                    principalColumns: new[] { "OrganizationId", "FinancialAccountId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Courses",
            columns: table => new
            {
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: true),
                Category = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                LocationText = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                LeaderName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                MemberPrice = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                ExternalPrice = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                MinParticipants = table.Column<int>(type: "INTEGER", nullable: false),
                MaxParticipants = table.Column<int>(type: "INTEGER", nullable: false),
                RegistrationDeadline = table.Column<long>(type: "INTEGER", nullable: false),
                CancellationFee = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                RequiresParticipationProof = table.Column<bool>(type: "INTEGER", nullable: false),
                FormFields = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                IsPublished = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Courses", x => x.CourseId);
                table.UniqueConstraint("AK_Courses_OrganizationId_CourseId", x => new { x.OrganizationId, x.CourseId });
                table.ForeignKey(
                    name: "FK_Courses_Locations_OrganizationId_LocationId",
                    columns: x => new { x.OrganizationId, x.LocationId },
                    principalTable: "Locations",
                    principalColumns: new[] { "OrganizationId", "LocationId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Courses_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Events",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: true),
                StartsAt = table.Column<long>(type: "INTEGER", nullable: false),
                EndsAt = table.Column<long>(type: "INTEGER", nullable: false),
                LocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                LocationText = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Visibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "Internal"),
                TargetGroupIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                Capacity = table.Column<int>(type: "INTEGER", nullable: true),
                OrganizerId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Events", x => x.EventId);
                table.UniqueConstraint("AK_Events_OrganizationId_EventId", x => new { x.OrganizationId, x.EventId });
                table.ForeignKey(
                    name: "FK_Events_Locations_OrganizationId_LocationId",
                    columns: x => new { x.OrganizationId, x.LocationId },
                    principalTable: "Locations",
                    principalColumns: new[] { "OrganizationId", "LocationId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Events_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberInvitationBatchItems",
            columns: table => new
            {
                MemberInvitationBatchItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberInvitationBatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Reason = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ProcessedAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberInvitationBatchItems", x => x.MemberInvitationBatchItemId);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatchItems_MemberInvitationBatches_MemberInvitationBatchId",
                    column: x => x.MemberInvitationBatchId,
                    principalTable: "MemberInvitationBatches",
                    principalColumn: "MemberInvitationBatchId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberInvitationBatchItems_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Contacts",
            columns: table => new
            {
                ContactId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ContactType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                FirstName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LastName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                CompanyName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                Phone = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Address = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                Notes = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: true),
                EmailConsentStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "Unknown")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Contacts", x => x.ContactId);
                table.ForeignKey(
                    name: "FK_Contacts_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Contacts_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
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

        migrationBuilder.CreateTable(
            name: "DfbNetImportIdentities",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ExternalNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                SourceData = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DfbNetImportIdentities", x => new { x.OrganizationId, x.ExternalNumber });
                table.ForeignKey(
                    name: "FK_DfbNetImportIdentities_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DfbNetImportSources",
            columns: table => new
            {
                DfbNetImportSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                ExternalNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                SourceData = table.Column<string>(type: "TEXT", nullable: false),
                ImportedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DfbNetImportSources", x => x.DfbNetImportSourceId);
                table.ForeignKey(
                    name: "FK_DfbNetImportSources_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ForumThreads",
            columns: table => new
            {
                ForumThreadId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Visibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                TargetGroupIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ForumThreads", x => x.ForumThreadId);
                table.UniqueConstraint("AK_ForumThreads_OrganizationId_ForumThreadId", x => new { x.OrganizationId, x.ForumThreadId });
                table.ForeignKey(
                    name: "FK_ForumThreads_Members_OrganizationId_CreatedBy",
                    columns: x => new { x.OrganizationId, x.CreatedBy },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ForumThreads_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberAccounts",
            columns: table => new
            {
                MemberAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                NormalizedEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: false),
                PasswordHash = table.Column<string>(type: "TEXT", nullable: true),
                InvitationHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                InvitationExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                VerifiedAt = table.Column<long>(type: "INTEGER", nullable: true),
                IsBlocked = table.Column<bool>(type: "INTEGER", nullable: false),
                FailedLogins = table.Column<int>(type: "INTEGER", nullable: false),
                LockedUntil = table.Column<long>(type: "INTEGER", nullable: true),
                SecurityStamp = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberAccounts", x => x.MemberAccountId);
                table.ForeignKey(
                    name: "FK_MemberAccounts_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberBankAccounts",
            columns: table => new
            {
                MemberBankAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ExternalPayerId = table.Column<Guid>(type: "TEXT", nullable: true),
                AccountHolder = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Iban = table.Column<string>(type: "TEXT", maxLength: 34, nullable: true),
                Bic = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                BankName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberBankAccounts", x => x.MemberBankAccountId);
                table.UniqueConstraint("AK_MemberBankAccounts_OrganizationId_MemberBankAccountId", x => new { x.OrganizationId, x.MemberBankAccountId });
                table.CheckConstraint("CK_MemberBankAccounts_ExactlyOnePayer", "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)");
                table.CheckConstraint("CK_MemberBankAccounts_Identifier", "\"Iban\" IS NOT NULL OR \"AccountHolder\" IS NOT NULL");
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

        migrationBuilder.CreateTable(
            name: "MemberImportIdentities",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                RowHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberImportIdentities", x => new { x.OrganizationId, x.RowHash });
                table.ForeignKey(
                    name: "FK_MemberImportIdentities_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberRequests",
            columns: table => new
            {
                MemberRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                RequestType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Payload = table.Column<string>(type: "TEXT", nullable: false),
                SubmittedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                ReviewedBy = table.Column<Guid>(type: "TEXT", nullable: true),
                ReviewedAt = table.Column<long>(type: "INTEGER", nullable: true),
                DecisionNote = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberRequests", x => x.MemberRequestId);
                table.ForeignKey(
                    name: "FK_MemberRequests_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberRequests_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Memberships",
            columns: table => new
            {
                MembershipId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                StartDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                EndDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                GroupIds = table.Column<string>(type: "TEXT", nullable: false),
                FeePlanId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Memberships", x => x.MembershipId);
                table.ForeignKey(
                    name: "FK_Memberships_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PortalPreferences",
            columns: table => new
            {
                PortalPreferenceId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                NotificationSettings = table.Column<string>(type: "TEXT", nullable: false),
                VisibleProfileFields = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PortalPreferences", x => x.PortalPreferenceId);
                table.ForeignKey(
                    name: "FK_PortalPreferences_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PortalPreferences_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberStatisticAgeTiers",
            columns: table => new
            {
                MemberStatisticAgeTierId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberStatisticTemplateId = table.Column<Guid>(type: "TEXT", nullable: false),
                AgeFrom = table.Column<int>(type: "INTEGER", nullable: false),
                AgeTo = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberStatisticAgeTiers", x => x.MemberStatisticAgeTierId);
                table.ForeignKey(
                    name: "FK_MemberStatisticAgeTiers_MemberStatisticTemplates_MemberStatisticTemplateId",
                    column: x => x.MemberStatisticTemplateId,
                    principalTable: "MemberStatisticTemplates",
                    principalColumn: "MemberStatisticTemplateId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AdministratorRoleAssignments",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: false),
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdministratorRoleAssignments", x => new { x.OrganizationId, x.AdministratorId, x.RoleId });
                table.ForeignKey(
                    name: "FK_AdministratorRoleAssignments_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AdministratorRoleAssignments_OrganizationRoles_OrganizationId_RoleId",
                    columns: x => new { x.OrganizationId, x.RoleId },
                    principalTable: "OrganizationRoles",
                    principalColumns: new[] { "OrganizationId", "RoleId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PollOptions",
            columns: table => new
            {
                PollOptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                PollId = table.Column<Guid>(type: "TEXT", nullable: false),
                Text = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PollOptions", x => x.PollOptionId);
                table.ForeignKey(
                    name: "FK_PollOptions_Polls_PollId",
                    column: x => x.PollId,
                    principalTable: "Polls",
                    principalColumn: "PollId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BlsvDivisionEntries",
            columns: table => new
            {
                BlsvDivisionEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                BlsvDivisionImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                SportName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                AssociationName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                DivisionCode = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlsvDivisionEntries", x => x.BlsvDivisionEntryId);
                table.ForeignKey(
                    name: "FK_BlsvDivisionEntries_BlsvDivisionImports_BlsvDivisionImportId",
                    column: x => x.BlsvDivisionImportId,
                    principalTable: "BlsvDivisionImports",
                    principalColumn: "BlsvDivisionImportId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AutomatedEmailDispatches",
            columns: table => new
            {
                AutomatedEmailDispatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                AutomatedEmailRuleId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                TriggerType = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                OccasionDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                ScheduledSendDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ProcessedAt = table.Column<long>(type: "INTEGER", nullable: true),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AutomatedEmailDispatches", x => x.AutomatedEmailDispatchId);
                table.ForeignKey(
                    name: "FK_AutomatedEmailDispatches_AutomatedEmailRules_AutomatedEmailRuleId",
                    column: x => x.AutomatedEmailRuleId,
                    principalTable: "AutomatedEmailRules",
                    principalColumn: "AutomatedEmailRuleId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AutomatedEmailDispatches_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AutomatedEmailDispatches_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseLeaderAssignments",
            columns: table => new
            {
                CourseLeaderAssignmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseLeaderAssignments", x => x.CourseLeaderAssignmentId);
                table.ForeignKey(
                    name: "FK_CourseLeaderAssignments_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CourseLeaderAssignments_Courses_OrganizationId_CourseId",
                    columns: x => new { x.OrganizationId, x.CourseId },
                    principalTable: "Courses",
                    principalColumns: new[] { "OrganizationId", "CourseId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CourseSessions",
            columns: table => new
            {
                CourseSessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                StartsAt = table.Column<long>(type: "INTEGER", nullable: false),
                EndsAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseSessions", x => x.CourseSessionId);
                table.UniqueConstraint("AK_CourseSessions_OrganizationId_CourseSessionId", x => new { x.OrganizationId, x.CourseSessionId });
                table.ForeignKey(
                    name: "FK_CourseSessions_Courses_OrganizationId_CourseId",
                    columns: x => new { x.OrganizationId, x.CourseId },
                    principalTable: "Courses",
                    principalColumns: new[] { "OrganizationId", "CourseId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "EventParticipations",
            columns: table => new
            {
                EventParticipationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                RespondedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventParticipations", x => x.EventParticipationId);
                table.ForeignKey(
                    name: "FK_EventParticipations_Events_OrganizationId_EventId",
                    columns: x => new { x.OrganizationId, x.EventId },
                    principalTable: "Events",
                    principalColumns: new[] { "OrganizationId", "EventId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EventParticipations_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EventParticipations_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Meetings",
            columns: table => new
            {
                MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                Agenda = table.Column<string>(type: "TEXT", nullable: false),
                Minutes = table.Column<string>(type: "text", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                PublishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                VideoMeetingUrl = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Meetings", x => x.MeetingId);
                table.UniqueConstraint("AK_Meetings_OrganizationId_MeetingId", x => new { x.OrganizationId, x.MeetingId });
                table.ForeignKey(
                    name: "FK_Meetings_Events_OrganizationId_EventId",
                    columns: x => new { x.OrganizationId, x.EventId },
                    principalTable: "Events",
                    principalColumns: new[] { "OrganizationId", "EventId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ForumPosts",
            columns: table => new
            {
                ForumPostId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ForumThreadId = table.Column<Guid>(type: "TEXT", nullable: false),
                AuthorId = table.Column<Guid>(type: "TEXT", nullable: false),
                Body = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ForumPosts", x => x.ForumPostId);
                table.ForeignKey(
                    name: "FK_ForumPosts_ForumThreads_OrganizationId_ForumThreadId",
                    columns: x => new { x.OrganizationId, x.ForumThreadId },
                    principalTable: "ForumThreads",
                    principalColumns: new[] { "OrganizationId", "ForumThreadId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ForumPosts_Members_OrganizationId_AuthorId",
                    columns: x => new { x.OrganizationId, x.AuthorId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ForumPosts_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MemberLoginEntries",
            columns: table => new
            {
                MemberLoginEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Result = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Device = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberLoginEntries", x => x.MemberLoginEntryId);
                table.ForeignKey(
                    name: "FK_MemberLoginEntries_MemberAccounts_MemberAccountId",
                    column: x => x.MemberAccountId,
                    principalTable: "MemberAccounts",
                    principalColumn: "MemberAccountId",
                    onDelete: ReferentialAction.Cascade);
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

        migrationBuilder.CreateTable(
            name: "PollVotes",
            columns: table => new
            {
                PollVoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                PollId = table.Column<Guid>(type: "TEXT", nullable: false),
                PollOptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                VoterMemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                SubmittedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PollVotes", x => x.PollVoteId);
                table.ForeignKey(
                    name: "FK_PollVotes_PollOptions_PollOptionId",
                    column: x => x.PollOptionId,
                    principalTable: "PollOptions",
                    principalColumn: "PollOptionId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PollVotes_Polls_PollId",
                    column: x => x.PollId,
                    principalTable: "Polls",
                    principalColumn: "PollId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MeetingAttachments",
            columns: table => new
            {
                MeetingAttachmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                FileData = table.Column<byte[]>(type: "BLOB", nullable: false),
                UploadedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UploadedBy = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MeetingAttachments", x => x.MeetingAttachmentId);
                table.ForeignKey(
                    name: "FK_MeetingAttachments_Meetings_OrganizationId_MeetingId",
                    columns: x => new { x.OrganizationId, x.MeetingId },
                    principalTable: "Meetings",
                    principalColumns: new[] { "OrganizationId", "MeetingId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MeetingAttachments_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Resolutions",
            columns: table => new
            {
                ResolutionId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                Text = table.Column<string>(type: "text", nullable: false),
                Result = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                DecidedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Resolutions", x => x.ResolutionId);
                table.ForeignKey(
                    name: "FK_Resolutions_Meetings_OrganizationId_MeetingId",
                    columns: x => new { x.OrganizationId, x.MeetingId },
                    principalTable: "Meetings",
                    principalColumns: new[] { "OrganizationId", "MeetingId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Resolutions_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DirectDebitMandateDocuments",
            columns: table => new
            {
                DirectDebitMandateId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                FileData = table.Column<byte[]>(type: "BLOB", nullable: false),
                UploadedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DirectDebitMandateDocuments", x => x.DirectDebitMandateId);
                table.ForeignKey(
                    name: "FK_DirectDebitMandateDocuments_DirectDebitMandates_DirectDebitMandateId",
                    column: x => x.DirectDebitMandateId,
                    principalTable: "DirectDebitMandates",
                    principalColumn: "DirectDebitMandateId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BlsvGroupMatchResults",
            columns: table => new
            {
                BlsvGroupMatchResultId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                BlsvDivisionImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                MatchedSportName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                MatchedAssociationName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                MatchedDivisionCode = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                Candidates = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlsvGroupMatchResults", x => x.BlsvGroupMatchResultId);
                table.ForeignKey(
                    name: "FK_BlsvGroupMatchResults_BlsvDivisionImports_BlsvDivisionImportId",
                    column: x => x.BlsvDivisionImportId,
                    principalTable: "BlsvDivisionImports",
                    principalColumn: "BlsvDivisionImportId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ChatMemberships",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ChatRoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                JoinedAt = table.Column<long>(type: "INTEGER", nullable: false),
                LastReadAt = table.Column<long>(type: "INTEGER", nullable: true),
                Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatMemberships", x => new { x.OrganizationId, x.ChatRoomId, x.MemberId });
                table.ForeignKey(
                    name: "FK_ChatMemberships_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ChatMessages",
            columns: table => new
            {
                ChatMessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ChatRoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                SenderId = table.Column<Guid>(type: "TEXT", nullable: false),
                Body = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                SentAt = table.Column<long>(type: "INTEGER", nullable: false),
                AttachmentIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                ReportStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "None"),
                ReportedByMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ReportedAt = table.Column<long>(type: "INTEGER", nullable: true),
                ReportReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                IsHidden = table.Column<bool>(type: "INTEGER", nullable: false),
                HiddenAt = table.Column<long>(type: "INTEGER", nullable: true),
                HiddenBy = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatMessages", x => x.ChatMessageId);
                table.ForeignKey(
                    name: "FK_ChatMessages_Members_OrganizationId_SenderId",
                    columns: x => new { x.OrganizationId, x.SenderId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ChatMessages_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ChatRooms",
            columns: table => new
            {
                ChatRoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                RoomType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                PostingPolicy = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                ReactionPolicy = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                IsPublic = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatRooms", x => x.ChatRoomId);
                table.UniqueConstraint("AK_ChatRooms_OrganizationId_ChatRoomId", x => new { x.OrganizationId, x.ChatRoomId });
                table.ForeignKey(
                    name: "FK_ChatRooms_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ContributionAgeTiers",
            columns: table => new
            {
                ContributionAgeTierId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                AgeFrom = table.Column<int>(type: "INTEGER", nullable: false),
                AgeTo = table.Column<int>(type: "INTEGER", nullable: true),
                AnnualAmount = table.Column<decimal>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionAgeTiers", x => x.ContributionAgeTierId);
            });

        migrationBuilder.CreateTable(
            name: "ContributionClaimEvents",
            columns: table => new
            {
                ContributionClaimEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionClaimId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                Kind = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionClaimEvents", x => x.ContributionClaimEventId);
                table.ForeignKey(
                    name: "FK_ContributionClaimEvents_Organizations_OrganizationId",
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
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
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
                FeeExemptionHonorId = table.Column<Guid>(type: "TEXT", nullable: true),
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                PaidAt = table.Column<long>(type: "INTEGER", nullable: true),
                ReturnedAt = table.Column<long>(type: "INTEGER", nullable: true),
                FailureReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionClaims", x => x.ContributionClaimId);
                table.ForeignKey(
                    name: "FK_ContributionClaims_ExternalPayers_OrganizationId_ExternalPayerId",
                    columns: x => new { x.OrganizationId, x.ExternalPayerId },
                    principalTable: "ExternalPayers",
                    principalColumns: new[] { "OrganizationId", "ExternalPayerId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionClaims_Honors_OrganizationId_FeeExemptionHonorId",
                    columns: x => new { x.OrganizationId, x.FeeExemptionHonorId },
                    principalTable: "Honors",
                    principalColumns: new[] { "OrganizationId", "HonorId" },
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
            name: "ContributionGroupAssignments",
            columns: table => new
            {
                ContributionGroupAssignmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                ValidFrom = table.Column<DateOnly>(type: "TEXT", nullable: false),
                ValidUntil = table.Column<DateOnly>(type: "TEXT", nullable: true),
                AnnualAmountAtAssignment = table.Column<decimal>(type: "TEXT", nullable: true),
                EntryRuleAtAssignment = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CurrencyAtAssignment = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                IsChange = table.Column<bool>(type: "INTEGER", nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContributionGroupAssignments", x => x.ContributionGroupAssignmentId);
                table.ForeignKey(
                    name: "FK_ContributionGroupAssignments_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ContributionGroups",
            columns: table => new
            {
                ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                AnnualAmount = table.Column<decimal>(type: "TEXT", nullable: true),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                EntryRule = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                Scope = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "Main"),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                IsMandatory = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                IsFamilyContribution = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                MaxAdults = table.Column<int>(type: "INTEGER", nullable: true),
                MaxPersonsUpTo18 = table.Column<int>(type: "INTEGER", nullable: true),
                CreatedFromDfbNet = table.Column<bool>(type: "INTEGER", nullable: false),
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
            name: "Groups",
            columns: table => new
            {
                GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                ParentGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false),
                IsMainGroup = table.Column<bool>(type: "INTEGER", nullable: false),
                ContributionGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                ShowInAdmissionForm = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                SportDivisionCode = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                IsClubAssociationRelevant = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Groups", x => x.GroupId);
                table.UniqueConstraint("AK_Groups_OrganizationId_GroupId", x => new { x.OrganizationId, x.GroupId });
                table.ForeignKey(
                    name: "FK_Groups_ContributionGroups_OrganizationId_ContributionGroupId",
                    columns: x => new { x.OrganizationId, x.ContributionGroupId },
                    principalTable: "ContributionGroups",
                    principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Groups_Groups_OrganizationId_ParentGroupId",
                    columns: x => new { x.OrganizationId, x.ParentGroupId },
                    principalTable: "Groups",
                    principalColumns: new[] { "OrganizationId", "GroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Groups_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ContributionRuns",
            columns: table => new
            {
                ContributionRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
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
                    name: "FK_ContributionRuns_Groups_OrganizationId_GroupId",
                    columns: x => new { x.OrganizationId, x.GroupId },
                    principalTable: "Groups",
                    principalColumns: new[] { "OrganizationId", "GroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContributionRuns_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FileShares",
            columns: table => new
            {
                FileShareId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileEntryId = table.Column<Guid>(type: "TEXT", nullable: true),
                FileFolderId = table.Column<Guid>(type: "TEXT", nullable: true),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileShares", x => x.FileShareId);
                table.CheckConstraint("CK_FileShares_Target", "(\"FileEntryId\" IS NULL) <> (\"FileFolderId\" IS NULL)");
                table.ForeignKey(
                    name: "FK_FileShares_FileEntries_OrganizationId_FileEntryId",
                    columns: x => new { x.OrganizationId, x.FileEntryId },
                    principalTable: "FileEntries",
                    principalColumns: new[] { "OrganizationId", "FileEntryId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FileShares_FileFolders_OrganizationId_FileFolderId",
                    columns: x => new { x.OrganizationId, x.FileFolderId },
                    principalTable: "FileFolders",
                    principalColumns: new[] { "OrganizationId", "FileFolderId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FileShares_Groups_GroupId",
                    column: x => x.GroupId,
                    principalTable: "Groups",
                    principalColumn: "GroupId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FileShares_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "GroupAssignments",
            columns: table => new
            {
                GroupAssignmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                AdministratorId = table.Column<Guid>(type: "TEXT", nullable: true),
                ValidFrom = table.Column<DateOnly>(type: "TEXT", nullable: true),
                ValidUntil = table.Column<DateOnly>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GroupAssignments", x => x.GroupAssignmentId);
                table.CheckConstraint("CK_GroupAssignments_ExactlyOnePerson", "(\"MemberId\" IS NULL) <> (\"AdministratorId\" IS NULL)");
                table.ForeignKey(
                    name: "FK_GroupAssignments_AspNetUsers_OrganizationId_AdministratorId",
                    columns: x => new { x.OrganizationId, x.AdministratorId },
                    principalTable: "AspNetUsers",
                    principalColumns: new[] { "OrganizationId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GroupAssignments_Groups_OrganizationId_GroupId",
                    columns: x => new { x.OrganizationId, x.GroupId },
                    principalTable: "Groups",
                    principalColumns: new[] { "OrganizationId", "GroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GroupAssignments_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationTasks",
            columns: table => new
            {
                TaskId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: true),
                DueAt = table.Column<DateOnly>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                AssigneeIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationTasks", x => x.TaskId);
                table.UniqueConstraint("AK_OrganizationTasks_OrganizationId_TaskId", x => new { x.OrganizationId, x.TaskId });
                table.ForeignKey(
                    name: "FK_OrganizationTasks_Groups_OrganizationId_GroupId",
                    columns: x => new { x.OrganizationId, x.GroupId },
                    principalTable: "Groups",
                    principalColumns: new[] { "OrganizationId", "GroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_OrganizationTasks_Organizations_OrganizationId",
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

        migrationBuilder.CreateTable(
            name: "TaskComments",
            columns: table => new
            {
                TaskCommentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                TaskId = table.Column<Guid>(type: "TEXT", nullable: false),
                AuthorId = table.Column<Guid>(type: "TEXT", nullable: false),
                Body = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskComments", x => x.TaskCommentId);
                table.ForeignKey(
                    name: "FK_TaskComments_OrganizationTasks_OrganizationId_TaskId",
                    columns: x => new { x.OrganizationId, x.TaskId },
                    principalTable: "OrganizationTasks",
                    principalColumns: new[] { "OrganizationId", "TaskId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TaskComments_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CoursePaymentRuns",
            columns: table => new
            {
                CoursePaymentRunId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                PlannedCollectionDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                PaymentFileId = table.Column<Guid>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CoursePaymentRuns", x => x.CoursePaymentRunId);
                table.UniqueConstraint("AK_CoursePaymentRuns_OrganizationId_CoursePaymentRunId", x => new { x.OrganizationId, x.CoursePaymentRunId });
                table.ForeignKey(
                    name: "FK_CoursePaymentRuns_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CoursePaymentRuns_PaymentFiles_PaymentFileId",
                    column: x => x.PaymentFileId,
                    principalTable: "PaymentFiles",
                    principalColumn: "PaymentFileId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseEnrollments",
            columns: table => new
            {
                CourseEnrollmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ParticipantId = table.Column<Guid>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                PriceAtEnrollment = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                CancellationFee = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                PayerMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                PayerName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                PayerEmail = table.Column<string>(type: "TEXT", maxLength: 320, nullable: true),
                PayerInvoiceAddress = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                PayerIban = table.Column<string>(type: "TEXT", maxLength: 34, nullable: true),
                PayerAccountHolder = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                PayerBic = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                PayerMandateReference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                PayerMandateGrantedAt = table.Column<DateOnly>(type: "TEXT", nullable: true),
                Answers = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'{}'"),
                ConfirmationTokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                ConfirmationTokenExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                PaymentStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                CoursePaymentRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                PaidAt = table.Column<long>(type: "INTEGER", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ConfirmedAt = table.Column<long>(type: "INTEGER", nullable: true),
                OfferedAt = table.Column<long>(type: "INTEGER", nullable: true),
                OfferExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                CancelledAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseEnrollments", x => x.CourseEnrollmentId);
                table.UniqueConstraint("AK_CourseEnrollments_OrganizationId_CourseEnrollmentId", x => new { x.OrganizationId, x.CourseEnrollmentId });
                table.CheckConstraint("CK_CourseEnrollments_ExactlyOneParticipant", "(\"MemberId\" IS NOT NULL AND \"ParticipantId\" IS NULL) OR (\"MemberId\" IS NULL AND \"ParticipantId\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_CourseEnrollments_CoursePaymentRuns_OrganizationId_CoursePaymentRunId",
                    columns: x => new { x.OrganizationId, x.CoursePaymentRunId },
                    principalTable: "CoursePaymentRuns",
                    principalColumns: new[] { "OrganizationId", "CoursePaymentRunId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CourseEnrollments_Courses_OrganizationId_CourseId",
                    columns: x => new { x.OrganizationId, x.CourseId },
                    principalTable: "Courses",
                    principalColumns: new[] { "OrganizationId", "CourseId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CourseEnrollments_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CourseEnrollments_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CourseEnrollments_Participants_OrganizationId_ParticipantId",
                    columns: x => new { x.OrganizationId, x.ParticipantId },
                    principalTable: "Participants",
                    principalColumns: new[] { "OrganizationId", "ParticipantId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseAttendances",
            columns: table => new
            {
                CourseAttendanceId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseSessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseEnrollmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                Attended = table.Column<bool>(type: "INTEGER", nullable: false),
                RecordedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseAttendances", x => x.CourseAttendanceId);
                table.ForeignKey(
                    name: "FK_CourseAttendances_CourseEnrollments_OrganizationId_CourseEnrollmentId",
                    columns: x => new { x.OrganizationId, x.CourseEnrollmentId },
                    principalTable: "CourseEnrollments",
                    principalColumns: new[] { "OrganizationId", "CourseEnrollmentId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_CourseAttendances_CourseSessions_OrganizationId_CourseSessionId",
                    columns: x => new { x.OrganizationId, x.CourseSessionId },
                    principalTable: "CourseSessions",
                    principalColumns: new[] { "OrganizationId", "CourseSessionId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_CourseAttendances_Courses_OrganizationId_CourseId",
                    columns: x => new { x.OrganizationId, x.CourseId },
                    principalTable: "Courses",
                    principalColumns: new[] { "OrganizationId", "CourseId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CoursePaymentEvents",
            columns: table => new
            {
                CoursePaymentEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseEnrollmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                CoursePaymentRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 28, scale: 8, nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                OccurredAt = table.Column<long>(type: "INTEGER", nullable: false),
                Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CoursePaymentEvents", x => x.CoursePaymentEventId);
                table.ForeignKey(
                    name: "FK_CoursePaymentEvents_CourseEnrollments_OrganizationId_CourseEnrollmentId",
                    columns: x => new { x.OrganizationId, x.CourseEnrollmentId },
                    principalTable: "CourseEnrollments",
                    principalColumns: new[] { "OrganizationId", "CourseEnrollmentId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CoursePaymentEvents_CoursePaymentRuns_OrganizationId_CoursePaymentRunId",
                    columns: x => new { x.OrganizationId, x.CoursePaymentRunId },
                    principalTable: "CoursePaymentRuns",
                    principalColumns: new[] { "OrganizationId", "CoursePaymentRunId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CoursePaymentEvents_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CourseWaitlistEntries",
            columns: table => new
            {
                CourseWaitlistEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                CourseEnrollmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                OfferedAt = table.Column<long>(type: "INTEGER", nullable: true),
                OfferExpiresAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseWaitlistEntries", x => x.CourseWaitlistEntryId);
                table.ForeignKey(
                    name: "FK_CourseWaitlistEntries_CourseEnrollments_OrganizationId_CourseEnrollmentId",
                    columns: x => new { x.OrganizationId, x.CourseEnrollmentId },
                    principalTable: "CourseEnrollments",
                    principalColumns: new[] { "OrganizationId", "CourseEnrollmentId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_CourseWaitlistEntries_Courses_OrganizationId_CourseId",
                    columns: x => new { x.OrganizationId, x.CourseId },
                    principalTable: "Courses",
                    principalColumns: new[] { "OrganizationId", "CourseId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdministratorInvitations_OrganizationId_Email",
            table: "AdministratorInvitations",
            columns: new[] { "OrganizationId", "Email" });

        migrationBuilder.CreateIndex(
            name: "IX_AdministratorInvitations_OrganizationId_InvitedBy",
            table: "AdministratorInvitations",
            columns: new[] { "OrganizationId", "InvitedBy" });

        migrationBuilder.CreateIndex(
            name: "IX_AdministratorInvitations_TokenHash",
            table: "AdministratorInvitations",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AdministratorRoleAssignments_OrganizationId_RoleId",
            table: "AdministratorRoleAssignments",
            columns: new[] { "OrganizationId", "RoleId" });

        migrationBuilder.CreateIndex(
            name: "IX_AdmissionForms_OrganizationId_Name",
            table: "AdmissionForms",
            columns: new[] { "OrganizationId", "Name" });

        migrationBuilder.CreateIndex(
            name: "IX_AdmissionRequests_OrganizationId_Status_SubmittedAt",
            table: "AdmissionRequests",
            columns: new[] { "OrganizationId", "Status", "SubmittedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AdmissionRequests_OrganizationId_SubmissionKey",
            table: "AdmissionRequests",
            columns: new[] { "OrganizationId", "SubmissionKey" },
            unique: true,
            filter: "\"SubmissionKey\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetRoleClaims_RoleId",
            table: "AspNetRoleClaims",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "RoleNameIndex",
            table: "AspNetRoles",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserClaims_UserId",
            table: "AspNetUserClaims",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserLogins_UserId",
            table: "AspNetUserLogins",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserRoles_RoleId",
            table: "AspNetUserRoles",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            table: "AspNetUsers",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_OrganizationId_NormalizedEmail",
            table: "AspNetUsers",
            columns: new[] { "OrganizationId", "NormalizedEmail" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            table: "AspNetUsers",
            column: "NormalizedUserName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AssistantKnowledgeChunks_OrganizationId_SourceId",
            table: "AssistantKnowledgeChunks",
            columns: new[] { "OrganizationId", "SourceId" });

        migrationBuilder.CreateIndex(
            name: "IX_AssistantKnowledgeChunks_SourceId",
            table: "AssistantKnowledgeChunks",
            column: "SourceId");

        migrationBuilder.CreateIndex(
            name: "IX_AssistantWebSources_OrganizationId_Url",
            table: "AssistantWebSources",
            columns: new[] { "OrganizationId", "Url" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_OrganizationId_AdministratorId",
            table: "AuditEntries",
            columns: new[] { "OrganizationId", "AdministratorId" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_OrganizationId_EntityType_EntityId_OccurredAt",
            table: "AuditEntries",
            columns: new[] { "OrganizationId", "EntityType", "EntityId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailDispatches_AutomatedEmailRuleId",
            table: "AutomatedEmailDispatches",
            column: "AutomatedEmailRuleId");

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailDispatches_OrganizationId_MemberId_TriggerType_OccasionDate",
            table: "AutomatedEmailDispatches",
            columns: new[] { "OrganizationId", "MemberId", "TriggerType", "OccasionDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailDispatches_OrganizationId_Status_ScheduledSendDate",
            table: "AutomatedEmailDispatches",
            columns: new[] { "OrganizationId", "Status", "ScheduledSendDate" });

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailRules_OrganizationId_TriggerType",
            table: "AutomatedEmailRules",
            columns: new[] { "OrganizationId", "TriggerType" },
            unique: true,
            filter: "\"IsActive\" = 1");

        migrationBuilder.CreateIndex(
            name: "IX_AutomatedEmailRules_TemplateId",
            table: "AutomatedEmailRules",
            column: "TemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_BackupRuns_DatabaseReference_StartedAt",
            table: "BackupRuns",
            columns: new[] { "DatabaseReference", "StartedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionEntries_BlsvDivisionImportId",
            table: "BlsvDivisionEntries",
            column: "BlsvDivisionImportId");

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionEntries_OrganizationId_BlsvDivisionImportId",
            table: "BlsvDivisionEntries",
            columns: new[] { "OrganizationId", "BlsvDivisionImportId" });

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionImports_OrganizationId",
            table: "BlsvDivisionImports",
            column: "OrganizationId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BlsvDivisionImports_OrganizationId_ImportedBy",
            table: "BlsvDivisionImports",
            columns: new[] { "OrganizationId", "ImportedBy" });

        migrationBuilder.CreateIndex(
            name: "IX_BlsvGroupMatchResults_BlsvDivisionImportId_GroupId",
            table: "BlsvGroupMatchResults",
            columns: new[] { "BlsvDivisionImportId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BlsvGroupMatchResults_OrganizationId_GroupId",
            table: "BlsvGroupMatchResults",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMemberships_OrganizationId_MemberId",
            table: "ChatMemberships",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_OrganizationId_ChatRoomId_SentAt",
            table: "ChatMessages",
            columns: new[] { "OrganizationId", "ChatRoomId", "SentAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_OrganizationId_SenderId",
            table: "ChatMessages",
            columns: new[] { "OrganizationId", "SenderId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatRooms_OrganizationId_GroupId",
            table: "ChatRooms",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatRooms_OrganizationId_RoomType",
            table: "ChatRooms",
            columns: new[] { "OrganizationId", "RoomType" });

        migrationBuilder.CreateIndex(
            name: "IX_Contacts_OrganizationId_ContactType",
            table: "Contacts",
            columns: new[] { "OrganizationId", "ContactType" });

        migrationBuilder.CreateIndex(
            name: "IX_Contacts_OrganizationId_MemberId",
            table: "Contacts",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionAgeTiers_OrganizationId_ContributionGroupId_AgeFrom",
            table: "ContributionAgeTiers",
            columns: new[] { "OrganizationId", "ContributionGroupId", "AgeFrom" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaimEvents_ContributionClaimId",
            table: "ContributionClaimEvents",
            column: "ContributionClaimId");

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaimEvents_OrganizationId_ContributionClaimId_OccurredAt",
            table: "ContributionClaimEvents",
            columns: new[] { "OrganizationId", "ContributionClaimId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaimEvents_OrganizationId_ContributionRunId",
            table: "ContributionClaimEvents",
            columns: new[] { "OrganizationId", "ContributionRunId" });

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
            name: "IX_ContributionClaims_OrganizationId_FeeExemptionHonorId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "FeeExemptionHonorId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_GroupId_MemberId_ContributionGroupId_ContributionYear",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "GroupId", "MemberId", "ContributionGroupId", "ContributionYear" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_MemberId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionClaims_OrganizationId_PayerMemberId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "PayerMemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_ContributionGroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "ContributionGroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_GroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_GroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "MemberId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroupAssignments_OrganizationId_MemberId_GroupId_ContributionGroupId_ValidFrom",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "MemberId", "GroupId", "ContributionGroupId", "ValidFrom" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ContributionGroups_OrganizationId_GroupId",
            table: "ContributionGroups",
            columns: new[] { "OrganizationId", "GroupId" });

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
            name: "IX_ContributionRuns_OrganizationId_GroupId",
            table: "ContributionRuns",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseAttendances_OrganizationId_CourseEnrollmentId",
            table: "CourseAttendances",
            columns: new[] { "OrganizationId", "CourseEnrollmentId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseAttendances_OrganizationId_CourseId",
            table: "CourseAttendances",
            columns: new[] { "OrganizationId", "CourseId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseAttendances_OrganizationId_CourseSessionId_CourseEnrollmentId",
            table: "CourseAttendances",
            columns: new[] { "OrganizationId", "CourseSessionId", "CourseEnrollmentId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_ConfirmationTokenHash",
            table: "CourseEnrollments",
            column: "ConfirmationTokenHash",
            unique: true,
            filter: "\"ConfirmationTokenHash\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_OrganizationId_CourseId_Status",
            table: "CourseEnrollments",
            columns: new[] { "OrganizationId", "CourseId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_OrganizationId_CoursePaymentRunId",
            table: "CourseEnrollments",
            columns: new[] { "OrganizationId", "CoursePaymentRunId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_OrganizationId_MemberId",
            table: "CourseEnrollments",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_OrganizationId_ParticipantId",
            table: "CourseEnrollments",
            columns: new[] { "OrganizationId", "ParticipantId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_OrganizationId_PaymentStatus",
            table: "CourseEnrollments",
            columns: new[] { "OrganizationId", "PaymentStatus" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseLeaderAssignments_OrganizationId_AdministratorId",
            table: "CourseLeaderAssignments",
            columns: new[] { "OrganizationId", "AdministratorId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseLeaderAssignments_OrganizationId_CourseId_AdministratorId",
            table: "CourseLeaderAssignments",
            columns: new[] { "OrganizationId", "CourseId", "AdministratorId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CoursePaymentEvents_OrganizationId_CourseEnrollmentId_OccurredAt",
            table: "CoursePaymentEvents",
            columns: new[] { "OrganizationId", "CourseEnrollmentId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CoursePaymentEvents_OrganizationId_CoursePaymentRunId",
            table: "CoursePaymentEvents",
            columns: new[] { "OrganizationId", "CoursePaymentRunId" });

        migrationBuilder.CreateIndex(
            name: "IX_CoursePaymentRuns_OrganizationId_Status_CreatedAt",
            table: "CoursePaymentRuns",
            columns: new[] { "OrganizationId", "Status", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CoursePaymentRuns_PaymentFileId",
            table: "CoursePaymentRuns",
            column: "PaymentFileId");

        migrationBuilder.CreateIndex(
            name: "IX_Courses_OrganizationId_Category",
            table: "Courses",
            columns: new[] { "OrganizationId", "Category" });

        migrationBuilder.CreateIndex(
            name: "IX_Courses_OrganizationId_IsPublished_RegistrationDeadline",
            table: "Courses",
            columns: new[] { "OrganizationId", "IsPublished", "RegistrationDeadline" });

        migrationBuilder.CreateIndex(
            name: "IX_Courses_OrganizationId_LocationId",
            table: "Courses",
            columns: new[] { "OrganizationId", "LocationId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseSessions_OrganizationId_CourseId_StartsAt",
            table: "CourseSessions",
            columns: new[] { "OrganizationId", "CourseId", "StartsAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseWaitlistEntries_CourseEnrollmentId",
            table: "CourseWaitlistEntries",
            column: "CourseEnrollmentId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CourseWaitlistEntries_OrganizationId_CourseEnrollmentId",
            table: "CourseWaitlistEntries",
            columns: new[] { "OrganizationId", "CourseEnrollmentId" });

        migrationBuilder.CreateIndex(
            name: "IX_CourseWaitlistEntries_OrganizationId_CourseId_Status_CreatedAt",
            table: "CourseWaitlistEntries",
            columns: new[] { "OrganizationId", "CourseId", "Status", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CustomFieldDefinitions_OrganizationId_EntityType_Label",
            table: "CustomFieldDefinitions",
            columns: new[] { "OrganizationId", "EntityType", "Label" },
            unique: true,
            filter: "\"IsDeleted\" = false");

        migrationBuilder.CreateIndex(
            name: "IX_CustomFieldValues_OrganizationId_CustomFieldId_EntityType_EntityId",
            table: "CustomFieldValues",
            columns: new[] { "OrganizationId", "CustomFieldId", "EntityType", "EntityId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DataQualityIssues_OrganizationId_EntityType_EntityId_Code",
            table: "DataQualityIssues",
            columns: new[] { "OrganizationId", "EntityType", "EntityId", "Code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DfbNetImportDrafts_OrganizationId_ExternalNumber",
            table: "DfbNetImportDrafts",
            columns: new[] { "OrganizationId", "ExternalNumber" });

        migrationBuilder.CreateIndex(
            name: "IX_DfbNetImportIdentities_OrganizationId_MemberId",
            table: "DfbNetImportIdentities",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_DfbNetImportSources_OrganizationId_MemberId",
            table: "DfbNetImportSources",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_DirectDebitMandateDocuments_OrganizationId",
            table: "DirectDebitMandateDocuments",
            column: "OrganizationId");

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
            name: "IX_EmailCampaigns_EmailTemplateId",
            table: "EmailCampaigns",
            column: "EmailTemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_EmailCampaigns_OrganizationId_Status_ScheduledAt",
            table: "EmailCampaigns",
            columns: new[] { "OrganizationId", "Status", "ScheduledAt" });

        migrationBuilder.CreateIndex(
            name: "IX_EmailLogs_OrganizationId_Module_SentAt",
            table: "EmailLogs",
            columns: new[] { "OrganizationId", "Module", "SentAt" });

        migrationBuilder.CreateIndex(
            name: "IX_EmailLogs_OrganizationId_RelatedEntityType_RelatedEntityId",
            table: "EmailLogs",
            columns: new[] { "OrganizationId", "RelatedEntityType", "RelatedEntityId" });

        migrationBuilder.CreateIndex(
            name: "IX_EmailTemplates_OrganizationId_Name",
            table: "EmailTemplates",
            columns: new[] { "OrganizationId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EventInvitations_OrganizationId_EventId_InvitedAt",
            table: "EventInvitations",
            columns: new[] { "OrganizationId", "EventId", "InvitedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_EventParticipations_OrganizationId_EventId_MemberId",
            table: "EventParticipations",
            columns: new[] { "OrganizationId", "EventId", "MemberId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EventParticipations_OrganizationId_MemberId",
            table: "EventParticipations",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_Events_OrganizationId_LocationId",
            table: "Events",
            columns: new[] { "OrganizationId", "LocationId" });

        migrationBuilder.CreateIndex(
            name: "IX_Events_OrganizationId_StartsAt",
            table: "Events",
            columns: new[] { "OrganizationId", "StartsAt" });

        migrationBuilder.CreateIndex(
            name: "IX_FeePlans_OrganizationId_IsActive",
            table: "FeePlans",
            columns: new[] { "OrganizationId", "IsActive" });

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_OrganizationId_FolderId_Name",
            table: "FileEntries",
            columns: new[] { "OrganizationId", "FolderId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_OrganizationId_Name",
            table: "FileEntries",
            columns: new[] { "OrganizationId", "Name" },
            unique: true,
            filter: "\"FolderId\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_PublicToken",
            table: "FileEntries",
            column: "PublicToken",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileEntries_StorageKey",
            table: "FileEntries",
            column: "StorageKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileFolders_OrganizationId_Name",
            table: "FileFolders",
            columns: new[] { "OrganizationId", "Name" },
            unique: true,
            filter: "\"ParentFolderId\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FileFolders_OrganizationId_ParentFolderId_Name",
            table: "FileFolders",
            columns: new[] { "OrganizationId", "ParentFolderId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_GroupId",
            table: "FileShares",
            column: "GroupId");

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_OrganizationId_FileEntryId_GroupId",
            table: "FileShares",
            columns: new[] { "OrganizationId", "FileEntryId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileShares_OrganizationId_FileFolderId_GroupId",
            table: "FileShares",
            columns: new[] { "OrganizationId", "FileFolderId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FinancialTransactions_OrganizationId_BookingDate",
            table: "FinancialTransactions",
            columns: new[] { "OrganizationId", "BookingDate" });

        migrationBuilder.CreateIndex(
            name: "IX_FinancialTransactions_OrganizationId_FinancialAccountId",
            table: "FinancialTransactions",
            columns: new[] { "OrganizationId", "FinancialAccountId" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumPosts_OrganizationId_AuthorId",
            table: "ForumPosts",
            columns: new[] { "OrganizationId", "AuthorId" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumPosts_OrganizationId_ForumThreadId_CreatedAt",
            table: "ForumPosts",
            columns: new[] { "OrganizationId", "ForumThreadId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumThreads_OrganizationId_CreatedAt",
            table: "ForumThreads",
            columns: new[] { "OrganizationId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumThreads_OrganizationId_CreatedBy",
            table: "ForumThreads",
            columns: new[] { "OrganizationId", "CreatedBy" });

        migrationBuilder.CreateIndex(
            name: "IX_GroupAssignments_OrganizationId_AdministratorId",
            table: "GroupAssignments",
            columns: new[] { "OrganizationId", "AdministratorId" });

        migrationBuilder.CreateIndex(
            name: "IX_GroupAssignments_OrganizationId_GroupId_AdministratorId",
            table: "GroupAssignments",
            columns: new[] { "OrganizationId", "GroupId", "AdministratorId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GroupAssignments_OrganizationId_GroupId_MemberId",
            table: "GroupAssignments",
            columns: new[] { "OrganizationId", "GroupId", "MemberId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GroupAssignments_OrganizationId_MemberId",
            table: "GroupAssignments",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_Groups_OrganizationId_ContributionGroupId",
            table: "Groups",
            columns: new[] { "OrganizationId", "ContributionGroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_Groups_OrganizationId_MainGroup",
            table: "Groups",
            column: "OrganizationId",
            unique: true,
            filter: "\"IsMainGroup\" = true");

        migrationBuilder.CreateIndex(
            name: "IX_Groups_OrganizationId_Name",
            table: "Groups",
            columns: new[] { "OrganizationId", "Name" },
            unique: true,
            filter: "\"IsDeleted\" = false");

        migrationBuilder.CreateIndex(
            name: "IX_Groups_OrganizationId_ParentGroupId",
            table: "Groups",
            columns: new[] { "OrganizationId", "ParentGroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_Honors_OrganizationId_Name",
            table: "Honors",
            columns: new[] { "OrganizationId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Locations_OrganizationId_Name",
            table: "Locations",
            columns: new[] { "OrganizationId", "Name" });

        migrationBuilder.CreateIndex(
            name: "IX_LoginEntries_OrganizationId_AdministratorId",
            table: "LoginEntries",
            columns: new[] { "OrganizationId", "AdministratorId" });

        migrationBuilder.CreateIndex(
            name: "IX_LoginEntries_OrganizationId_OccurredAt",
            table: "LoginEntries",
            columns: new[] { "OrganizationId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MeetingAttachments_OrganizationId_MeetingId",
            table: "MeetingAttachments",
            columns: new[] { "OrganizationId", "MeetingId" });

        migrationBuilder.CreateIndex(
            name: "IX_Meetings_OrganizationId_EventId",
            table: "Meetings",
            columns: new[] { "OrganizationId", "EventId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MemberAccounts_InvitationHash",
            table: "MemberAccounts",
            column: "InvitationHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MemberAccounts_NormalizedEmail",
            table: "MemberAccounts",
            column: "NormalizedEmail",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MemberAccounts_OrganizationId_MemberId",
            table: "MemberAccounts",
            columns: new[] { "OrganizationId", "MemberId" },
            unique: true);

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

        migrationBuilder.CreateIndex(
            name: "IX_MemberHonors_OrganizationId_HonorId",
            table: "MemberHonors",
            columns: new[] { "OrganizationId", "HonorId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberHonors_OrganizationId_MemberId_HonorId",
            table: "MemberHonors",
            columns: new[] { "OrganizationId", "MemberId", "HonorId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MemberImportIdentities_OrganizationId_MemberId",
            table: "MemberImportIdentities",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatches_OrganizationId_Status_CreatedAt",
            table: "MemberInvitationBatches",
            columns: new[] { "OrganizationId", "Status", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatches_RetryOfMemberInvitationBatchId",
            table: "MemberInvitationBatches",
            column: "RetryOfMemberInvitationBatchId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatchItems_MemberInvitationBatchId_Status",
            table: "MemberInvitationBatchItems",
            columns: new[] { "MemberInvitationBatchId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberInvitationBatchItems_OrganizationId_MemberId",
            table: "MemberInvitationBatchItems",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberLoginEntries_MemberAccountId",
            table: "MemberLoginEntries",
            column: "MemberAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberLoginEntries_OrganizationId_OccurredAt",
            table: "MemberLoginEntries",
            columns: new[] { "OrganizationId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequests_OrganizationId_MemberId_SubmittedAt",
            table: "MemberRequests",
            columns: new[] { "OrganizationId", "MemberId", "SubmittedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberRequests_OrganizationId_Status",
            table: "MemberRequests",
            columns: new[] { "OrganizationId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_Members_OrganizationId_MemberNumber",
            table: "Members",
            columns: new[] { "OrganizationId", "MemberNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Members_OrganizationId_Status",
            table: "Members",
            columns: new[] { "OrganizationId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_Memberships_OrganizationId_MemberId",
            table: "Memberships",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticAgeTiers_MemberStatisticTemplateId",
            table: "MemberStatisticAgeTiers",
            column: "MemberStatisticTemplateId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticAgeTiers_OrganizationId_MemberStatisticTemplateId_AgeFrom",
            table: "MemberStatisticAgeTiers",
            columns: new[] { "OrganizationId", "MemberStatisticTemplateId", "AgeFrom" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticEvaluations_OrganizationId_CreatedAt",
            table: "MemberStatisticEvaluations",
            columns: new[] { "OrganizationId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberStatisticTemplates_OrganizationId_Name",
            table: "MemberStatisticTemplates",
            columns: new[] { "OrganizationId", "Name" });

        migrationBuilder.CreateIndex(
            name: "IX_NotificationLogs_OrganizationId_CreatedAt",
            table: "NotificationLogs",
            columns: new[] { "OrganizationId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_OperationAuditEntries_OccurredAt",
            table: "OperationAuditEntries",
            column: "OccurredAt");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationRoles_OrganizationId_Name",
            table: "OrganizationRoles",
            columns: new[] { "OrganizationId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Organizations_Abbreviation",
            table: "Organizations",
            column: "Abbreviation",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationTasks_OrganizationId_GroupId",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationTasks_OrganizationId_Status_DueAt",
            table: "OrganizationTasks",
            columns: new[] { "OrganizationId", "Status", "DueAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Participants_OrganizationId_LastName_FirstName",
            table: "Participants",
            columns: new[] { "OrganizationId", "LastName", "FirstName" });

        migrationBuilder.CreateIndex(
            name: "IX_PasswordResetTokens_OrganizationId_AccountType_AccountId",
            table: "PasswordResetTokens",
            columns: new[] { "OrganizationId", "AccountType", "AccountId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PasswordResetTokens_TokenHash",
            table: "PasswordResetTokens",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PaymentFiles_OrganizationId_ContributionRunId",
            table: "PaymentFiles",
            columns: new[] { "OrganizationId", "ContributionRunId" },
            unique: true,
            filter: "\"ContributionRunId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PollOptions_PollId_SortOrder",
            table: "PollOptions",
            columns: new[] { "PollId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_Polls_OrganizationId_ClosesAt",
            table: "Polls",
            columns: new[] { "OrganizationId", "ClosesAt" });

        migrationBuilder.CreateIndex(
            name: "IX_PollVotes_PollId_VoterMemberId_PollOptionId",
            table: "PollVotes",
            columns: new[] { "PollId", "VoterMemberId", "PollOptionId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PollVotes_PollOptionId",
            table: "PollVotes",
            column: "PollOptionId");

        migrationBuilder.CreateIndex(
            name: "IX_PortalPreferences_OrganizationId_MemberId",
            table: "PortalPreferences",
            columns: new[] { "OrganizationId", "MemberId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RecycleBinEntries_OrganizationId_DeletedBy",
            table: "RecycleBinEntries",
            columns: new[] { "OrganizationId", "DeletedBy" });

        migrationBuilder.CreateIndex(
            name: "IX_RecycleBinEntries_OrganizationId_EntityType_EntityId_IsPermanentlyDeleted",
            table: "RecycleBinEntries",
            columns: new[] { "OrganizationId", "EntityType", "EntityId", "IsPermanentlyDeleted" });

        migrationBuilder.CreateIndex(
            name: "IX_Resolutions_OrganizationId_MeetingId",
            table: "Resolutions",
            columns: new[] { "OrganizationId", "MeetingId" });

        migrationBuilder.CreateIndex(
            name: "IX_TaskComments_OrganizationId_TaskId_CreatedAt",
            table: "TaskComments",
            columns: new[] { "OrganizationId", "TaskId", "CreatedAt" });

        migrationBuilder.AddForeignKey(
            name: "FK_BlsvGroupMatchResults_Groups_OrganizationId_GroupId",
            table: "BlsvGroupMatchResults",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ChatMemberships_ChatRooms_OrganizationId_ChatRoomId",
            table: "ChatMemberships",
            columns: new[] { "OrganizationId", "ChatRoomId" },
            principalTable: "ChatRooms",
            principalColumns: new[] { "OrganizationId", "ChatRoomId" },
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ChatMessages_ChatRooms_OrganizationId_ChatRoomId",
            table: "ChatMessages",
            columns: new[] { "OrganizationId", "ChatRoomId" },
            principalTable: "ChatRooms",
            principalColumns: new[] { "OrganizationId", "ChatRoomId" },
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ChatRooms_Groups_OrganizationId_GroupId",
            table: "ChatRooms",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionAgeTiers_ContributionGroups_OrganizationId_ContributionGroupId",
            table: "ContributionAgeTiers",
            columns: new[] { "OrganizationId", "ContributionGroupId" },
            principalTable: "ContributionGroups",
            principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaimEvents_ContributionClaims_ContributionClaimId",
            table: "ContributionClaimEvents",
            column: "ContributionClaimId",
            principalTable: "ContributionClaims",
            principalColumn: "ContributionClaimId",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaimEvents_ContributionRuns_OrganizationId_ContributionRunId",
            table: "ContributionClaimEvents",
            columns: new[] { "OrganizationId", "ContributionRunId" },
            principalTable: "ContributionRuns",
            principalColumns: new[] { "OrganizationId", "ContributionRunId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaims_ContributionGroups_OrganizationId_ContributionGroupId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "ContributionGroupId" },
            principalTable: "ContributionGroups",
            principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaims_ContributionRuns_OrganizationId_ContributionRunId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "ContributionRunId" },
            principalTable: "ContributionRuns",
            principalColumns: new[] { "OrganizationId", "ContributionRunId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionClaims_Groups_OrganizationId_GroupId",
            table: "ContributionClaims",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionGroupAssignments_ContributionGroups_OrganizationId_ContributionGroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "ContributionGroupId" },
            principalTable: "ContributionGroups",
            principalColumns: new[] { "OrganizationId", "ContributionGroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionGroupAssignments_Groups_OrganizationId_GroupId",
            table: "ContributionGroupAssignments",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ContributionGroups_Groups_OrganizationId_GroupId",
            table: "ContributionGroups",
            columns: new[] { "OrganizationId", "GroupId" },
            principalTable: "Groups",
            principalColumns: new[] { "OrganizationId", "GroupId" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ContributionGroups_Organizations_OrganizationId",
            table: "ContributionGroups");

        migrationBuilder.DropForeignKey(
            name: "FK_Groups_Organizations_OrganizationId",
            table: "Groups");

        migrationBuilder.DropForeignKey(
            name: "FK_ContributionGroups_Groups_OrganizationId_GroupId",
            table: "ContributionGroups");

        migrationBuilder.DropTable(
            name: "AdministratorInvitations");

        migrationBuilder.DropTable(
            name: "AdministratorRoleAssignments");

        migrationBuilder.DropTable(
            name: "AdmissionForms");

        migrationBuilder.DropTable(
            name: "AdmissionRequests");

        migrationBuilder.DropTable(
            name: "AspNetRoleClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserLogins");

        migrationBuilder.DropTable(
            name: "AspNetUserRoles");

        migrationBuilder.DropTable(
            name: "AspNetUserTokens");

        migrationBuilder.DropTable(
            name: "AssistantKnowledgeChunks");

        migrationBuilder.DropTable(
            name: "AuditEntries");

        migrationBuilder.DropTable(
            name: "AutomatedEmailDispatches");

        migrationBuilder.DropTable(
            name: "BackupRuns");

        migrationBuilder.DropTable(
            name: "BlsvDivisionEntries");

        migrationBuilder.DropTable(
            name: "BlsvGroupMatchResults");

        migrationBuilder.DropTable(
            name: "ChatMemberships");

        migrationBuilder.DropTable(
            name: "ChatMessages");

        migrationBuilder.DropTable(
            name: "Contacts");

        migrationBuilder.DropTable(
            name: "ContributionAgeTiers");

        migrationBuilder.DropTable(
            name: "ContributionClaimEvents");

        migrationBuilder.DropTable(
            name: "ContributionGroupAssignments");

        migrationBuilder.DropTable(
            name: "ContributionPayerAssignments");

        migrationBuilder.DropTable(
            name: "ContributionRunPreNotifications");

        migrationBuilder.DropTable(
            name: "CourseAttendances");

        migrationBuilder.DropTable(
            name: "CourseLeaderAssignments");

        migrationBuilder.DropTable(
            name: "CoursePaymentEvents");

        migrationBuilder.DropTable(
            name: "CourseWaitlistEntries");

        migrationBuilder.DropTable(
            name: "CustomFieldValues");

        migrationBuilder.DropTable(
            name: "DashboardPreferences");

        migrationBuilder.DropTable(
            name: "DataQualityIssues");

        migrationBuilder.DropTable(
            name: "DfbNetImportDrafts");

        migrationBuilder.DropTable(
            name: "DfbNetImportIdentities");

        migrationBuilder.DropTable(
            name: "DfbNetImportSources");

        migrationBuilder.DropTable(
            name: "DirectDebitMandateDocuments");

        migrationBuilder.DropTable(
            name: "EmailCampaigns");

        migrationBuilder.DropTable(
            name: "EmailLogs");

        migrationBuilder.DropTable(
            name: "EventInvitations");

        migrationBuilder.DropTable(
            name: "EventParticipations");

        migrationBuilder.DropTable(
            name: "FeePlans");

        migrationBuilder.DropTable(
            name: "FileShares");

        migrationBuilder.DropTable(
            name: "FinancialTransactions");

        migrationBuilder.DropTable(
            name: "ForumPosts");

        migrationBuilder.DropTable(
            name: "GroupAssignments");

        migrationBuilder.DropTable(
            name: "LoginEntries");

        migrationBuilder.DropTable(
            name: "MeetingAttachments");

        migrationBuilder.DropTable(
            name: "MemberHonors");

        migrationBuilder.DropTable(
            name: "MemberImportIdentities");

        migrationBuilder.DropTable(
            name: "MemberInvitationBatchItems");

        migrationBuilder.DropTable(
            name: "MemberLoginEntries");

        migrationBuilder.DropTable(
            name: "MemberRequests");

        migrationBuilder.DropTable(
            name: "Memberships");

        migrationBuilder.DropTable(
            name: "MemberStatisticAgeTiers");

        migrationBuilder.DropTable(
            name: "MemberStatisticEvaluations");

        migrationBuilder.DropTable(
            name: "MemberTablePreferences");

        migrationBuilder.DropTable(
            name: "NotificationLogs");

        migrationBuilder.DropTable(
            name: "OperationAuditEntries");

        migrationBuilder.DropTable(
            name: "OrganizationLogos");

        migrationBuilder.DropTable(
            name: "OrganizationOllamaSettings");

        migrationBuilder.DropTable(
            name: "OrganizationSmtpSettings");

        migrationBuilder.DropTable(
            name: "PasswordResetTokens");

        migrationBuilder.DropTable(
            name: "PollVotes");

        migrationBuilder.DropTable(
            name: "PortalPreferences");

        migrationBuilder.DropTable(
            name: "RecycleBinEntries");

        migrationBuilder.DropTable(
            name: "Resolutions");

        migrationBuilder.DropTable(
            name: "TaskComments");

        migrationBuilder.DropTable(
            name: "OrganizationRoles");

        migrationBuilder.DropTable(
            name: "AspNetRoles");

        migrationBuilder.DropTable(
            name: "AssistantWebSources");

        migrationBuilder.DropTable(
            name: "AutomatedEmailRules");

        migrationBuilder.DropTable(
            name: "BlsvDivisionImports");

        migrationBuilder.DropTable(
            name: "ChatRooms");

        migrationBuilder.DropTable(
            name: "ContributionClaims");

        migrationBuilder.DropTable(
            name: "CourseSessions");

        migrationBuilder.DropTable(
            name: "CourseEnrollments");

        migrationBuilder.DropTable(
            name: "CustomFieldDefinitions");

        migrationBuilder.DropTable(
            name: "DirectDebitMandates");

        migrationBuilder.DropTable(
            name: "FileEntries");

        migrationBuilder.DropTable(
            name: "FinancialAccounts");

        migrationBuilder.DropTable(
            name: "ForumThreads");

        migrationBuilder.DropTable(
            name: "MemberInvitationBatches");

        migrationBuilder.DropTable(
            name: "MemberAccounts");

        migrationBuilder.DropTable(
            name: "MemberStatisticTemplates");

        migrationBuilder.DropTable(
            name: "PollOptions");

        migrationBuilder.DropTable(
            name: "Meetings");

        migrationBuilder.DropTable(
            name: "OrganizationTasks");

        migrationBuilder.DropTable(
            name: "EmailTemplates");

        migrationBuilder.DropTable(
            name: "AspNetUsers");

        migrationBuilder.DropTable(
            name: "Honors");

        migrationBuilder.DropTable(
            name: "CoursePaymentRuns");

        migrationBuilder.DropTable(
            name: "Courses");

        migrationBuilder.DropTable(
            name: "Participants");

        migrationBuilder.DropTable(
            name: "MemberBankAccounts");

        migrationBuilder.DropTable(
            name: "FileFolders");

        migrationBuilder.DropTable(
            name: "Polls");

        migrationBuilder.DropTable(
            name: "Events");

        migrationBuilder.DropTable(
            name: "PaymentFiles");

        migrationBuilder.DropTable(
            name: "ExternalPayers");

        migrationBuilder.DropTable(
            name: "Members");

        migrationBuilder.DropTable(
            name: "Locations");

        migrationBuilder.DropTable(
            name: "ContributionRuns");

        migrationBuilder.DropTable(
            name: "Organizations");

        migrationBuilder.DropTable(
            name: "Groups");

        migrationBuilder.DropTable(
            name: "ContributionGroups");
    }
}
