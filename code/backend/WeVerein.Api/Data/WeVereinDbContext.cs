using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using FileShare = WeVerein.Api.Domain.FileShare;

namespace WeVerein.Api.Data;

/// <summary>Stellt den EF-Core-Zugriff und das relationale Modell der WeVerein-Datenbank bereit.</summary>
public sealed class WeVereinDbContext(
    DbContextOptions<WeVereinDbContext> options)
    : IdentityDbContext<Administrator, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationLogo> OrganizationLogos => Set<OrganizationLogo>();
    public DbSet<OrganizationSmtpSettings> OrganizationSmtpSettings => Set<OrganizationSmtpSettings>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<NotificationEmailTemplate> NotificationEmailTemplates => Set<NotificationEmailTemplate>();
    public DbSet<EmailCampaign> EmailCampaigns => Set<EmailCampaign>();
    public DbSet<AutomatedEmailRule> AutomatedEmailRules => Set<AutomatedEmailRule>();
    public DbSet<AutomatedEmailDispatch> AutomatedEmailDispatches => Set<AutomatedEmailDispatch>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Honor> Honors => Set<Honor>();
    public DbSet<MemberHonor> MemberHonors => Set<MemberHonor>();
    public DbSet<AnniversaryStages> AnniversaryStages => Set<AnniversaryStages>();
    public DbSet<MemberAccount> MemberAccounts => Set<MemberAccount>();
    public DbSet<MemberInvitationBatch> MemberInvitationBatches => Set<MemberInvitationBatch>();
    public DbSet<MemberInvitationBatchItem> MemberInvitationBatchItems => Set<MemberInvitationBatchItem>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<FeePlan> FeePlans => Set<FeePlan>();
    public DbSet<ContributionGroup> ContributionGroups => Set<ContributionGroup>();
    public DbSet<ContributionAgeTier> ContributionAgeTiers => Set<ContributionAgeTier>();
    public DbSet<ContributionGroupAssignment> ContributionGroupAssignments => Set<ContributionGroupAssignment>();
    public DbSet<DfbNetImportIdentity> DfbNetImportIdentities => Set<DfbNetImportIdentity>();
    public DbSet<DfbNetImportDraft> DfbNetImportDrafts => Set<DfbNetImportDraft>();
    public DbSet<DfbNetImportSource> DfbNetImportSources => Set<DfbNetImportSource>();
    public DbSet<MemberImportIdentity> MemberImportIdentities => Set<MemberImportIdentity>();
    public DbSet<ExternalPayer> ExternalPayers => Set<ExternalPayer>();
    public DbSet<ContributionPayerAssignment> ContributionPayerAssignments => Set<ContributionPayerAssignment>();
    public DbSet<MemberBankAccount> MemberBankAccounts => Set<MemberBankAccount>();
    public DbSet<DirectDebitMandate> DirectDebitMandates => Set<DirectDebitMandate>();
    public DbSet<DirectDebitMandateDocument> DirectDebitMandateDocuments => Set<DirectDebitMandateDocument>();
    public DbSet<ContributionClaim> ContributionClaims => Set<ContributionClaim>();
    public DbSet<ContributionClaimEvent> ContributionClaimEvents => Set<ContributionClaimEvent>();
    public DbSet<ContributionRun> ContributionRuns => Set<ContributionRun>();
    public DbSet<PaymentFile> PaymentFiles => Set<PaymentFile>();
    public DbSet<ContributionRunPreNotification> ContributionRunPreNotifications => Set<ContributionRunPreNotification>();
    public DbSet<MemberTablePreference> MemberTablePreferences => Set<MemberTablePreference>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<EventNotice> EventNotices => Set<EventNotice>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<PushDelivery> PushDeliveries => Set<PushDelivery>();
    public DbSet<OrganizationWebPushSettings> OrganizationWebPushSettings => Set<OrganizationWebPushSettings>();
    public DbSet<EventInvitationRecipient> EventInvitationRecipients => Set<EventInvitationRecipient>();
    public DbSet<EventParticipation> EventParticipations => Set<EventParticipation>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Meeting> Meetings => Set<Meeting>();
    public DbSet<MeetingAgendaItem> MeetingAgendaItems => Set<MeetingAgendaItem>();
    public DbSet<Resolution> Resolutions => Set<Resolution>();
    public DbSet<MeetingAttachment> MeetingAttachments => Set<MeetingAttachment>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();
    public DbSet<FinancialTransaction> FinancialTransactions => Set<FinancialTransaction>();
    public DbSet<EmailLog> EmailLogs => Set<EmailLog>();
    public DbSet<AdministratorInvitation> AdministratorInvitations => Set<AdministratorInvitation>();
    public DbSet<OrganizationRole> OrganizationRoles => Set<OrganizationRole>();
    public DbSet<AdministratorRoleAssignment> AdministratorRoleAssignments => Set<AdministratorRoleAssignment>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupAssignment> GroupAssignments => Set<GroupAssignment>();
    public DbSet<CustomFieldDefinition> CustomFieldDefinitions => Set<CustomFieldDefinition>();
    public DbSet<CustomFieldValue> CustomFieldValues => Set<CustomFieldValue>();
    public DbSet<DashboardPreference> DashboardPreferences => Set<DashboardPreference>();
    public DbSet<LoginEntry> LoginEntries => Set<LoginEntry>();
    public DbSet<MemberLoginEntry> MemberLoginEntries => Set<MemberLoginEntry>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<RecycleBinEntry> RecycleBinEntries => Set<RecycleBinEntry>();
    public DbSet<OrganizationTask> OrganizationTasks => Set<OrganizationTask>();
    public DbSet<TaskComment> TaskComments => Set<TaskComment>();
    public DbSet<FileFolder> FileFolders => Set<FileFolder>();
    public DbSet<FileEntry> FileEntries => Set<FileEntry>();
    public DbSet<FileShare> FileShares => Set<FileShare>();
    public DbSet<PortalPreference> PortalPreferences => Set<PortalPreference>();
    public DbSet<MemberRequest> MemberRequests => Set<MemberRequest>();
    public DbSet<MemberRequestAttachment> MemberRequestAttachments => Set<MemberRequestAttachment>();
    public DbSet<EventInvitation> EventInvitations => Set<EventInvitation>();
    public DbSet<AdmissionForm> AdmissionForms => Set<AdmissionForm>();
    public DbSet<AdmissionRequest> AdmissionRequests => Set<AdmissionRequest>();
    public DbSet<BackupRun> BackupRuns => Set<BackupRun>();
    public DbSet<OperationAuditEntry> OperationAuditEntries => Set<OperationAuditEntry>();
    public DbSet<DataQualityIssue> DataQualityIssues => Set<DataQualityIssue>();
    public DbSet<Poll> Polls => Set<Poll>();
    public DbSet<PollOption> PollOptions => Set<PollOption>();
    public DbSet<PollVote> PollVotes => Set<PollVote>();
    public DbSet<ChatRoom> ChatRooms => Set<ChatRoom>();
    public DbSet<ChatMembership> ChatMemberships => Set<ChatMembership>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ForumThread> ForumThreads => Set<ForumThread>();
    public DbSet<ForumPost> ForumPosts => Set<ForumPost>();
    public DbSet<MemberStatisticTemplate> MemberStatisticTemplates => Set<MemberStatisticTemplate>();
    public DbSet<MemberStatisticAgeTier> MemberStatisticAgeTiers => Set<MemberStatisticAgeTier>();
    public DbSet<MemberStatisticEvaluation> MemberStatisticEvaluations => Set<MemberStatisticEvaluation>();
    public DbSet<BlsvDivisionImport> BlsvDivisionImports => Set<BlsvDivisionImport>();
    public DbSet<BlsvDivisionEntry> BlsvDivisionEntries => Set<BlsvDivisionEntry>();
    public DbSet<BlsvGroupMatchResult> BlsvGroupMatchResults => Set<BlsvGroupMatchResult>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseSession> CourseSessions => Set<CourseSession>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<CourseLeaderAssignment> CourseLeaderAssignments => Set<CourseLeaderAssignment>();
    public DbSet<CourseEnrollment> CourseEnrollments => Set<CourseEnrollment>();
    public DbSet<CourseWaitlistEntry> CourseWaitlistEntries => Set<CourseWaitlistEntry>();
    public DbSet<CourseAttendance> CourseAttendances => Set<CourseAttendance>();
    public DbSet<CoursePaymentRun> CoursePaymentRuns => Set<CoursePaymentRun>();
    public DbSet<CoursePaymentEvent> CoursePaymentEvents => Set<CoursePaymentEvent>();

    /// <summary>Speichert Zeitpunkte als UTC-Ticks, damit sie in SQLite sortiert und verglichen werden können.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
    }

    /// <summary>Konfiguriert Schlüssel, Beziehungen, Indizes und Spaltentypen.</summary>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<Event>().Property(x => x.Revision).IsConcurrencyToken();
        builder.Entity<EventInvitationRecipient>().HasKey(x => new { x.EventInvitationId, x.MemberId });
        builder.Entity<EventInvitationRecipient>().HasOne<EventInvitation>().WithMany().HasForeignKey(x => x.EventInvitationId);
        builder.Entity<EventNotice>().HasOne<MemberAccount>().WithMany().HasForeignKey(x => x.MemberAccountId);
        builder.Entity<EventNotice>().HasIndex(x => new { x.MemberAccountId, x.EventKey }).IsUnique();
        builder.Entity<PushDevice>().HasOne<MemberAccount>().WithMany().HasForeignKey(x => x.MemberAccountId);
        builder.Entity<PushDevice>().HasIndex(x => x.EndpointHash).IsUnique();
        builder.Entity<PushDelivery>().HasIndex(x => new { x.EventNoticeId, x.PushDeviceId }).IsUnique();
        builder.Entity<PushDelivery>().HasIndex(x => new { x.Status, x.NextAttemptAt });
        builder.Entity<OrganizationWebPushSettings>(entity =>
        {
            entity.HasKey(item => item.OrganizationId);
            entity.Property(item => item.PublicKey).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Subject).HasMaxLength(500).IsRequired();
            entity.Property(item => item.EncryptedPrivateKey).HasMaxLength(4000);
            entity.HasOne<Organization>().WithOne()
                .HasForeignKey<OrganizationWebPushSettings>(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        const string jsonColumnType = "TEXT";
        const string emptyObjectDefault = "'{}'";
        const string emptyArrayDefault = "'[]'";

        builder.Entity<Organization>(entity =>
        {
            entity.HasKey(organization => organization.OrganizationId);
            entity.Property(organization => organization.Name).HasMaxLength(200).IsRequired();
            entity.Property(organization => organization.Abbreviation).HasMaxLength(40);
            entity.Property(organization => organization.LegalName).HasMaxLength(250);
            entity.Property(organization => organization.Address).HasMaxLength(1000);
            entity.Property(organization => organization.ContactEmail).HasMaxLength(320);
            entity.Property(organization => organization.TimeZone).HasMaxLength(100).HasDefaultValue("UTC").IsRequired();
            entity.Property(organization => organization.Language).HasMaxLength(10).HasDefaultValue("de").IsRequired();
            entity.Property(organization => organization.Settings)
                .HasColumnType(jsonColumnType)
                .HasDefaultValueSql(emptyObjectDefault)
                .IsRequired();
            entity.HasIndex(organization => organization.Abbreviation).IsUnique();
            entity.Property(organization => organization.NextMemberNumber).HasDefaultValue(1L);
        });

        builder.Entity<OrganizationLogo>(entity =>
        {
            entity.HasKey(logo => logo.OrganizationId);
            entity.Property(logo => logo.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(logo => logo.ImageData).HasColumnType("BLOB").IsRequired();
            entity.HasOne<Organization>()
                .WithOne()
                .HasForeignKey<OrganizationLogo>(logo => logo.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OrganizationSmtpSettings>(entity =>
        {
            entity.HasKey(item => item.OrganizationId);
            entity.Property(item => item.Host).HasMaxLength(255).IsRequired();
            entity.Property(item => item.From).HasMaxLength(320).IsRequired();
            entity.Property(item => item.PublicBaseUrl).HasMaxLength(500).IsRequired();
            entity.Property(item => item.Username).HasMaxLength(255);
            entity.Property(item => item.EncryptedPassword).HasMaxLength(4000);
            entity.HasOne<Organization>()
                .WithOne()
                .HasForeignKey<OrganizationSmtpSettings>(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EmailTemplate>(entity =>
        {
            entity.HasKey(item => item.EmailTemplateId);
            entity.Property(item => item.OrganizationId).IsRequired();
            entity.Property(item => item.Name).HasMaxLength(200).UseCollation("NOCASE").IsRequired();
            entity.Property(item => item.Subject).HasMaxLength(500).IsRequired();
            entity.Property(item => item.Body).HasColumnType("text").IsRequired();
            entity.Property(item => item.IsActive).HasDefaultValue(true);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.Name }).IsUnique();
        });

        builder.Entity<NotificationEmailTemplate>(entity =>
        {
            entity.HasKey(item => item.NotificationEmailTemplateId);
            entity.Property(item => item.NotificationType).HasMaxLength(80).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EmailTemplate>().WithMany()
                .HasForeignKey(item => item.EmailTemplateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.NotificationType }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.EmailTemplateId });
        });

        builder.Entity<EmailCampaign>(entity =>
        {
            entity.HasKey(item => item.EmailCampaignId);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Subject).HasMaxLength(500).IsRequired();
            entity.Property(item => item.Body).HasColumnType("text").IsRequired();
            entity.Property(item => item.RecipientFilter).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyObjectDefault).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EmailTemplate>().WithMany().HasForeignKey(item => item.EmailTemplateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.Status, item.ScheduledAt });
        });

        builder.Entity<AutomatedEmailRule>(entity =>
        {
            entity.HasKey(item => item.AutomatedEmailRuleId);
            entity.Property(item => item.TriggerType).HasMaxLength(60).IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EmailTemplate>().WithMany().HasForeignKey(item => item.TemplateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.TriggerType }).IsUnique().HasFilter("\"IsActive\" = 1");
        });

        builder.Entity<AutomatedEmailDispatch>(entity =>
        {
            entity.HasKey(item => item.AutomatedEmailDispatchId);
            entity.Property(item => item.TriggerType).HasMaxLength(60).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.Property(item => item.ErrorMessage).HasMaxLength(1000);
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AutomatedEmailRule>().WithMany().HasForeignKey(item => item.AutomatedEmailRuleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId, item.TriggerType, item.OccasionDate }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.Status, item.ScheduledSendDate });
        });

        builder.Entity<Administrator>(entity =>
        {
            entity.HasAlternateKey(administrator => new { administrator.OrganizationId, administrator.Id });
            entity.HasOne(administrator => administrator.Organization)
                .WithMany()
                .HasForeignKey(administrator => administrator.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(administrator => new { administrator.OrganizationId, administrator.NormalizedEmail })
                .IsUnique();
            entity.Property(administrator => administrator.FirstName).HasMaxLength(100);
            entity.Property(administrator => administrator.LastName).HasMaxLength(100);
            entity.Property(administrator => administrator.Status).HasMaxLength(40).HasDefaultValue("Active").IsRequired();
        });

        builder.Entity<Member>(entity =>
        {
            entity.HasKey(member => member.MemberId);
            entity.HasAlternateKey(member => new { member.OrganizationId, member.MemberId });
            entity.HasIndex(member => new { member.OrganizationId, member.MemberNumber }).IsUnique();
            entity.Property(member => member.MemberType).HasMaxLength(40).IsRequired();
            entity.Property(member => member.Status).HasMaxLength(40).IsRequired();
            entity.Property(member => member.CustomFieldValues)
                .HasColumnType(jsonColumnType)
                .HasDefaultValueSql(emptyObjectDefault)
                .IsRequired();
            entity.Property(member => member.GroupIds)
                .HasColumnType(jsonColumnType)
                .HasDefaultValueSql(emptyArrayDefault)
                .IsRequired();
            entity.Property(member => member.FirstName).HasMaxLength(100);
            entity.Property(member => member.Gender).HasMaxLength(1);
            entity.Property(member => member.LastName).HasMaxLength(100);
            entity.Property(member => member.CompanyName).HasMaxLength(200);
            entity.OwnsOne(member => member.Address, address =>
            {
                address.Property(item => item.Street).HasColumnName("AddressStreet");
                address.Property(item => item.City).HasColumnName("AddressCity");
                address.Property(item => item.PostalCode).HasColumnName("AddressPostalCode");
            });
            entity.Property(member => member.PrimaryEmail).HasMaxLength(320);
            entity.Property(member => member.Phone).HasMaxLength(100);
            entity.Property(member => member.Mobile).HasMaxLength(100);
            entity.Property(member => member.HasNoBankAccount).HasDefaultValue(false);
            entity.Property(member => member.EmailConsentStatus).HasMaxLength(20).HasDefaultValue("Unknown").IsRequired();
            entity.Property(member => member.AutomatedEmailsEnabled).HasDefaultValue(false);
            entity.HasIndex(member => new { member.OrganizationId, member.Status });
            entity.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(member => member.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(member => member.Memberships)
                .WithOne()
                .HasForeignKey(membership => new { membership.OrganizationId, membership.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Honor>(entity =>
        {
            entity.HasKey(honor => honor.HonorId);
            entity.HasAlternateKey(honor => new { honor.OrganizationId, honor.HonorId });
            entity.Property(honor => honor.Name).HasMaxLength(200).UseCollation("NOCASE").IsRequired();
            entity.Property(honor => honor.Description).HasMaxLength(2000);
            entity.Property(honor => honor.FeeExemptionScope).HasMaxLength(20).HasDefaultValue("None").IsRequired();
            entity.Property(honor => honor.IsActive).HasDefaultValue(true);
            entity.HasIndex(honor => new { honor.OrganizationId, honor.Name }).IsUnique();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(honor => honor.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AnniversaryStages>(entity =>
        {
            entity.HasKey(item => item.AnniversaryStagesId);
            entity.HasIndex(item => item.OrganizationId).IsUnique();
            entity.Property(item => item.AgeStages)
                .HasColumnType(jsonColumnType)
                .HasDefaultValue(WeVerein.Api.Domain.AnniversaryStages.DefaultAgeStagesJson)
                .IsRequired();
            entity.Property(item => item.AgeEnabled).HasDefaultValue(true);
            entity.Property(item => item.MembershipYearStages)
                .HasColumnType(jsonColumnType)
                .HasDefaultValue(WeVerein.Api.Domain.AnniversaryStages.DefaultMembershipYearStagesJson)
                .IsRequired();
            entity.Property(item => item.MembershipYearsEnabled).HasDefaultValue(true);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MemberHonor>(entity =>
        {
            entity.HasKey(item => item.MemberHonorId);
            entity.Property(item => item.Comment).HasMaxLength(2000);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId, item.HonorId }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.HonorId });
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Honor>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.HonorId })
                .HasPrincipalKey(honor => new { honor.OrganizationId, honor.HonorId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MemberAccount>(entity =>
        {
            entity.HasKey(item => item.MemberAccountId);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId }).IsUnique();
            entity.HasIndex(item => item.NormalizedEmail).IsUnique();
            entity.HasIndex(item => item.InvitationHash).IsUnique();
            entity.Property(item => item.Email).HasMaxLength(320).IsRequired();
            entity.Property(item => item.NormalizedEmail).HasMaxLength(320).IsRequired();
            entity.Property(item => item.InvitationHash).HasMaxLength(64);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MemberInvitationBatch>(entity =>
        {
            entity.HasKey(item => item.MemberInvitationBatchId);
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<MemberInvitationBatch>().WithMany()
                .HasForeignKey(item => item.RetryOfMemberInvitationBatchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.Status, item.CreatedAt });
        });

        builder.Entity<MemberInvitationBatchItem>(entity =>
        {
            entity.HasKey(item => item.MemberInvitationBatchItemId);
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Reason).HasMaxLength(60);
            entity.Property(item => item.ErrorMessage).HasMaxLength(1000);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<MemberInvitationBatch>().WithMany()
                .HasForeignKey(item => item.MemberInvitationBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.MemberInvitationBatchId, item.Status });
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId });
        });

        builder.Entity<Membership>(entity =>
        {
            entity.HasKey(membership => membership.MembershipId);
            entity.Property(membership => membership.Status).HasMaxLength(40).IsRequired();
            entity.Property(membership => membership.GroupIds).HasColumnType(jsonColumnType).IsRequired();
            entity.HasIndex(membership => new { membership.OrganizationId, membership.MemberId });
        });

        builder.Entity<FeePlan>(entity =>
        {
            entity.HasKey(plan => plan.FeePlanId);
            entity.HasAlternateKey(plan => new { plan.OrganizationId, plan.FeePlanId });
            entity.Property(plan => plan.Name).HasMaxLength(200).IsRequired();
            entity.Property(plan => plan.Currency).HasMaxLength(3).IsRequired();
            entity.Property(plan => plan.BillingInterval).HasMaxLength(40).IsRequired();
            entity.Property(plan => plan.ProrationRule).HasMaxLength(40);
            entity.Property(plan => plan.Amount).HasPrecision(28, 8);
            entity.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(plan => plan.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(plan => new { plan.OrganizationId, plan.IsActive });
        });

        builder.Entity<ContributionGroup>(entity =>
        {
            entity.HasKey(item => item.ContributionGroupId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.ContributionGroupId });
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.EntryRule).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Scope).HasMaxLength(20).HasDefaultValue("Main").IsRequired();
            entity.Property(item => item.IsMandatory).HasDefaultValue(false);
            entity.Property(item => item.IsFamilyContribution).HasDefaultValue(false);
            entity.Property(item => item.SourceInterval).HasMaxLength(80);
            entity.HasIndex(item => new { item.OrganizationId, item.Name }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.GroupId });
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ContributionAgeTier>(entity =>
        {
            entity.HasKey(item => item.ContributionAgeTierId);
            entity.HasIndex(item => new { item.OrganizationId, item.ContributionGroupId, item.AgeFrom }).IsUnique();
            entity.HasOne<ContributionGroup>().WithMany(group => group.AgeTiers)
                .HasForeignKey(item => new { item.OrganizationId, item.ContributionGroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.ContributionGroupId })
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DfbNetImportIdentity>(entity =>
        {
            entity.HasKey(item => new { item.OrganizationId, item.ExternalNumber });
            entity.Property(item => item.ExternalNumber).HasMaxLength(100);
            entity.Property(item => item.SourceData).IsRequired();
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DfbNetImportDraft>(entity =>
        {
            entity.HasKey(item => item.DfbNetImportDraftId);
            entity.Property(item => item.ExternalNumber).HasMaxLength(100);
            entity.Property(item => item.SourceData).IsRequired();
            entity.Property(item => item.Issues).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.ExternalNumber });
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DfbNetImportSource>(entity =>
        {
            entity.HasKey(item => item.DfbNetImportSourceId);
            entity.Property(item => item.ExternalNumber).HasMaxLength(100).IsRequired();
            entity.Property(item => item.SourceData).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId });
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MemberImportIdentity>(entity =>
        {
            entity.HasKey(item => new { item.OrganizationId, item.RowHash });
            entity.Property(item => item.RowHash).HasMaxLength(64).IsRequired();
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ContributionGroupAssignment>(entity =>
        {
            entity.HasKey(item => item.ContributionGroupAssignmentId);
            entity.Property(item => item.EntryRuleAtAssignment).HasMaxLength(40).IsRequired();
            entity.Property(item => item.CurrencyAtAssignment).HasMaxLength(3).IsRequired();
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId, item.GroupId, item.ContributionGroupId, item.ValidFrom }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId, item.GroupId });
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ContributionGroup>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ContributionGroupId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.ContributionGroupId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId }).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExternalPayer>(entity =>
        {
            entity.HasKey(item => item.ExternalPayerId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.ExternalPayerId });
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Phone).HasMaxLength(100);
            entity.Property(item => item.Address).HasMaxLength(1000);
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ContributionPayerAssignment>(entity =>
        {
            entity.HasKey(item => new { item.OrganizationId, item.MemberId });
            entity.ToTable(table => table.HasCheckConstraint("CK_ContributionPayerAssignments_ExactlyOnePayer",
                "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)"));
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.PayerMemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExternalPayer>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ExternalPayerId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.ExternalPayerId }).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MemberBankAccount>(entity =>
        {
            entity.HasKey(item => item.MemberBankAccountId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.MemberBankAccountId });
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_MemberBankAccounts_ExactlyOnePayer",
                    "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)");
                table.HasCheckConstraint("CK_MemberBankAccounts_Identifier",
                    "\"Iban\" IS NOT NULL OR \"AccountHolder\" IS NOT NULL");
            });
            entity.Property(item => item.Iban).HasMaxLength(34);
            entity.Property(item => item.AccountHolder).HasMaxLength(200);
            entity.Property(item => item.Bic).HasMaxLength(11);
            entity.Property(item => item.BankName).HasMaxLength(200);
            entity.HasIndex(item => new { item.OrganizationId, item.PayerMemberId, item.Iban }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.ExternalPayerId, item.Iban }).IsUnique();
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.PayerMemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExternalPayer>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ExternalPayerId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.ExternalPayerId }).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DirectDebitMandate>(entity =>
        {
            entity.HasKey(item => item.DirectDebitMandateId);
            entity.ToTable(table => table.HasCheckConstraint("CK_DirectDebitMandates_ExactlyOnePayer",
                "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)"));
            entity.Property(item => item.MandateReference).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.Property(item => item.SourceIndicator).HasMaxLength(200);
            entity.HasIndex(item => new { item.OrganizationId, item.MandateReference }).IsUnique();
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.PayerMemberId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExternalPayer>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ExternalPayerId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.ExternalPayerId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<MemberBankAccount>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberBankAccountId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MemberBankAccountId }).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DirectDebitMandateDocument>(entity =>
        {
            entity.HasKey(item => item.DirectDebitMandateId);
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
            entity.HasIndex(item => item.OrganizationId);
            entity.HasOne<DirectDebitMandate>().WithOne()
                .HasForeignKey<DirectDebitMandateDocument>(item => item.DirectDebitMandateId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ContributionRun>(entity =>
        {
            entity.HasKey(run => run.ContributionRunId);
            entity.HasAlternateKey(run => new { run.OrganizationId, run.ContributionRunId });
            entity.Property(run => run.GroupingMode).HasMaxLength(40).IsRequired();
            entity.Property(run => run.Status).HasMaxLength(40).IsRequired();
            entity.HasIndex(run => new { run.OrganizationId, run.ContributionYear });
            entity.HasIndex(run => new { run.OrganizationId, run.GroupId });
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(run => run.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(run => new { run.OrganizationId, run.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ContributionClaim>(entity =>
        {
            entity.HasKey(claim => claim.ContributionClaimId);
            entity.Property(claim => claim.Amount).HasPrecision(28, 8);
            entity.Property(claim => claim.Currency).HasMaxLength(3).IsRequired();
            entity.Property(claim => claim.Status).HasMaxLength(40).IsRequired();
            entity.Property(claim => claim.FailureReason).HasMaxLength(500);
            entity.HasIndex(claim => new { claim.OrganizationId, claim.GroupId, claim.MemberId, claim.ContributionGroupId, claim.ContributionYear }).IsUnique();
            entity.HasIndex(claim => new { claim.OrganizationId, claim.ContributionYear, claim.Status });
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(claim => claim.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.PayerMemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExternalPayer>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.ExternalPayerId })
                .HasPrincipalKey(payer => new { payer.OrganizationId, payer.ExternalPayerId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ContributionGroup>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.ContributionGroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.ContributionGroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ContributionRun>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.ContributionRunId })
                .HasPrincipalKey(run => new { run.OrganizationId, run.ContributionRunId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Honor>().WithMany()
                .HasForeignKey(claim => new { claim.OrganizationId, claim.FeeExemptionHonorId })
                .HasPrincipalKey(honor => new { honor.OrganizationId, honor.HonorId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ContributionClaimEvent>(entity =>
        {
            entity.HasKey(item => item.ContributionClaimEventId);
            entity.Property(item => item.Kind).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.Amount).HasPrecision(28, 8);
            entity.Property(item => item.Reason).HasMaxLength(500);
            entity.HasIndex(item => new { item.OrganizationId, item.ContributionClaimId, item.OccurredAt });
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ContributionClaim>().WithMany()
                .HasForeignKey(item => item.ContributionClaimId)
                .HasPrincipalKey(claim => claim.ContributionClaimId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ContributionRun>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.ContributionRunId })
                .HasPrincipalKey(run => new { run.OrganizationId, run.ContributionRunId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PaymentFile>(entity =>
        {
            entity.HasKey(file => file.PaymentFileId);
            entity.Property(file => file.PaymentType).HasMaxLength(40).IsRequired();
            entity.Property(file => file.Status).HasMaxLength(40).IsRequired();
            entity.Property(file => file.FileName).HasMaxLength(255).IsRequired();
            entity.Property(file => file.FileData).HasColumnType("BLOB").IsRequired();
            entity.Property(file => file.TotalAmount).HasPrecision(28, 8);
            entity.HasIndex(file => new { file.OrganizationId, file.ContributionRunId })
                .IsUnique()
                .HasFilter("\"ContributionRunId\" IS NOT NULL");
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(file => file.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ContributionRun>().WithMany()
                .HasForeignKey(file => new { file.OrganizationId, file.ContributionRunId })
                .HasPrincipalKey(run => new { run.OrganizationId, run.ContributionRunId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ContributionRunPreNotification>(entity =>
        {
            entity.HasKey(item => item.ContributionRunPreNotificationId);
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_ContributionRunPreNotifications_ExactlyOnePayer",
                "(\"PayerMemberId\" IS NOT NULL AND \"ExternalPayerId\" IS NULL) OR (\"PayerMemberId\" IS NULL AND \"ExternalPayerId\" IS NOT NULL)"));
            entity.Property(item => item.PayerName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.RecipientEmail).HasMaxLength(320);
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.Property(item => item.ErrorReason).HasMaxLength(500);
            entity.HasIndex(item => new { item.OrganizationId, item.ContributionRunId });
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ContributionRun>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.ContributionRunId })
                .HasPrincipalKey(run => new { run.OrganizationId, run.ContributionRunId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.PayerMemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExternalPayer>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.ExternalPayerId })
                .HasPrincipalKey(payer => new { payer.OrganizationId, payer.ExternalPayerId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MemberTablePreference>(entity =>
        {
            entity.HasKey(preference => new { preference.OrganizationId, preference.AdministratorId });
            entity.Property(preference => preference.VisibleColumns).HasMaxLength(1000).IsRequired();
            entity.Property(preference => preference.SortField).HasMaxLength(40).IsRequired();
            entity.Property(preference => preference.SortDirection).HasMaxLength(4).IsRequired();
            entity.Property(preference => preference.FrozenColumn).HasMaxLength(40);
            entity.HasOne<Administrator>()
                .WithMany()
                .HasForeignKey(preference => new { preference.OrganizationId, preference.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AuditEntry>(entity =>
        {
            entity.HasKey(entry => entry.AuditEntryId);
            entity.Property(entry => entry.Action).HasMaxLength(100).IsRequired();
            entity.Property(entry => entry.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(entry => entry.ChangeSummary).HasMaxLength(500).IsRequired();
            entity.HasIndex(entry => new { entry.OrganizationId, entry.EntityType, entry.EntityId, entry.OccurredAt });
            entity.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(entry => entry.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Administrator>()
                .WithMany()
                .HasForeignKey(entry => new { entry.OrganizationId, entry.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Location>(entity =>
        {
            entity.HasKey(location => location.LocationId);
            entity.HasAlternateKey(location => new { location.OrganizationId, location.LocationId });
            entity.Property(location => location.Name).HasMaxLength(200).IsRequired();
            entity.Property(location => location.Address).HasMaxLength(500);
            entity.Property(location => location.IsBookable).HasDefaultValue(true);
            entity.Property(location => location.IsActive).HasDefaultValue(true);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(location => location.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(location => new { location.OrganizationId, location.Name });
        });

        builder.Entity<Event>(entity =>
        {
            entity.HasKey(item => item.EventId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.EventId });
            entity.Property(item => item.Title).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(5000);
            entity.Property(item => item.LocationText).HasMaxLength(200);
            entity.Property(item => item.Visibility).HasMaxLength(20).HasDefaultValue("Internal").IsRequired();
            entity.Property(item => item.TargetGroupIds).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Location).WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.LocationId })
                .HasPrincipalKey(location => new { location.OrganizationId, location.LocationId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.StartsAt });
        });

        builder.Entity<EventParticipation>(entity =>
        {
            entity.HasKey(item => item.EventParticipationId);
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Event>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.EventId })
                .HasPrincipalKey(evt => new { evt.OrganizationId, evt.EventId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.EventId, item.MemberId }).IsUnique();
        });

        builder.Entity<Meeting>(entity =>
        {
            entity.HasKey(meeting => meeting.MeetingId);
            entity.HasAlternateKey(meeting => new { meeting.OrganizationId, meeting.MeetingId });
            entity.Property(meeting => meeting.Agenda).HasColumnType(jsonColumnType).IsRequired();
            entity.Property(meeting => meeting.Minutes).HasColumnType("text");
            entity.Property(meeting => meeting.Status).HasMaxLength(40).IsRequired();
            entity.Property(meeting => meeting.VideoMeetingUrl).HasMaxLength(1000);
            entity.HasOne(meeting => meeting.Event).WithMany()
                .HasForeignKey(meeting => new { meeting.OrganizationId, meeting.EventId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.EventId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(meeting => new { meeting.OrganizationId, meeting.EventId }).IsUnique();
        });

        builder.Entity<Resolution>(entity =>
        {
            entity.HasKey(resolution => resolution.ResolutionId);
            entity.Property(resolution => resolution.Text).HasColumnType("text").IsRequired();
            entity.Property(resolution => resolution.Result).HasMaxLength(200).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(resolution => resolution.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Meeting>().WithMany()
                .HasForeignKey(resolution => new { resolution.OrganizationId, resolution.MeetingId })
                .HasPrincipalKey(meeting => new { meeting.OrganizationId, meeting.MeetingId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<MeetingAgendaItem>().WithMany()
                .HasForeignKey(resolution => new { resolution.OrganizationId, resolution.MeetingId, resolution.AgendaItemId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.MeetingId, item.AgendaItemId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(resolution => new { resolution.OrganizationId, resolution.MeetingId });
            entity.HasIndex(resolution => resolution.AgendaItemId);
        });

        builder.Entity<MeetingAgendaItem>(entity =>
        {
            entity.HasKey(item => item.AgendaItemId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.MeetingId, item.AgendaItemId });
            entity.Property(item => item.Title).HasMaxLength(500).IsRequired();
            entity.Property(item => item.Minutes).HasColumnType("text");
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Meeting>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MeetingId })
                .HasPrincipalKey(meeting => new { meeting.OrganizationId, meeting.MeetingId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.MeetingId, item.SortOrder });
        });

        builder.Entity<MeetingAttachment>(entity =>
        {
            entity.HasKey(attachment => attachment.MeetingAttachmentId);
            entity.Property(attachment => attachment.FileName).HasMaxLength(255).IsRequired();
            entity.Property(attachment => attachment.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(attachment => attachment.FileData).HasColumnType("BLOB").IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(attachment => attachment.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Meeting>().WithMany()
                .HasForeignKey(attachment => new { attachment.OrganizationId, attachment.MeetingId })
                .HasPrincipalKey(meeting => new { meeting.OrganizationId, meeting.MeetingId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(attachment => new { attachment.OrganizationId, attachment.MeetingId });
        });

        builder.Entity<Contact>(entity =>
        {
            entity.HasKey(contact => contact.ContactId);
            entity.Property(contact => contact.ContactType).HasMaxLength(40).IsRequired();
            entity.Property(contact => contact.FirstName).HasMaxLength(100);
            entity.Property(contact => contact.LastName).HasMaxLength(100);
            entity.Property(contact => contact.CompanyName).HasMaxLength(200);
            entity.Property(contact => contact.Email).HasMaxLength(320);
            entity.Property(contact => contact.Phone).HasMaxLength(100);
            entity.Property(contact => contact.Address).HasMaxLength(1000);
            entity.Property(contact => contact.Notes).HasMaxLength(5000);
            entity.Property(contact => contact.EmailConsentStatus).HasMaxLength(20).HasDefaultValue("Unknown").IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(contact => contact.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany().HasForeignKey(contact => new { contact.OrganizationId, contact.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(contact => new { contact.OrganizationId, contact.ContactType });
        });

        builder.Entity<FinancialAccount>(entity =>
        {
            entity.HasKey(account => account.FinancialAccountId);
            entity.HasAlternateKey(account => new { account.OrganizationId, account.FinancialAccountId });
            entity.Property(account => account.Name).HasMaxLength(200).IsRequired();
            entity.Property(account => account.AccountType).HasMaxLength(40).IsRequired();
            entity.Property(account => account.Currency).HasMaxLength(3).IsRequired();
            entity.Property(account => account.OpeningBalance).HasPrecision(28, 8);
            entity.Property(account => account.Revision).IsConcurrencyToken();
            entity.HasOne<Organization>().WithMany().HasForeignKey(account => account.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<FinancialTransaction>(entity =>
        {
            entity.HasKey(transaction => transaction.TransactionId);
            entity.Property(transaction => transaction.Amount).HasPrecision(28, 8);
            entity.Property(transaction => transaction.Currency).HasMaxLength(3).IsRequired();
            entity.Property(transaction => transaction.Direction).HasMaxLength(40).IsRequired();
            entity.Property(transaction => transaction.Status).HasMaxLength(40).IsRequired();
            entity.Property(transaction => transaction.Purpose).HasMaxLength(1000);
            entity.HasOne<FinancialAccount>().WithMany()
                .HasForeignKey(transaction => new { transaction.OrganizationId, transaction.FinancialAccountId })
                .HasPrincipalKey(account => new { account.OrganizationId, account.FinancialAccountId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(transaction => new { transaction.OrganizationId, transaction.BookingDate });
        });

        builder.Entity<EmailLog>(entity =>
        {
            entity.HasKey(log => log.EmailLogId);
            entity.Property(log => log.Recipient).HasMaxLength(320).IsRequired();
            entity.Property(log => log.Subject).HasMaxLength(500).IsRequired();
            entity.Property(log => log.Status).HasMaxLength(40).IsRequired();
            entity.Property(log => log.Module).HasMaxLength(100).IsRequired();
            entity.Property(log => log.RelatedEntityType).HasMaxLength(100);
            entity.Property(log => log.Body).HasColumnType("text");
            entity.Property(log => log.ErrorMessage).HasMaxLength(1000);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(log => log.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(log => new { log.OrganizationId, log.Module, log.SentAt });
            entity.HasIndex(log => new { log.OrganizationId, log.RelatedEntityType, log.RelatedEntityId });
        });

        builder.Entity<AdministratorInvitation>(entity =>
        {
            entity.HasKey(invitation => invitation.AdministratorInvitationId);
            entity.Property(invitation => invitation.Email).HasMaxLength(320).IsRequired();
            entity.Property(invitation => invitation.FirstName).HasMaxLength(100);
            entity.Property(invitation => invitation.LastName).HasMaxLength(100);
            entity.Property(invitation => invitation.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(invitation => invitation.TokenHash).IsUnique();
            entity.HasIndex(invitation => new { invitation.OrganizationId, invitation.Email });
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(invitation => invitation.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Administrator>()
                .WithMany()
                .HasForeignKey(invitation => new { invitation.OrganizationId, invitation.InvitedBy })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<OrganizationRole>(entity =>
        {
            entity.HasKey(role => role.RoleId);
            entity.HasAlternateKey(role => new { role.OrganizationId, role.RoleId });
            entity.Property(role => role.Name).HasMaxLength(100).IsRequired();
            entity.Property(role => role.Permissions).HasColumnType(jsonColumnType).IsRequired();
            entity.HasIndex(role => new { role.OrganizationId, role.Name }).IsUnique();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(role => role.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AdministratorRoleAssignment>(entity =>
        {
            entity.HasKey(assignment => new { assignment.OrganizationId, assignment.AdministratorId, assignment.RoleId });
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(assignment => new { assignment.OrganizationId, assignment.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<OrganizationRole>().WithMany()
                .HasForeignKey(assignment => new { assignment.OrganizationId, assignment.RoleId })
                .HasPrincipalKey(role => new { role.OrganizationId, role.RoleId })
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Group>(entity =>
        {
            entity.HasKey(group => group.GroupId);
            entity.HasAlternateKey(group => new { group.OrganizationId, group.GroupId });
            entity.Property(group => group.Name).HasMaxLength(200).IsRequired();
            entity.Property(group => group.Description).HasMaxLength(2000);
            entity.Property(group => group.ShowInAdmissionForm).HasDefaultValue(false);
            entity.Property(group => group.SportDivisionCode).HasMaxLength(50);
            entity.Property(group => group.IsClubAssociationRelevant).HasDefaultValue(true);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(group => group.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(group => new { group.OrganizationId, group.ParentGroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ContributionGroup>().WithMany()
                .HasForeignKey(group => new { group.OrganizationId, group.ContributionGroupId })
                .HasPrincipalKey(item => new { item.OrganizationId, item.ContributionGroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(group => new { group.OrganizationId, group.Name })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false");
            entity.HasIndex(group => group.OrganizationId)
                .IsUnique()
                .HasDatabaseName("IX_Groups_OrganizationId_MainGroup")
                .HasFilter("\"IsMainGroup\" = true");
        });

        builder.Entity<GroupAssignment>(entity =>
        {
            entity.HasKey(assignment => assignment.GroupAssignmentId);
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_GroupAssignments_ExactlyOnePerson",
                "(\"MemberId\" IS NULL) <> (\"AdministratorId\" IS NULL)"));
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(assignment => new { assignment.OrganizationId, assignment.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(assignment => new { assignment.OrganizationId, assignment.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(assignment => new { assignment.OrganizationId, assignment.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(assignment => new { assignment.OrganizationId, assignment.GroupId, assignment.MemberId }).IsUnique();
            entity.HasIndex(assignment => new { assignment.OrganizationId, assignment.GroupId, assignment.AdministratorId }).IsUnique();
        });

        builder.Entity<CustomFieldDefinition>(entity =>
        {
            entity.HasKey(field => field.CustomFieldId);
            entity.HasAlternateKey(field => new { field.OrganizationId, field.CustomFieldId });
            entity.Property(field => field.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(field => field.Label).HasMaxLength(200).IsRequired();
            entity.Property(field => field.FieldType).HasMaxLength(40).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(field => field.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(field => new { field.OrganizationId, field.EntityType, field.Label })
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false");
        });

        builder.Entity<CustomFieldValue>(entity =>
        {
            entity.HasKey(value => value.CustomFieldValueId);
            entity.Property(value => value.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(value => value.Value).HasMaxLength(4000).IsRequired();
            entity.HasOne<CustomFieldDefinition>().WithMany()
                .HasForeignKey(value => new { value.OrganizationId, value.CustomFieldId })
                .HasPrincipalKey(field => new { field.OrganizationId, field.CustomFieldId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(value => new { value.OrganizationId, value.CustomFieldId, value.EntityType, value.EntityId }).IsUnique();
        });

        builder.Entity<DashboardPreference>(entity =>
        {
            entity.HasKey(preference => new { preference.OrganizationId, preference.AdministratorId });
            entity.Property(preference => preference.Widgets).HasColumnType(jsonColumnType).IsRequired();
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(preference => new { preference.OrganizationId, preference.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LoginEntry>(entity =>
        {
            entity.HasKey(entry => entry.LoginEntryId);
            entity.Property(entry => entry.Result).HasMaxLength(40).IsRequired();
            entity.Property(entry => entry.IpAddress).HasMaxLength(100);
            entity.Property(entry => entry.Device).HasMaxLength(500);
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(entry => new { entry.OrganizationId, entry.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entry => new { entry.OrganizationId, entry.OccurredAt });
        });

        builder.Entity<MemberLoginEntry>(entity =>
        {
            entity.HasKey(entry => entry.MemberLoginEntryId);
            entity.Property(entry => entry.Result).HasMaxLength(40).IsRequired();
            entity.Property(entry => entry.IpAddress).HasMaxLength(100);
            entity.Property(entry => entry.Device).HasMaxLength(500);
            entity.HasOne<MemberAccount>().WithMany()
                .HasForeignKey(entry => entry.MemberAccountId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(entry => new { entry.OrganizationId, entry.OccurredAt });
        });

        builder.Entity<PasswordResetToken>(entity =>
        {
            entity.HasKey(token => token.PasswordResetTokenId);
            entity.Property(token => token.AccountType).HasMaxLength(40).IsRequired();
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(token => new { token.OrganizationId, token.AccountType, token.AccountId }).IsUnique();
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(token => token.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<NotificationLog>(entity =>
        {
            entity.HasKey(log => log.NotificationLogId);
            entity.Property(log => log.Channel).HasMaxLength(40).IsRequired();
            entity.Property(log => log.Status).HasMaxLength(40).IsRequired();
            entity.Property(log => log.RelatedEntityType).HasMaxLength(100);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(log => log.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(log => new { log.OrganizationId, log.CreatedAt });
        });

        builder.Entity<RecycleBinEntry>(entity =>
        {
            entity.HasKey(entry => entry.RecycleBinEntryId);
            entity.Property(entry => entry.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(entry => entry.EntityData).HasColumnType(jsonColumnType).IsRequired();
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(entry => new { entry.OrganizationId, entry.DeletedBy })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entry => new { entry.OrganizationId, entry.EntityType, entry.EntityId, entry.IsPermanentlyDeleted });
        });

        builder.Entity<OrganizationTask>(entity =>
        {
            entity.HasKey(task => task.TaskId);
            entity.HasAlternateKey(task => new { task.OrganizationId, task.TaskId });
            entity.Property(task => task.Title).HasMaxLength(300).IsRequired();
            entity.Property(task => task.Description).HasMaxLength(5000);
            entity.Property(task => task.Status).HasMaxLength(40).IsRequired();
            entity.Property(task => task.AssigneeIds).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(task => task.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(task => new { task.OrganizationId, task.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(task => new { task.OrganizationId, task.Status, task.DueAt });
            entity.HasIndex(task => new { task.OrganizationId, task.GroupId });
        });

        builder.Entity<TaskComment>(entity =>
        {
            entity.HasKey(comment => comment.TaskCommentId);
            entity.Property(comment => comment.Body).HasMaxLength(5000).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(comment => comment.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<OrganizationTask>().WithMany()
                .HasForeignKey(comment => new { comment.OrganizationId, comment.TaskId })
                .HasPrincipalKey(task => new { task.OrganizationId, task.TaskId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(comment => new { comment.OrganizationId, comment.TaskId, comment.CreatedAt });
        });

        builder.Entity<FileFolder>(entity =>
        {
            entity.HasKey(folder => folder.FileFolderId);
            entity.HasAlternateKey(folder => new { folder.OrganizationId, folder.FileFolderId });
            entity.Property(folder => folder.Name).HasMaxLength(200).UseCollation("NOCASE").IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(folder => folder.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<FileFolder>().WithMany()
                .HasForeignKey(folder => new { folder.OrganizationId, folder.ParentFolderId })
                .HasPrincipalKey(folder => new { folder.OrganizationId, folder.FileFolderId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(folder => new { folder.OrganizationId, folder.ParentFolderId, folder.Name }).IsUnique();
            entity.HasIndex(folder => new { folder.OrganizationId, folder.Name }).IsUnique()
                .HasFilter("\"ParentFolderId\" IS NULL");
        });

        builder.Entity<FileEntry>(entity =>
        {
            entity.HasKey(file => file.FileEntryId);
            entity.HasAlternateKey(file => new { file.OrganizationId, file.FileEntryId });
            entity.Property(file => file.Name).HasMaxLength(300).UseCollation("NOCASE").IsRequired();
            entity.Property(file => file.StorageKey).HasMaxLength(100).IsRequired();
            entity.Property(file => file.MimeType).HasMaxLength(200).IsRequired();
            entity.Property(file => file.Content).HasColumnType("BLOB");
            entity.Property(file => file.ContentSha256).HasMaxLength(64);
            entity.Property(file => file.PublicToken).HasMaxLength(100);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(file => file.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<FileFolder>().WithMany()
                .HasForeignKey(file => new { file.OrganizationId, file.FolderId })
                .HasPrincipalKey(folder => new { folder.OrganizationId, folder.FileFolderId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(file => new { file.OrganizationId, file.FolderId, file.Name }).IsUnique();
            entity.HasIndex(file => new { file.OrganizationId, file.Name }).IsUnique()
                .HasFilter("\"FolderId\" IS NULL");
            entity.HasIndex(file => file.StorageKey).IsUnique();
            entity.HasIndex(file => file.PublicToken).IsUnique();
        });

        builder.Entity<FileShare>(entity =>
        {
            entity.ToTable(table => table.HasCheckConstraint("CK_FileShares_Target",
                "(\"FileEntryId\" IS NULL) <> (\"FileFolderId\" IS NULL)"));
            entity.HasKey(share => share.FileShareId);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(share => share.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<FileEntry>().WithMany()
                .HasForeignKey(share => new { share.OrganizationId, share.FileEntryId })
                .HasPrincipalKey(file => new { file.OrganizationId, file.FileEntryId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<FileFolder>().WithMany()
                .HasForeignKey(share => new { share.OrganizationId, share.FileFolderId })
                .HasPrincipalKey(folder => new { folder.OrganizationId, folder.FileFolderId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(share => share.GroupId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(share => new { share.OrganizationId, share.FileEntryId, share.GroupId }).IsUnique();
            entity.HasIndex(share => new { share.OrganizationId, share.FileFolderId, share.GroupId }).IsUnique();
        });

        builder.Entity<PortalPreference>(entity =>
        {
            entity.HasKey(item => item.PortalPreferenceId);
            entity.Property(item => item.NotificationSettings).HasColumnType(jsonColumnType).IsRequired();
            entity.Property(item => item.VisibleProfileFields).HasColumnType(jsonColumnType).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId }).IsUnique();
        });

        builder.Entity<MemberRequest>(entity =>
        {
            entity.HasKey(item => item.MemberRequestId);
            entity.Property(item => item.RequestType).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Payload).HasColumnType(jsonColumnType).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.Property(item => item.DecisionNote).HasMaxLength(1000);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId, item.SubmittedAt });
            entity.HasIndex(item => new { item.OrganizationId, item.Status });
        });

        builder.Entity<MemberRequestAttachment>(entity =>
        {
            entity.HasKey(item => item.MemberRequestAttachmentId);
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.MimeType).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Content).HasColumnType("BLOB").IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<MemberRequest>().WithMany()
                .HasForeignKey(item => item.MemberRequestId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberRequestId });
            entity.HasIndex(item => new { item.OrganizationId, item.RetainUntil });
        });

        builder.Entity<EventInvitation>(entity =>
        {
            entity.HasKey(item => item.EventInvitationId);
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.EventId, item.InvitedAt });
        });

        builder.Entity<DataQualityIssue>(entity =>
        {
            entity.HasKey(issue => issue.DataQualityIssueId);
            entity.Property(issue => issue.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(issue => issue.Code).HasMaxLength(100).IsRequired();
            entity.Property(issue => issue.Description).HasMaxLength(1000).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(issue => issue.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(issue => new { issue.OrganizationId, issue.EntityType, issue.EntityId, issue.Code }).IsUnique();
        });

        builder.Entity<AdmissionForm>(entity =>
        {
            entity.HasKey(item => item.AdmissionFormId);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Fields).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.FreeText).HasMaxLength(4000);
            entity.Property(item => item.IsPublished).HasDefaultValue(false);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.Name });
        });

        builder.Entity<AdmissionRequest>(entity =>
        {
            entity.HasKey(item => item.AdmissionRequestId);
            entity.Property(item => item.DepartmentIds).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.MemberData).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyObjectDefault).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.Property(item => item.DecisionNote).HasMaxLength(1000);
            entity.Property(item => item.SubmissionKey).HasMaxLength(100);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.Status, item.SubmittedAt });
            entity.HasIndex(item => new { item.OrganizationId, item.SubmissionKey })
                .IsUnique()
                .HasFilter("\"SubmissionKey\" IS NOT NULL");
        });

        builder.Entity<Poll>(entity =>
        {
            entity.HasKey(item => item.PollId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.PollId });
            entity.Property(item => item.Title).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(2000);
            entity.Property(item => item.SelectionMode).HasMaxLength(20).IsRequired();
            entity.Property(item => item.Visibility).HasMaxLength(20).IsRequired();
            entity.Property(item => item.TargetGroupIds).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.ResultVisibility).HasMaxLength(20).IsRequired();
            entity.Property(item => item.IsAnonymous).HasDefaultValue(true);
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.ClosesAt });
        });

        builder.Entity<PollOption>(entity =>
        {
            entity.HasKey(item => item.PollOptionId);
            entity.Property(item => item.Text).HasMaxLength(200).IsRequired();
            entity.HasOne<Poll>().WithMany().HasForeignKey(item => item.PollId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.PollId, item.SortOrder });
        });

        builder.Entity<PollVote>(entity =>
        {
            entity.HasKey(item => item.PollVoteId);
            entity.HasOne<Poll>().WithMany().HasForeignKey(item => item.PollId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<PollOption>().WithMany().HasForeignKey(item => item.PollOptionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.PollId, item.VoterMemberId, item.PollOptionId }).IsUnique();
        });

        builder.Entity<ChatRoom>(entity =>
        {
            entity.HasKey(item => item.ChatRoomId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.ChatRoomId });
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.RoomType).HasMaxLength(20).IsRequired();
            entity.Property(item => item.PostingPolicy).HasMaxLength(30).IsRequired();
            entity.Property(item => item.ReactionPolicy).HasMaxLength(30).IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Group>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.RoomType });
        });

        builder.Entity<ChatMembership>(entity =>
        {
            entity.HasKey(item => new { item.OrganizationId, item.ChatRoomId, item.MemberId });
            entity.Property(item => item.Role).HasMaxLength(20).IsRequired();
            entity.HasOne<ChatRoom>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ChatRoomId })
                .HasPrincipalKey(room => new { room.OrganizationId, room.ChatRoomId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId });
        });

        builder.Entity<ChatMessage>(entity =>
        {
            entity.HasKey(item => item.ChatMessageId);
            entity.Property(item => item.Body).HasMaxLength(4000).IsRequired();
            entity.Property(item => item.AttachmentIds).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.ReportStatus).HasMaxLength(20).HasDefaultValue("None").IsRequired();
            entity.Property(item => item.ReportReason).HasMaxLength(1000);
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ChatRoom>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ChatRoomId })
                .HasPrincipalKey(room => new { room.OrganizationId, room.ChatRoomId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.SenderId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.ChatRoomId, item.SentAt });
        });

        builder.Entity<ForumThread>(entity =>
        {
            entity.HasKey(item => item.ForumThreadId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.ForumThreadId });
            entity.Property(item => item.Title).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Visibility).HasMaxLength(20).IsRequired();
            entity.Property(item => item.TargetGroupIds).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.CreatedBy })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.CreatedAt });
        });

        builder.Entity<ForumPost>(entity =>
        {
            entity.HasKey(item => item.ForumPostId);
            entity.Property(item => item.Body).HasMaxLength(4000).IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ForumThread>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.ForumThreadId })
                .HasPrincipalKey(thread => new { thread.OrganizationId, thread.ForumThreadId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Member>().WithMany().HasForeignKey(item => new { item.OrganizationId, item.AuthorId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.ForumThreadId, item.CreatedAt });
        });

        builder.Entity<BackupRun>(entity =>
        {
            entity.HasKey(item => item.BackupRunId);
            entity.Property(item => item.DatabaseReference).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.Property(item => item.StorageReference).HasMaxLength(1000);
            entity.Property(item => item.Checksum).HasMaxLength(128);
            entity.Property(item => item.FailureReason).HasMaxLength(1000);
            entity.HasIndex(item => new { item.DatabaseReference, item.StartedAt });
        });

        builder.Entity<OperationAuditEntry>(entity =>
        {
            entity.HasKey(item => item.OperationAuditEntryId);
            entity.Property(item => item.Action).HasMaxLength(100).IsRequired();
            entity.Property(item => item.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Actor).HasMaxLength(200).IsRequired();
            entity.Property(item => item.DatabaseReference).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Summary).HasMaxLength(1000).IsRequired();
            entity.HasIndex(item => item.OccurredAt);
        });

        builder.Entity<MemberStatisticTemplate>(entity =>
        {
            entity.HasKey(item => item.MemberStatisticTemplateId);
            entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
            entity.Property(item => item.CalculationMethod).HasMaxLength(40).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(item => item.AgeTiers).WithOne()
                .HasForeignKey(item => item.MemberStatisticTemplateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.Name });
        });

        builder.Entity<MemberStatisticAgeTier>(entity =>
        {
            entity.HasKey(item => item.MemberStatisticAgeTierId);
            entity.HasIndex(item => new { item.OrganizationId, item.MemberStatisticTemplateId, item.AgeFrom });
        });

        builder.Entity<MemberStatisticEvaluation>(entity =>
        {
            entity.HasKey(item => item.MemberStatisticEvaluationId);
            entity.Property(item => item.TemplateName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.TemplateDefinition).HasColumnType(jsonColumnType).IsRequired();
            entity.Property(item => item.Scope).HasMaxLength(20).IsRequired();
            entity.Property(item => item.Groups).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.Result).HasColumnType(jsonColumnType).IsRequired();
            entity.Property(item => item.DataNotes).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.CreatedAt });
        });

        builder.Entity<BlsvDivisionImport>(entity =>
        {
            entity.HasKey(item => item.BlsvDivisionImportId);
            entity.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.ImportedBy })
                .HasPrincipalKey(admin => new { admin.OrganizationId, admin.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.OrganizationId).IsUnique();
        });

        builder.Entity<BlsvDivisionEntry>(entity =>
        {
            entity.HasKey(item => item.BlsvDivisionEntryId);
            entity.Property(item => item.SportName).HasMaxLength(300).IsRequired();
            entity.Property(item => item.AssociationName).HasMaxLength(300).IsRequired();
            entity.Property(item => item.DivisionCode).HasMaxLength(2).IsRequired();
            entity.HasOne<BlsvDivisionImport>().WithMany()
                .HasForeignKey(item => item.BlsvDivisionImportId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.BlsvDivisionImportId });
        });

        builder.Entity<BlsvGroupMatchResult>(entity =>
        {
            entity.HasKey(item => item.BlsvGroupMatchResultId);
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.Property(item => item.MatchedSportName).HasMaxLength(300);
            entity.Property(item => item.MatchedAssociationName).HasMaxLength(300);
            entity.Property(item => item.MatchedDivisionCode).HasMaxLength(50);
            entity.Property(item => item.Candidates).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.HasOne<BlsvDivisionImport>().WithMany()
                .HasForeignKey(item => item.BlsvDivisionImportId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Group>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.GroupId })
                .HasPrincipalKey(group => new { group.OrganizationId, group.GroupId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.BlsvDivisionImportId, item.GroupId }).IsUnique();
        });

        builder.Entity<Course>(entity =>
        {
            entity.HasKey(item => item.CourseId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.CourseId });
            entity.Property(item => item.Title).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(5000);
            entity.Property(item => item.Category).HasMaxLength(100);
            entity.Property(item => item.LocationText).HasMaxLength(200);
            entity.Property(item => item.LeaderName).HasMaxLength(200);
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.MemberPrice).HasPrecision(28, 8);
            entity.Property(item => item.ExternalPrice).HasPrecision(28, 8);
            entity.Property(item => item.CancellationFee).HasPrecision(28, 8);
            entity.Property(item => item.FormFields).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyArrayDefault).IsRequired();
            entity.Property(item => item.IsPublished).HasDefaultValue(false);
            entity.Property(item => item.IsMembersOnly).HasDefaultValue(false);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Location>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.LocationId })
                .HasPrincipalKey(location => new { location.OrganizationId, location.LocationId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.IsPublished, item.RegistrationDeadline });
            entity.HasIndex(item => new { item.OrganizationId, item.Category });
        });

        builder.Entity<CourseSession>(entity =>
        {
            entity.HasKey(item => item.CourseSessionId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.CourseSessionId });
            entity.Property(item => item.Title).HasMaxLength(200);
            entity.HasOne<Course>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseId })
                .HasPrincipalKey(course => new { course.OrganizationId, course.CourseId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.CourseId, item.StartsAt });
        });

        builder.Entity<Participant>(entity =>
        {
            entity.HasKey(item => item.ParticipantId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.ParticipantId });
            entity.Property(item => item.FirstName).HasMaxLength(100);
            entity.Property(item => item.LastName).HasMaxLength(100);
            entity.Property(item => item.CompanyName).HasMaxLength(200);
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.Phone).HasMaxLength(100);
            entity.Property(item => item.AddressStreet).HasMaxLength(500);
            entity.Property(item => item.AddressCity).HasMaxLength(200);
            entity.Property(item => item.AddressPostalCode).HasMaxLength(20);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.LastName, item.FirstName });
        });

        builder.Entity<CourseLeaderAssignment>(entity =>
        {
            entity.HasKey(item => item.CourseLeaderAssignmentId);
            entity.HasOne<Course>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseId })
                .HasPrincipalKey(course => new { course.OrganizationId, course.CourseId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Administrator>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.AdministratorId })
                .HasPrincipalKey(administrator => new { administrator.OrganizationId, administrator.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.CourseId, item.AdministratorId }).IsUnique();
            entity.HasIndex(item => new { item.OrganizationId, item.AdministratorId });
        });

        builder.Entity<CourseEnrollment>(entity =>
        {
            entity.HasKey(item => item.CourseEnrollmentId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.CourseEnrollmentId });
            entity.ToTable(table => table.HasCheckConstraint("CK_CourseEnrollments_ExactlyOneParticipant",
                "(\"MemberId\" IS NOT NULL AND \"ParticipantId\" IS NULL) OR (\"MemberId\" IS NULL AND \"ParticipantId\" IS NOT NULL)"));
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.Property(item => item.PaymentStatus).HasMaxLength(20).IsRequired();
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.PriceAtEnrollment).HasPrecision(28, 8);
            entity.Property(item => item.CancellationFee).HasPrecision(28, 8);
            entity.Property(item => item.PayerName).HasMaxLength(200);
            entity.Property(item => item.PayerEmail).HasMaxLength(320);
            entity.Property(item => item.PayerInvoiceAddress).HasMaxLength(1000);
            entity.Property(item => item.PayerIban).HasMaxLength(34);
            entity.Property(item => item.PayerAccountHolder).HasMaxLength(200);
            entity.Property(item => item.PayerBic).HasMaxLength(11);
            entity.Property(item => item.PayerMandateReference).HasMaxLength(100);
            entity.Property(item => item.Answers).HasColumnType(jsonColumnType).HasDefaultValueSql(emptyObjectDefault).IsRequired();
            entity.Property(item => item.ConfirmationTokenHash).HasMaxLength(64);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Course>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseId })
                .HasPrincipalKey(course => new { course.OrganizationId, course.CourseId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Member>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.MemberId })
                .HasPrincipalKey(member => new { member.OrganizationId, member.MemberId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Participant>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.ParticipantId })
                .HasPrincipalKey(participant => new { participant.OrganizationId, participant.ParticipantId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CoursePaymentRun>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CoursePaymentRunId })
                .HasPrincipalKey(run => new { run.OrganizationId, run.CoursePaymentRunId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.CourseId, item.Status });
            entity.HasIndex(item => new { item.OrganizationId, item.MemberId });
            entity.HasIndex(item => new { item.OrganizationId, item.ParticipantId });
            entity.HasIndex(item => new { item.OrganizationId, item.PaymentStatus });
            entity.HasIndex(item => item.ConfirmationTokenHash).IsUnique()
                .HasFilter("\"ConfirmationTokenHash\" IS NOT NULL");
        });

        builder.Entity<CourseWaitlistEntry>(entity =>
        {
            entity.HasKey(item => item.CourseWaitlistEntryId);
            entity.Property(item => item.Status).HasMaxLength(20).IsRequired();
            entity.HasOne<Course>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseId })
                .HasPrincipalKey(course => new { course.OrganizationId, course.CourseId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CourseEnrollment>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseEnrollmentId })
                .HasPrincipalKey(enrollment => new { enrollment.OrganizationId, enrollment.CourseEnrollmentId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.CourseId, item.Status, item.CreatedAt });
            entity.HasIndex(item => item.CourseEnrollmentId).IsUnique();
        });

        builder.Entity<CourseAttendance>(entity =>
        {
            entity.HasKey(item => item.CourseAttendanceId);
            entity.HasOne<Course>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseId })
                .HasPrincipalKey(course => new { course.OrganizationId, course.CourseId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CourseSession>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseSessionId })
                .HasPrincipalKey(session => new { session.OrganizationId, session.CourseSessionId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<CourseEnrollment>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseEnrollmentId })
                .HasPrincipalKey(enrollment => new { enrollment.OrganizationId, enrollment.CourseEnrollmentId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.OrganizationId, item.CourseSessionId, item.CourseEnrollmentId }).IsUnique();
        });

        builder.Entity<CoursePaymentRun>(entity =>
        {
            entity.HasKey(item => item.CoursePaymentRunId);
            entity.HasAlternateKey(item => new { item.OrganizationId, item.CoursePaymentRunId });
            entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<PaymentFile>().WithMany()
                .HasForeignKey(item => item.PaymentFileId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.Status, item.CreatedAt });
        });

        builder.Entity<CoursePaymentEvent>(entity =>
        {
            entity.HasKey(item => item.CoursePaymentEventId);
            entity.Property(item => item.Kind).HasMaxLength(20).IsRequired();
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.Amount).HasPrecision(28, 8);
            entity.Property(item => item.Reason).HasMaxLength(500);
            entity.HasOne<Organization>().WithMany()
                .HasForeignKey(item => item.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CourseEnrollment>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CourseEnrollmentId })
                .HasPrincipalKey(enrollment => new { enrollment.OrganizationId, enrollment.CourseEnrollmentId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CoursePaymentRun>().WithMany()
                .HasForeignKey(item => new { item.OrganizationId, item.CoursePaymentRunId })
                .HasPrincipalKey(run => new { run.OrganizationId, run.CoursePaymentRunId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.OrganizationId, item.CourseEnrollmentId, item.OccurredAt });
            entity.HasIndex(item => new { item.OrganizationId, item.CoursePaymentRunId });
        });
    }
}

