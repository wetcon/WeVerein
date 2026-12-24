namespace WeVerein.Api.Contracts;

/// <summary>Enthält die bestätigte Mitglieder-Auswahl und das gemeinsame Austrittsdatum.</summary>
public sealed record BulkMemberExitRequest(IReadOnlyList<Guid> MemberIds, DateOnly EndDate);

/// <summary>Beschreibt das Ergebnis der Austrittsaktion für ein einzelnes Mitglied.</summary>
public sealed record BulkMemberExitItem(Guid MemberId, bool Succeeded, string? Error);

/// <summary>Fasst erfolgreiche und fehlgeschlagene Austritte eines Sammellaufs zusammen.</summary>
public sealed record BulkMemberExitResponse(
    Guid BatchId,
    int TotalCount,
    int SuccessCount,
    int FailedCount,
    IReadOnlyList<BulkMemberExitItem> Items);

/// <summary>Enthält die bestätigte Mitgliederauswahl für den Papierkorb.</summary>
public sealed record BulkMemberDeleteRequest(IReadOnlyList<Guid> MemberIds, bool Confirmed);

/// <summary>Beschreibt das Ergebnis der Papierkorbaktion für ein einzelnes Mitglied.</summary>
public sealed record BulkMemberDeleteItem(Guid MemberId, bool Succeeded, string? Error);

/// <summary>Fasst erfolgreiche und fehlgeschlagene Papierkorbaktionen zusammen.</summary>
public sealed record BulkMemberDeleteResponse(
    Guid BatchId,
    int TotalCount,
    int SuccessCount,
    int FailedCount,
    IReadOnlyList<BulkMemberDeleteItem> Items);
