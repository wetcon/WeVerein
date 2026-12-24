namespace WeVerein.Api.Contracts;

/// <summary>Fordert die Vorbereitung eines Beitragslaufs für ein Kalenderjahr und eine Gruppe an.</summary>
public sealed record CreateContributionRunRequest(
    Guid? GroupId,
    int? ContributionYear,
    string? GroupingMode,
    DateOnly? PlannedCollectionDate,
    int? PreNotificationLeadDays);

/// <summary>Ändert Gruppe, Zusammenfassung, Einzugsdatum oder Vorabfrist eines Beitragslaufs.</summary>
public sealed record UpdateContributionRunRequest(
    Guid? GroupId,
    string? GroupingMode,
    DateOnly? PlannedCollectionDate,
    int? PreNotificationLeadDays);

/// <summary>Zeigt eine auswählbare Abteilung oder den Hauptverein für einen Beitragslauf.</summary>
public sealed record ContributionRunGroupResponse(
    Guid GroupId,
    string Name,
    bool IsMainGroup,
    bool IsActive);

/// <summary>Bestätigt die Erzeugung der Lastschriftdatei ausdrücklich.</summary>
public sealed record ExportContributionRunRequest(
    bool Confirmed,
    bool ConfirmFailedPreNotifications);

/// <summary>Bestätigt den erfolgreichen Einzug eines erzeugten Beitragslaufs.</summary>
public sealed record ConfirmContributionRunCollectionRequest(bool Confirmed);

/// <summary>Erfasst eine Rückgabe oder einen fehlgeschlagenen Einzug einer einzelnen Forderung.</summary>
public sealed record ReturnContributionClaimRequest(string? Reason);

/// <summary>Zeigt eine Beitragsforderung samt Zahler, Herkunft und Status im Beitragslauf.</summary>
public sealed record ContributionRunClaimResponse(
    Guid ContributionClaimId,
    Guid? GroupId,
    Guid MemberId,
    string MemberName,
    Guid ContributionGroupId,
    string ContributionGroupName,
    int ContributionYear,
    Guid? PayerMemberId,
    Guid? ExternalPayerId,
    string PayerName,
    decimal Amount,
    string Currency,
    string Status,
    bool RequiresApproval,
    ContributionAgeTierResponse? AgeTier,
    bool IncludedInRun,
    string? SkipReason,
    string? FailureReason,
    string? Hint = null);

/// <summary>Zeigt eine einzelne Forderung innerhalb einer zusammengefassten oder einzelnen Lastschrift.</summary>
public sealed record ContributionRunTransactionClaimResponse(
    Guid ContributionClaimId,
    string MemberName,
    string ContributionGroupName,
    decimal Amount,
    string Currency);

/// <summary>Zeigt eine geplante SEPA-Lastschrift mit Zahler, Mandat und enthaltenen Forderungen.</summary>
public sealed record ContributionRunTransactionResponse(
    Guid? PayerMemberId,
    Guid? ExternalPayerId,
    string PayerName,
    string MandateReference,
    string MaskedIban,
    decimal Amount,
    string Currency,
    IReadOnlyList<ContributionRunTransactionClaimResponse> Claims);

/// <summary>Protokolliert den Versand der Vorabinformation an ein zahlendes Mitglied.</summary>
public sealed record ContributionRunPreNotificationResponse(
    Guid ContributionRunPreNotificationId,
    Guid? PayerMemberId,
    Guid? ExternalPayerId,
    string PayerName,
    string? RecipientEmail,
    string Status,
    DateTimeOffset OccurredAt,
    string? ErrorReason);

/// <summary>Beschreibt eine erzeugte SEPA-XML-Datei mit Summen und Status.</summary>
public sealed record PaymentFileResponse(
    Guid PaymentFileId,
    string PaymentType,
    Guid? ContributionRunId,
    int TransactionCount,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    string Status);

/// <summary>Liefert den vollständigen prüfbaren Beitragslauf mit Vorschau, Hinweisen und Datei.</summary>
public sealed record ContributionRunResponse(
    Guid ContributionRunId,
    Guid? GroupId,
    string GroupName,
    bool IsMainGroup,
    int ContributionYear,
    string GroupingMode,
    string Status,
    DateOnly? PlannedCollectionDate,
    int PreNotificationLeadDays,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    int IncludedClaimCount,
    int SkippedClaimCount,
    IReadOnlyList<ContributionRunClaimResponse> Claims,
    IReadOnlyList<ContributionRunTransactionResponse> Transactions,
    IReadOnlyList<ContributionRunPreNotificationResponse> PreNotifications,
    IReadOnlyList<string> ExportBlockers,
    PaymentFileResponse? PaymentFile,
    int HintClaimCount = 0);

/// <summary>Fasst einen Beitragslauf für die Übersichtsliste zusammen.</summary>
public sealed record ContributionRunSummaryResponse(
    Guid ContributionRunId,
    Guid? GroupId,
    string GroupName,
    bool IsMainGroup,
    int ContributionYear,
    string GroupingMode,
    string Status,
    DateOnly? PlannedCollectionDate,
    int PreNotificationLeadDays,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    int IncludedClaimCount,
    int SkippedClaimCount,
    bool HasPaymentFile,
    int HintClaimCount = 0);
