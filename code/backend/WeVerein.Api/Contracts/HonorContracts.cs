namespace WeVerein.Api.Contracts;

/// <summary>Legt die pflegbaren Angaben einer Ehrung im Katalog fest.</summary>
public sealed class HonorRequest
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? FeeExemptionScope { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>Beschreibt eine Ehrung des organisationsgebundenen Katalogs.</summary>
public sealed record HonorResponse(
    Guid HonorId,
    string Name,
    string? Description,
    string FeeExemptionScope,
    bool IsActive);

/// <summary>Setzt die vollständige Liste der Ehrungen eines Mitglieds mit optionalem Verleihdatum.</summary>
public sealed class MemberHonorsRequest
{
    public IReadOnlyList<MemberHonorAssignmentRequest>? Honors { get; init; }
}

/// <summary>Bezeichnet eine zuzuordnende Ehrung samt optionalem Datum der Verleihung und internem Kommentar.</summary>
public sealed class MemberHonorAssignmentRequest
{
    public Guid HonorId { get; init; }
    public DateOnly? AwardedAt { get; init; }
    public string? Comment { get; init; }
}

/// <summary>Beschreibt eine einem Mitglied zugeordnete Ehrung zur Anzeige in Profil und Zuordnung.</summary>
public sealed record MemberHonorResponse(
    Guid HonorId,
    string Name,
    string? Description,
    string FeeExemptionScope,
    bool IsActive,
    DateOnly? AwardedAt,
    string? Comment);
