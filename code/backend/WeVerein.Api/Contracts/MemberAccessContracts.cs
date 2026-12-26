using System.ComponentModel.DataAnnotations;

namespace WeVerein.Api.Contracts;

/// <summary>Enthält den Status eines organisationsgebundenen Mitgliederzugangs.</summary>
public sealed record MemberAccessResponse(Guid MemberId, string Email, string Status);

/// <summary>Enthält das per E-Mail bestätigte Einladungstoken und das neue Passwort.</summary>
public sealed record AcceptMemberInvitationRequest([param: Required] string Token, [param: Required] string Password);

/// <summary>Enthält die Zugangsdaten eines persönlichen Mitgliederzugangs.</summary>
public sealed record MemberLoginRequest([param: Required, EmailAddress] string Email, [param: Required] string Password);

/// <summary>Zeigt ausschließlich den Namen eines Mitglieds, für das die angemeldete Person zahlt.</summary>
public sealed record MemberPayerDependentResponse(string Name);

/// <summary>Zeigt eigene Beitragszuordnungen, die direkte Zahlendenbeziehung und die Vereinskennung.</summary>
public sealed record MemberContributionOverviewResponse(
    string? PayerName,
    bool LegacyExternalPayer,
    IReadOnlyList<MemberPayerDependentResponse> Dependents,
    IReadOnlyList<MemberContributionResponse> Contributions,
    string TimeZone = "UTC",
    string? OrganizationName = null);

/// <summary>Beschreibt eine Beitragsgruppe und den Zeitraum ihrer Zuordnung.</summary>
public sealed record MemberContributionResponse(string Name, DateOnly ValidFrom, DateOnly? ValidUntil);

/// <summary>Beschreibt die Auswahl für Vorschau und Start einer Massen-Einladung über Einzelauswahl oder alle Gefilterten.</summary>
public sealed record MemberInvitationSelectionRequest(
    MemberListQuery? Filter,
    IReadOnlyList<Guid>? MemberIds,
    bool SelectAll = false,
    IReadOnlyList<Guid>? ExcludedMemberIds = null);

/// <summary>Beschreibt den bestätigten Start eines Massen-Einladungslaufs für eine Auswahl.</summary>
public sealed record MemberInvitationBatchCreateRequest(
    MemberListQuery? Filter,
    IReadOnlyList<Guid>? MemberIds,
    bool Confirmed,
    bool SelectAll = false,
    IReadOnlyList<Guid>? ExcludedMemberIds = null);

/// <summary>Enthält die ausdrückliche Bestätigung für den erneuten Versand fehlgeschlagener Einladungen.</summary>
public sealed record MemberInvitationBatchRetryRequest(bool Confirmed);

/// <summary>Nennt ein für eine Massen-Einladung vorgesehenes Mitglied mit E-Mail-Adresse.</summary>
public sealed record MemberInvitationRecipientResponse(Guid MemberId, string Name, string Email);

/// <summary>Nennt ein übersprungenes Mitglied einer Massen-Einladung samt Begründung.</summary>
public sealed record MemberInvitationSkippedResponse(Guid MemberId, string Name, string? Email, string Reason);

/// <summary>Enthält Empfänger, übersprungene Mitglieder und deren Anzahl für die Vorschau einer Massen-Einladung.</summary>
public sealed record MemberInvitationPreviewResponse(
    int EligibleCount,
    int SkippedCount,
    IReadOnlyList<MemberInvitationRecipientResponse> Recipients,
    IReadOnlyList<MemberInvitationSkippedResponse> Skipped);

/// <summary>Fasst die Anzahlen je Ergebnisstatus eines Massen-Einladungslaufs zusammen.</summary>
public sealed record MemberInvitationBatchCountsResponse(int TotalCount, int PendingCount, int SentCount, int FailedCount, int SkippedCount);

/// <summary>Beschreibt einen Massen-Einladungslauf mit Status, Zeitpunkten und Ergebniszählern.</summary>
public sealed record MemberInvitationBatchResponse(
    Guid MemberInvitationBatchId,
    string Status,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    Guid? RetryOfMemberInvitationBatchId,
    MemberInvitationBatchCountsResponse Counts);

/// <summary>Beschreibt das Ergebnis eines einzelnen Mitglieds in einem Massen-Einladungslauf.</summary>
public sealed record MemberInvitationBatchItemResponse(
    Guid MemberId,
    string Name,
    string? Email,
    string Status,
    string? Reason,
    string? ErrorMessage,
    DateTimeOffset? ProcessedAt);

/// <summary>Liefert einen Einladungslauf samt Ergebnis je Empfänger.</summary>
public sealed record MemberInvitationBatchDetailResponse(
    MemberInvitationBatchResponse Batch,
    IReadOnlyList<MemberInvitationBatchItemResponse> Items);
