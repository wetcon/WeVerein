using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261223104529_Stage16Courses : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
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
            name: "Courses",
            columns: table => new
            {
                CourseId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: true),
                Category = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LocationId = table.Column<Guid>(type: "TEXT", nullable: true),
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
            name: "IX_Participants_OrganizationId_LastName_FirstName",
            table: "Participants",
            columns: new[] { "OrganizationId", "LastName", "FirstName" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CourseAttendances");

        migrationBuilder.DropTable(
            name: "CourseLeaderAssignments");

        migrationBuilder.DropTable(
            name: "CoursePaymentEvents");

        migrationBuilder.DropTable(
            name: "CourseWaitlistEntries");

        migrationBuilder.DropTable(
            name: "CourseSessions");

        migrationBuilder.DropTable(
            name: "CourseEnrollments");

        migrationBuilder.DropTable(
            name: "CoursePaymentRuns");

        migrationBuilder.DropTable(
            name: "Courses");

        migrationBuilder.DropTable(
            name: "Participants");
    }
}
