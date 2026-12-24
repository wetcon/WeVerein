namespace WeVerein.Api.Domain;

public sealed class OrganizationRole
{
    public Guid RoleId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string Permissions { get; set; }
    public bool IsSystemRole { get; set; }
}

public sealed class AdministratorRoleAssignment
{
    public Guid OrganizationId { get; set; }
    public Guid AdministratorId { get; set; }
    public Guid RoleId { get; set; }
}

public sealed class AdministratorInvitation
{
    public Guid AdministratorInvitationId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Email { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public Guid InvitedBy { get; set; }
    public required string TokenHash { get; set; }
    public required string RoleIds { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
}

/// <summary>Bündelt Mitglieder zu fachlichen Gruppen; genau eine Gruppe je Verein bildet als Hauptverein die Mitgliedschaft ab.</summary>
public sealed class Group
{
    public Guid GroupId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public Guid? ParentGroupId { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }

    /// <summary>Kennzeichnet die unveränderliche Gruppe „Hauptverein“, die ausschließlich aus der Mitgliedschaft folgt.</summary>
    public bool IsMainGroup { get; set; }

    /// <summary>Kennzeichnet die standardmäßig geltende Beitragsgruppe der Gruppe.</summary>
    public Guid? ContributionGroupId { get; set; }

    /// <summary>Legt fest, ob die Gruppe als Abteilung im Online-Aufnahmeformular zur Auswahl angeboten wird.</summary>
    public bool ShowInAdmissionForm { get; set; }

    /// <summary>Enthält das in verein360 hinterlegte Spartenkennzeichen für die BLSV-Bestandserhebung.</summary>
    public string? SportDivisionCode { get; set; }

    /// <summary>Kennzeichnet eine Abteilung, die für die BLSV-Bestandserhebung gemeldet wird.</summary>
    public bool IsClubAssociationRelevant { get; set; } = true;
}

/// <summary>Ordnet eine Person einer Gruppe zu und begrenzt importierte Zugehörigkeiten zeitlich.</summary>
public sealed class GroupAssignment
{
    public Guid GroupAssignmentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid GroupId { get; set; }
    public Guid? MemberId { get; set; }
    public Guid? AdministratorId { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidUntil { get; set; }
}

public sealed class CustomFieldDefinition
{
    public Guid CustomFieldId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string EntityType { get; set; }
    public required string Label { get; set; }
    public required string FieldType { get; set; }
    public bool IsRequired { get; set; }
    public bool IsVisibleInPortal { get; set; }
    public int SortOrder { get; set; }
    public bool IsDeleted { get; set; }
}

public sealed class CustomFieldValue
{
    public Guid CustomFieldValueId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CustomFieldId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string Value { get; set; }
}

public sealed class DashboardPreference
{
    public Guid OrganizationId { get; set; }
    public Guid AdministratorId { get; set; }
    public required string Widgets { get; set; }
}

public sealed class LoginEntry
{
    public Guid LoginEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid AdministratorId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public required string Result { get; set; }
    public string? IpAddress { get; set; }
    public string? Device { get; set; }
}

public sealed class NotificationLog
{
    public Guid NotificationLogId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid RecipientId { get; set; }
    public required string Channel { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
}

public sealed class RecycleBinEntry
{
    public Guid RecycleBinEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string EntityData { get; set; }
    public Guid DeletedBy { get; set; }
    public DateTimeOffset DeletedAt { get; set; }
    public bool IsPermanentlyDeleted { get; set; }
}

/// <summary>Beschreibt eine Vereinsaufgabe mit Fälligkeit, Zuständigkeiten und optionaler Gruppenbeschränkung.</summary>
public sealed class OrganizationTask
{
    public Guid TaskId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public DateOnly? DueAt { get; set; }
    public required string Status { get; set; }
    public Guid CreatedBy { get; set; }
    public string AssigneeIds { get; set; } = "[]";
    public Guid? GroupId { get; set; }
}

public sealed class DataQualityIssue
{
    public Guid DataQualityIssueId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string Code { get; set; }
    public required string Description { get; set; }
    public bool IsResolved { get; set; }
    public DateTimeOffset DetectedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}
