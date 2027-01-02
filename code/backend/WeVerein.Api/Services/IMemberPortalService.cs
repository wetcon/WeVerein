using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Stellt Selbstbedienungsfunktionen und Datenzugriffe des persönlichen Mitgliederbereichs bereit.</summary>
public interface IMemberPortalService
{
    /// <summary>Liefert das eigene freigegebene Profil und die zulässigen Bearbeitungsfelder.</summary>
    Task<MemberPortalProfileResponse> GetProfileAsync(Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Ändert ausschließlich freigegebene eigene Profilfelder des Mitglieds.</summary>
    Task<MemberPortalProfileResponse> UpdateProfileAsync(
        Guid memberAccountId, MemberPortalProfileUpdateRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert die persönlichen Portal-Einstellungen des Mitglieds.</summary>
    Task<PortalPreferenceResponse> GetPreferencesAsync(Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Speichert die Benachrichtigungseinstellungen des Mitglieds.</summary>
    Task<PortalPreferenceResponse> UpdateNotificationSettingsAsync(
        Guid memberAccountId, PortalPreferenceUpdateRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert die Portal-Einstellungen eines Mitglieds für die Administration.</summary>
    Task<PortalPreferenceResponse?> GetMemberPreferencesAsync(
        Guid organizationId, Guid memberId, CancellationToken cancellationToken);

    /// <summary>Ändert die freigegebenen Profilfelder und Benachrichtigungseinstellungen eines Mitglieds.</summary>
    Task<PortalPreferenceResponse?> UpdateMemberPreferencesAsync(
        Guid organizationId, Guid memberId, PortalPreferenceUpdateRequest request, CancellationToken cancellationToken);

    /// <summary>Listet die eigenen Anträge des angemeldeten Mitglieds.</summary>
    Task<IReadOnlyList<MemberRequestResponse>> ListOwnRequestsAsync(
        Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Legt einen neuen offenen Selbstbedienungsantrag des Mitglieds an.</summary>
    Task<MemberRequestResponse> CreateRequestAsync(
        Guid memberAccountId, CreateMemberRequestRequest request, CancellationToken cancellationToken);

    /// <summary>Legt einen Auslagenersatz-Antrag samt Pflichtbeschreibung, Betrag und Belegen atomar an.</summary>
    Task<MemberRequestResponse> CreateExpenseRequestAsync(
        Guid memberAccountId, CreateExpenseReimbursementRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert einen Beleg eines eigenen Antrags für das angemeldete Mitglied.</summary>
    Task<MemberRequestAttachmentContent?> GetOwnRequestAttachmentAsync(
        Guid memberAccountId, Guid requestId, Guid attachmentId, CancellationToken cancellationToken);

    /// <summary>Liefert einen Beleg eines Antrags der eigenen Organisation für die Administration.</summary>
    Task<MemberRequestAttachmentContent?> GetRequestAttachmentAsync(
        Guid organizationId, Guid requestId, Guid attachmentId, CancellationToken cancellationToken);

    /// <summary>Listet Anträge der Organisation optional nach Status und Mitglied gefiltert.</summary>
    Task<IReadOnlyList<MemberRequestResponse>> ListRequestsAsync(
        Guid organizationId, string? status, Guid? memberId, CancellationToken cancellationToken);

    /// <summary>Entscheidet über einen offenen Antrag und wendet genehmigte Datenänderungen an.</summary>
    Task<MemberRequestResponse?> DecideRequestAsync(
        Guid organizationId, Guid actorId, Guid requestId, MemberRequestDecisionRequest request,
        CancellationToken cancellationToken);

    /// <summary>Liefert ausschließlich eigene Bankverbindungen und Mandate des angemeldeten Mitglieds.</summary>
    Task<MemberPaymentDetailsResponse> GetPaymentDetailsAsync(
        Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Speichert die eigene Bankverbindung des zahlenden Mitglieds nach IBAN-Prüfung.</summary>
    Task<MemberBankAccountResponse> SaveBankAccountAsync(
        Guid memberAccountId, MemberBankAccountRequest request, CancellationToken cancellationToken);

    /// <summary>Erteilt ein Online-Mandat für eine eigene Bankverbindung mit Nachweis.</summary>
    Task<MemberMandateResponse> CreateMandateAsync(
        Guid memberAccountId, CreateMemberMandateRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert die eigenen Beitragsforderungen sowie SEPA-Abbuchungen und Stornierungen des Mitglieds.</summary>
    Task<MemberPaymentHistoryResponse> GetPaymentHistoryAsync(
        Guid memberAccountId, CancellationToken cancellationToken);
}
