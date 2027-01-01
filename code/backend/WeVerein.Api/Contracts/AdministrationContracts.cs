using System.Text.Json;

namespace WeVerein.Api.Contracts;

public sealed record OrganizationResponse(
    Guid OrganizationId,
    string Name,
    string? Abbreviation,
    string? LegalName,
    string? Address,
    string? ContactEmail,
    string TimeZone,
    string Language,
    JsonElement Settings);

public sealed class OrganizationUpdateRequest
{
    public string? Name { get; init; }
    public string? Abbreviation { get; init; }
    public string? LegalName { get; init; }
    public string? Address { get; init; }
    public string? ContactEmail { get; init; }
    public string? TimeZone { get; init; }
    public string? Language { get; init; }
    public JsonElement? Settings { get; init; }
}

/// <summary>Enthält Kontodaten, Zuordnungen und das direkte Rollenverwaltungsrecht.</summary>
public sealed record AdministratorResponse(
    Guid AdministratorId,
    string Email,
    string? FirstName,
    string? LastName,
    string Status,
    DateTimeOffset? LastLoginAt,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<Guid> GroupIds,
    bool HasDirectRoleManagementPermission);

public sealed class AdministratorInvitationRequest
{
    public string? Email { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public IReadOnlyList<Guid>? RoleIds { get; init; }
}

public sealed record AdministratorInvitationResponse(
    Guid AdministratorInvitationId,
    string Email,
    DateTimeOffset ExpiresAt,
    string InvitationToken,
    bool EmailSent = false);
/// <summary>Beschreibt eine offene Einladung und die ihr zugewiesenen Rollen.</summary>
public sealed record AdministratorInvitationListItem(
    Guid AdministratorInvitationId, string Email, DateTimeOffset ExpiresAt, IReadOnlyList<Guid> RoleIds);

/// <summary>Beschreibt die zu ändernden Kontodaten und direkten Rollenrechte.</summary>
public sealed class AdministratorUpdateRequest
{
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Status { get; init; }
    public IReadOnlyList<Guid>? RoleIds { get; init; }
    public bool? HasDirectRoleManagementPermission { get; init; }
}

public sealed class AdministratorInvitationAcceptanceRequest
{
    public string? Token { get; init; }
    public string? Password { get; init; }
}

/// <summary>Beschreibt eine Rolle und gegebenenfalls die bestätigte Vorschau ihrer Änderung.</summary>
public sealed record RoleRequest(string Name, IReadOnlyList<string> Permissions, string? PreviewToken = null);
public sealed record RoleResponse(Guid RoleId, string Name, IReadOnlyList<string> Permissions, bool IsSystemRole);
public sealed record AdministratorRoleAssignmentRequest(IReadOnlyList<Guid> RoleIds);

/// <summary>Enthält die angezeigten Auswirkungen einer Rollenänderung und deren Prüfwert.</summary>
public sealed record RoleChangePreview(
    string PreviewToken,
    IReadOnlyList<string> AddedPermissions,
    IReadOnlyList<string> RemovedPermissions,
    IReadOnlyList<RoleAffectedAccount> Accounts,
    IReadOnlyList<RoleAffectedInvitation> Invitations);

/// <summary>Bezeichnet ein von einer Rollenänderung betroffenes Konto.</summary>
public sealed record RoleAffectedAccount(Guid AdministratorId, string Email);

/// <summary>Bezeichnet eine von einer Rollenänderung betroffene offene Einladung.</summary>
public sealed record RoleAffectedInvitation(Guid AdministratorInvitationId, string Email, DateTimeOffset ExpiresAt);

/// <summary>Bestätigt das endgültige Löschen einer Rolle.</summary>
public sealed record DeleteRoleRequest(bool Confirmed);

public sealed class GroupRequest
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public Guid? ParentGroupId { get; init; }
    public bool ClearParentGroup { get; init; }
    public bool? IsActive { get; init; }
    public Guid? ContributionGroupId { get; init; }
    public bool ClearContributionGroup { get; init; }
    public IReadOnlyList<Guid>? ContributionGroupIds { get; init; }
    public bool? ShowInAdmissionForm { get; init; }

    /// <summary>Setzt das BLSV-Spartenkennzeichen; ein leerer Text entfernt es, null lässt es unverändert.</summary>
    public string? SportDivisionCode { get; init; }

    /// <summary>Legt fest, ob die Abteilung für die BLSV-Bestandserhebung gemeldet wird.</summary>
    public bool? IsClubAssociationRelevant { get; init; }
}

public sealed record GroupResponse(
    Guid GroupId,
    string Name,
    string? Description,
    Guid? ParentGroupId,
    bool IsActive,
    bool IsMainGroup = false,
    Guid? ContributionGroupId = null,
    string? ContributionGroupName = null,
    IReadOnlyList<Guid>? ContributionGroupIds = null,
    IReadOnlyList<string>? ContributionGroupNames = null,
    bool ShowInAdmissionForm = false,
    string? SportDivisionCode = null,
    string? SuggestedSportDivisionCode = null,
    bool IsClubAssociationRelevant = true);

public sealed record GroupAssignmentRequest(
    string PersonType,
    Guid PersonId,
    DateOnly? ValidFrom = null,
    DateOnly? ValidUntil = null,
    Guid? ContributionGroupId = null);
/// <summary>Beendet eine Gruppenzuordnung regulär zum angegebenen Datum.</summary>
public sealed record GroupAssignmentEndRequest(DateOnly? ValidUntil);

/// <summary>Beschreibt eine Gruppenzuordnung einschließlich ihres optionalen Gültigkeitszeitraums.</summary>
public sealed record GroupAssignmentResponse(Guid GroupAssignmentId, Guid GroupId, string PersonType, Guid PersonId, DateOnly? ValidFrom = null, DateOnly? ValidUntil = null, string? PersonName = null, string? PersonDetail = null);

/// <summary>Beschreibt eine Gruppe mit der Anzahl aktuell gültiger Mitgliedszuordnungen für die Hauptnavigation.</summary>
public sealed record MemberGroupSummaryResponse(
    Guid GroupId,
    string Name,
    string? Description,
    Guid? ParentGroupId,
    bool IsActive,
    bool IsMainGroup,
    int MemberCount,
    Guid? ContributionGroupId = null,
    string? ContributionGroupName = null,
    IReadOnlyList<Guid>? ContributionGroupIds = null,
    IReadOnlyList<string>? ContributionGroupNames = null);

/// <summary>Beschreibt ein Mitglied in der Mitgliederliste einer Gruppe einschließlich Gültigkeitszeitraum und Beitragsgruppe.</summary>
public sealed record GroupMemberResponse(
    Guid GroupAssignmentId,
    Guid MemberId,
    string PersonName,
    long? MemberNumber,
    DateOnly? ValidFrom,
    DateOnly? ValidUntil,
    bool IsCurrent,
    Guid? ContributionGroupId = null,
    string? ContributionGroupName = null);

/// <summary>Ordnet ein Mitglied über die Hauptnavigation einer Gruppe mit Beitragsgruppe zu.</summary>
public sealed record GroupMemberAssignmentRequest(
    Guid MemberId,
    DateOnly? ValidFrom = null,
    DateOnly? ValidUntil = null,
    Guid? ContributionGroupId = null);

/// <summary>Ändert die Beitragsgruppe eines Mitglieds für eine Gruppe.</summary>
public sealed record GroupContributionRequest(Guid? ContributionGroupId);

/// <summary>Gibt die aktuell gewählte Beitragsgruppe eines Mitglieds für eine Gruppe zurück.</summary>
public sealed record GroupContributionResponse(Guid MemberId, Guid GroupId, Guid? ContributionGroupId, string? ContributionGroupName);

public sealed class CustomFieldRequest
{
    public string? EntityType { get; init; }
    public string? Label { get; init; }
    public string? FieldType { get; init; }
    public bool IsRequired { get; init; }
    public bool IsVisibleInPortal { get; init; }
    public int SortOrder { get; init; }
}

public sealed record CustomFieldResponse(
    Guid CustomFieldId,
    string EntityType,
    string Label,
    string FieldType,
    bool IsRequired,
    bool IsVisibleInPortal,
    int SortOrder);

public sealed record DashboardPreferenceRequest(IReadOnlyList<string> Widgets);
/// <summary>Überträgt ausschließlich freigegebene Auswertungen mit ihrem tatsächlichen Datenstand.</summary>
public sealed class DashboardResponse(IReadOnlyList<string> widgets, DateTimeOffset asOf)
{
    public DateTimeOffset AsOf { get; } = asOf;
    public string TimeZone { get; internal set; } = "UTC";
    public IReadOnlyList<string> Widgets { get; internal set; } = widgets;
    public IReadOnlyList<string> Defaults { get; internal set; } = [];
    public List<string> Available { get; } = [];
    public List<string> Errors { get; } = [];
    public bool IsStale => Errors.Count > 0;
    public int? ActiveMembers { get; internal set; }
    public int? FormerMembers { get; internal set; }
    public int? UpcomingEvents { get; internal set; }
    public int? OverdueTasks { get; internal set; }
    public int? Entries { get; internal set; }
    public int? Exits { get; internal set; }
    public int? Invitations { get; internal set; }
    public int? Issues { get; internal set; }
    public int? OpenAdmissionRequests { get; internal set; }
    public DashboardMemberRequestItem[]? OpenMemberRequests { get; internal set; }
    public DashboardValue[]? History { get; internal set; }
    public DashboardValue[]? Groups { get; internal set; }
    public DashboardValue[]? Contributions { get; internal set; }
    public DashboardChange[]? Changes { get; internal set; }
    public DashboardTaskItem[]? OverdueTaskList { get; internal set; }
    public DashboardEventItem[]? UpcomingEventList { get; internal set; }

    /// <summary>Isoliert fehlgeschlagene Datenquellen; Anforderungsabbrüche werden weitergereicht.</summary>
    internal async Task LoadAsync(string[] keys, Func<Task> load)
    {
        Available.AddRange(keys);
        try { await load(); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            System.Diagnostics.Trace.TraceError("Dashboard {0}: {1}", keys[0], error.GetType().Name);
            Errors.AddRange(keys);
        }
    }
}

/// <summary>Ein fehlender Messwert kennzeichnet eine Lücke in der Historie.</summary>
public sealed record DashboardValue(string Name, int? Value);

/// <summary>Beschreibt einen Vorgang ohne die geänderten Daten.</summary>
public sealed record DashboardChange(DateTimeOffset Time, string Label);

/// <summary>Benennt eine überfällige Aufgabe für die direkte Navigation vom Dashboard.</summary>
public sealed record DashboardTaskItem(Guid TaskId, string Title, DateOnly? DueAt);

/// <summary>Benennt einen anstehenden Termin für die direkte Navigation vom Dashboard.</summary>
public sealed record DashboardEventItem(Guid EventId, string Title, DateTimeOffset StartsAt, string? LocationName);

/// <summary>Verweist auf einen offenen Mitgliedsantrag ohne Antragsinhalt.</summary>
public sealed record DashboardMemberRequestItem(Guid MemberRequestId, Guid MemberId, string MemberName, string RequestType, DateTimeOffset SubmittedAt);

public sealed class AuditLogQuery
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public string? Result { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

public sealed record LoginEntryResponse(
    Guid LoginEntryId,
    Guid AdministratorId,
    string Email,
    DateTimeOffset OccurredAt,
    string Result,
    string? IpAddress,
    string? Device);

public sealed record LoginEntryListResponse(
    IReadOnlyList<LoginEntryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

/// <summary>Beschreibt einen Anmeldeversuch im Mitgliederbereich für das Anmeldeprotokoll.</summary>
public sealed record MemberLoginEntryResponse(
    Guid LoginEntryId,
    Guid MemberId,
    string Email,
    DateTimeOffset OccurredAt,
    string Result,
    string? IpAddress,
    string? Device);

/// <summary>Enthält eine Seite der Anmeldeversuche im Mitgliederbereich.</summary>
public sealed record MemberLoginEntryListResponse(
    IReadOnlyList<MemberLoginEntryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed class NotificationLogQuery
{
    public string? Channel { get; init; }
    public string? Status { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

public sealed record NotificationLogResponse(
    Guid NotificationLogId,
    Guid RecipientId,
    string Channel,
    string Status,
    DateTimeOffset CreatedAt,
    string? RelatedEntityType,
    Guid? RelatedEntityId);
public sealed record NotificationLogRequest(
    Guid RecipientId,
    string Channel,
    string Status,
    string? RelatedEntityType,
    Guid? RelatedEntityId);

public sealed record NotificationLogListResponse(
    IReadOnlyList<NotificationLogResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record RecycleBinEntryResponse(
    Guid RecycleBinEntryId,
    string EntityType,
    Guid EntityId,
    DateTimeOffset DeletedAt,
    Guid DeletedBy);

/// <summary>Beschreibt einen wiederhergestellten Datensatz und ausgelassene Verknüpfungen.</summary>
public sealed record RestoreResult(Guid EntityId, string EntityType, IReadOnlyList<string> Warnings);
public sealed record PermanentDeleteRequest(bool Confirmed);

/// <summary>Beschreibt einen Datenqualitätsbefund und den zugänglichen Mitgliedsdatensatz.</summary>
public sealed record DataQualityFinding(
    Guid FindingId,
    string EntityType,
    Guid EntityId,
    string Code,
    string Description,
    bool IsResolved,
    string? CurrentEmail,
    string? MemberName,
    bool EntityAvailable);

public sealed class MergeMembersRequest
{
    public Guid? SourceMemberId { get; init; }
    public Guid? TargetMemberId { get; init; }
    public bool Confirmed { get; init; }
}

/// <summary>Bestätigt die Änderung einer weiterhin doppelt verwendeten E-Mail-Adresse.</summary>
public sealed record CorrectDuplicateEmailRequest(Guid MemberId, string ExpectedEmail, string NewEmail, bool Confirmed);
