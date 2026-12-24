using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Beitragsgruppen, zeitliche Zuordnungen und direkte Zahler.</summary>
public interface IContributionService
{
    /// <summary>Liefert die Beitragsgruppen der Organisation.</summary>
    Task<IReadOnlyList<ContributionGroupResponse>> ListGroupsAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Legt eine validierte Beitragsgruppe an.</summary>
    Task<ContributionGroupResponse> CreateGroupAsync(Guid organizationId, Guid actorId, ContributionGroupRequest request, CancellationToken cancellationToken);
    /// <summary>Ändert eine vorhandene Beitragsgruppe.</summary>
    Task<ContributionGroupResponse?> UpdateGroupAsync(Guid organizationId, Guid actorId, Guid groupId, ContributionGroupRequest request, CancellationToken cancellationToken);
    /// <summary>Löscht eine Beitragsgruppe, wenn kein Mitglied auf sie verweist.</summary>
    Task<bool> DeleteGroupAsync(Guid organizationId, Guid actorId, Guid groupId, CancellationToken cancellationToken);
    /// <summary>Liefert Beitragszuordnungen eines Mitglieds einschließlich Historie.</summary>
    Task<IReadOnlyList<ContributionAssignmentResponse>?> ListAssignmentsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Ordnet einem Mitglied eine zusätzliche aktive Beitragsgruppe, bei Gruppenbeiträgen mit Gruppe oder Abteilung, zu.</summary>
    Task<ContributionAssignmentResponse?> AssignAsync(Guid organizationId, Guid actorId, Guid memberId, Guid groupId, Guid? assignmentGroupId, CancellationToken cancellationToken);
    /// <summary>Plant den Wechsel zweier Beitragsgruppen zum nächsten Jahresbeginn, bei Gruppenbeiträgen mit Gruppe oder Abteilung.</summary>
    Task<ContributionAssignmentResponse?> ChangeAsync(Guid organizationId, Guid actorId, Guid memberId, Guid fromGroupId, Guid toGroupId, Guid? assignmentGroupId, CancellationToken cancellationToken);
    /// <summary>Liefert die externen Zahler der Organisation.</summary>
    Task<IReadOnlyList<ExternalPayerResponse>> ListExternalPayersAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Legt einen externen Zahler ohne Bankdaten an.</summary>
    Task<ExternalPayerResponse> CreateExternalPayerAsync(Guid organizationId, Guid actorId, ExternalPayerRequest request, CancellationToken cancellationToken);
    /// <summary>Liefert die direkte Zahlendenzuordnung eines Mitglieds.</summary>
    Task<ContributionPayerResponse?> GetPayerAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);
    /// <summary>Ändert die direkte Zahlendenzuordnung ohne Zahlungsketten oder Zyklen.</summary>
    Task<ContributionPayerResponse?> SetPayerAsync(Guid organizationId, Guid actorId, Guid memberId, ContributionPayerRequest request, CancellationToken cancellationToken);
    /// <summary>Setzt oder ändert die Beitragsgruppe eines Mitglieds für eine Gruppe oder den Hauptverein.</summary>
    Task<GroupContributionResponse?> SetGroupContributionAsync(
        Guid organizationId,
        Guid actorId,
        Guid memberId,
        Guid groupId,
        Guid? contributionGroupId,
        CancellationToken cancellationToken);
}
