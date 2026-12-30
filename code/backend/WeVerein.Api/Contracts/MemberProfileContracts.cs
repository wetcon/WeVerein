using System.Text.Json;

namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt ein zu erstellendes oder teilweise zu änderndes Mitgliederprofil.</summary>
public sealed class MemberProfileRequest
{
    public string? MemberType { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CompanyName { get; init; }
    public DateOnly? BirthDate { get; init; }

    /// <summary>Setzt das Geschlecht auf m, w oder d; ein leerer Text entfernt die Angabe, null lässt sie unverändert.</summary>
    public string? Gender { get; init; }

    public MemberAddressRequest? Address { get; init; }
    public string? PrimaryEmail { get; init; }
    public string? Phone { get; init; }
    public string? Mobile { get; init; }
    public DateOnly? EntryDate { get; init; }
    public DateOnly? ExitDate { get; init; }
    public string? Status { get; init; }
    public IReadOnlyList<MembershipRequest>? Memberships { get; init; }
    public IReadOnlyDictionary<Guid, string?>? CustomFieldValues { get; init; }
    public bool? HasNoBankAccount { get; init; }
    public string? EmailConsentStatus { get; init; }
    public bool? AutomatedEmailsEnabled { get; init; }
    public bool ResolveOldNumberConflict { get; init; }
}

/// <summary>Beschreibt die verfügbaren Mitgliedstyp-Optionen der Organisation.</summary>
public sealed record MemberOptionsResponse(bool AllowOrganizationMembers);

/// <summary>Beschreibt die Pflichtbestandteile einer Mitgliederadresse.</summary>
public sealed class MemberAddressRequest
{
    public string? Street { get; init; }
    public string? City { get; init; }
    public string? PostalCode { get; init; }
}

/// <summary>Beschreibt einen Mitgliedschaftszeitraum in einer Profilanfrage.</summary>
public sealed record MembershipRequest(
    DateOnly? StartDate,
    DateOnly? EndDate,
    string Status,
    IReadOnlyList<Guid>? GroupIds,
    Guid? FeePlanId);

/// <summary>Enthält Stammdaten und die vollständige Mitgliedschaftshistorie eines Profils.</summary>
public sealed record MemberProfileResponse(
    Guid MemberId,
    string MemberType,
    string? FirstName,
    string? LastName,
    string? CompanyName,
    DateOnly? BirthDate,
    MemberAddressResponse? Address,
    string? PrimaryEmail,
    DateOnly? EntryDate,
    DateOnly? ExitDate,
    string Status,
    IReadOnlyList<MembershipResponse> Memberships,
    IReadOnlyList<Guid> GroupIds,
    IReadOnlyDictionary<Guid, string?> CustomFieldValues,
    string? Phone,
    string? Mobile,
    IReadOnlyList<MemberHonorResponse> Honors,
    long? MemberNumber,
    Guid? OldMemberNumberFieldId,
    bool OldMemberNumberConflict,
    bool PaysForOthers,
    IReadOnlyList<MemberPaidForResponse> PaidForMembers,
    Guid? PayerMemberId,
    string? PayerMemberName,
    Guid? ExternalPayerId,
    string? ExternalPayerName,
    MainMembershipResponse? MainMembership)
{
    /// <summary>Enthält alle weiteren Gruppen des Mitglieds mit ihren Gültigkeitszeiträumen.</summary>
    public IReadOnlyList<MemberGroupResponse> Groups { get; init; } = [];

    /// <summary>Enthält die Beitragsforderungen sowie ausgeführte SEPA-Abbuchungen und Stornierungen.</summary>
    public MemberPaymentHistoryResponse PaymentHistory { get; init; } = new([], []);

    /// <summary>Enthält das Geschlecht einer Person als m, w oder d.</summary>
    public string? Gender { get; init; }

    /// <summary>Kennzeichnet ein Mitglied ohne Bankverbindung, für das kein Lastschrifteinzug erfolgen darf.</summary>
    public bool HasNoBankAccount { get; init; }

    /// <summary>Steuert die Einwilligung in freiwillige E-Mail-Kommunikation.</summary>
    public string EmailConsentStatus { get; init; } = "Unknown";

    /// <summary>Legt fest, ob das Mitglied automatisierte Anlassnachrichten erhalten möchte.</summary>
    public bool AutomatedEmailsEnabled { get; init; }
}

/// <summary>Fasst Beitragsforderungen und SEPA-Zahlungsereignisse eines Mitglieds zusammen.</summary>
public sealed record MemberPaymentHistoryResponse(
    IReadOnlyList<MemberContributionClaimResponse> Claims,
    IReadOnlyList<MemberContributionPaymentResponse> Payments);

/// <summary>Beschreibt eine Beitragsforderung eines Mitglieds mit aktuellem Status.</summary>
public sealed record MemberContributionClaimResponse(
    Guid ContributionClaimId,
    Guid? GroupId,
    string? GroupName,
    int ContributionYear,
    string ContributionGroupName,
    decimal Amount,
    string Currency,
    string Status,
    DateTimeOffset? PaidAt,
    DateTimeOffset? ReturnedAt,
    string? FailureReason);

/// <summary>Beschreibt eine ausgeführte SEPA-Abbuchung oder Stornierung aus Beiträgen oder Kursen.</summary>
public sealed record MemberContributionPaymentResponse(
    Guid ContributionClaimEventId,
    Guid ContributionClaimId,
    string Kind,
    string? GroupName,
    int ContributionYear,
    string ContributionGroupName,
    decimal Amount,
    string Currency,
    DateTimeOffset OccurredAt,
    string? Reason,
    string Source = "Contribution");

/// <summary>Beschreibt eine Gruppe, der ein Mitglied zugeordnet ist, einschließlich Beitragsgruppe.</summary>
public sealed record MemberGroupResponse(
    Guid GroupId,
    string Name,
    DateOnly? ValidFrom,
    DateOnly? ValidUntil,
    Guid? GroupAssignmentId = null,
    Guid? ContributionGroupId = null,
    string? ContributionGroupName = null);

/// <summary>Beschreibt die aus der Mitgliedschaft abgeleitete Zugehörigkeit zum Hauptverein einschließlich Beitragsgruppe.</summary>
public sealed record MainMembershipResponse(
    DateOnly? ValidFrom,
    DateOnly? ValidUntil,
    Guid? GroupId = null,
    Guid? GroupAssignmentId = null,
    Guid? ContributionGroupId = null,
    string? ContributionGroupName = null);

/// <summary>Benennt ein Mitglied, für das das angezeigte Mitglied die Zahlung übernimmt.</summary>
public sealed record MemberPaidForResponse(Guid MemberId, string Name);

/// <summary>Enthält die getrennten Adressbestandteile eines gespeicherten Profils.</summary>
public sealed record MemberAddressResponse(string? Street, string? City, string? PostalCode);

/// <summary>Beschreibt einen gespeicherten Mitgliedschaftszeitraum.</summary>
public sealed record MembershipResponse(
    Guid MembershipId,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    IReadOnlyList<Guid> GroupIds,
    Guid? FeePlanId);
