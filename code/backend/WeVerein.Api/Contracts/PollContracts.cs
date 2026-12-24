namespace WeVerein.Api.Contracts;

/// <summary>Enthält Felder zum Anlegen oder vollständigen Ändern einer Abstimmung.</summary>
public sealed class PollRequest
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? SelectionMode { get; init; }
    public string? Visibility { get; init; }
    public IReadOnlyList<Guid>? TargetGroupIds { get; init; }
    public DateTimeOffset? OpensAt { get; init; }
    public DateTimeOffset? ClosesAt { get; init; }
    public string? ResultVisibility { get; init; }
    public bool? IsAnonymous { get; init; }
    public IReadOnlyList<string?>? Options { get; init; }
}

/// <summary>Enthält die gewählten Optionen einer Stimmabgabe.</summary>
public sealed class PollVoteRequest
{
    public IReadOnlyList<Guid>? OptionIds { get; init; }
}

/// <summary>Beschreibt eine Option mit Text und Sortierung.</summary>
public sealed record PollOptionResponse(Guid PollOptionId, string Text, int SortOrder);

/// <summary>Beschreibt ein Ergebnis je Option.</summary>
public sealed record PollResultResponse(Guid PollOptionId, string Text, int Votes, decimal Percent);

/// <summary>Beschreibt die Auswahl eines namentlich sichtbaren Wählers für Administrierende.</summary>
public sealed record PollVoterResponse(Guid MemberId, string MemberName, IReadOnlyList<Guid> OptionIds);

/// <summary>Enthält die administrative Sicht auf eine Abstimmung samt Ergebnis.</summary>
public sealed record PollResponse(
    Guid PollId,
    string Title,
    string? Description,
    string SelectionMode,
    string Visibility,
    IReadOnlyList<Guid> TargetGroupIds,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    string ResultVisibility,
    bool IsAnonymous,
    string Status,
    IReadOnlyList<PollOptionResponse> Options,
    IReadOnlyList<PollResultResponse> Results,
    int TotalVotes,
    IReadOnlyList<PollVoterResponse> Voters);

/// <summary>Enthält die administrative Liste der Abstimmungen mit Organisationszeitzone.</summary>
public sealed record PollListResponse(IReadOnlyList<PollResponse> Items, string TimeZone);

/// <summary>Enthält die Mitgliedersicht auf eine Abstimmung mit eigener Auswahl und sichtbaren Ergebnissen.</summary>
public sealed record MemberPollResponse(
    Guid PollId,
    string Title,
    string? Description,
    string SelectionMode,
    string Status,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    bool IsAnonymous,
    IReadOnlyList<PollOptionResponse> Options,
    IReadOnlyList<Guid> MyOptionIds,
    bool HasVoted,
    IReadOnlyList<PollResultResponse>? Results,
    int TotalVotes);
