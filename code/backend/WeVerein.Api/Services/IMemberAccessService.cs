using WeVerein.Api.Contracts;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet verifizierte Mitgliederzugänge und deren datensparsame Zahleransicht.</summary>
public interface IMemberAccessService
{
    /// <summary>Lädt Zugangsstatus und Mitgliedsbindung des eigenen Vereins.</summary>
    Task<MemberAccessResponse?> GetAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Filtert Zugänge des eigenen Vereins nach ihrem Anmeldestatus.</summary>
    Task<IReadOnlyList<MemberAccessResponse>> ListAsync(Guid organizationId, string? status, CancellationToken cancellationToken);
    /// <summary>Versendet eine neue Einladung an die hinterlegte Mitgliederadresse.</summary>
    Task<bool> InviteAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Versendet einen neuen Einladungslink und sperrt dabei den bisherigen Zugang samt Sitzungen.</summary>
    Task<bool> ResendInvitationAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Sperrt einen Zugang und widerruft vorhandene Sitzungen.</summary>
    Task<bool> BlockAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Hebt eine Sperre auf, ohne eine nicht verifizierte Einladung zu aktivieren.</summary>
    Task<bool> UnblockAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Aktiviert nach Einlösung des E-Mail-Tokens den Zugang mit einem Passwort.</summary>
    Task<bool> AcceptAsync(AcceptMemberInvitationRequest request, CancellationToken cancellationToken);
    /// <summary>Prüft Zugangsdaten, begrenzt Fehlversuche und protokolliert die Anmeldung bekannter Konten.</summary>
    Task<MemberAccount?> AuthenticateAsync(MemberLoginRequest request, CancellationToken cancellationToken,
        string? ipAddress = null, string? device = null);
    /// <summary>Liefert nur Namen der dem aktiven zahlenden Mitglied zugeordneten Personen.</summary>
    Task<IReadOnlyList<MemberPayerDependentResponse>> DependentsAsync(Guid accountId, CancellationToken cancellationToken);
    /// <summary>Liefert die eigenen Zahlendenbeziehungen und Beitragsgruppen.</summary>
    Task<MemberContributionOverviewResponse> ContributionOverviewAsync(Guid accountId, CancellationToken cancellationToken);
}
