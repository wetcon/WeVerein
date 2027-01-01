namespace WeVerein.Api.Contracts;

public sealed record MemberListItem(
    Guid MemberId,
    string MemberType,
    string? FirstName,
    string? LastName,
    string? CompanyName,
    string? PrimaryEmail,
    DateOnly? EntryDate,
    DateOnly? ExitDate,
    string Status,
    long? MemberNumber,
    bool PaysForOthers,
    bool HasNoBankAccount = false);

public sealed record MemberListResponse(
    IReadOnlyList<MemberListItem> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed class MemberListQuery
{
    public string? Search { get; init; }
    public string[]? VisibleColumns { get; init; }
    public string[]? Status { get; init; }
    public string[]? MemberType { get; init; }
    public string? AccessStatus { get; init; }
    public Guid? GroupId { get; init; }
    public Guid[]? HonorIds { get; init; }
    public bool? HasNoBankAccount { get; init; }
    public DateOnly? EntryDateFrom { get; init; }
    public DateOnly? EntryDateTo { get; init; }
    public int? AnniversaryYear { get; init; }
    public string? AnniversaryBasis { get; init; }
    public string? SortField { get; init; }
    public string? SortDirection { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

/// <summary>Beschreibt die Auswahl in der Mitgliederliste, einschließlich Filtern und manuellen Ausschlüssen.</summary>
public sealed record MemberSelectionRequest(
    MemberListQuery Filter,
    IReadOnlyList<Guid>? MemberIds,
    bool SelectAll = false,
    IReadOnlyList<Guid>? ExcludedMemberIds = null);

/// <summary>Beschreibt einen Mitgliederexport über Einzelauswahl oder alle gefilterten Mitglieder mit optionalen Ausschlüssen.</summary>
public sealed record MemberExportRequest(
    MemberListQuery Filter,
    IReadOnlyList<Guid>? MemberIds,
    IReadOnlyList<string> Fields,
    bool SelectAll = false,
    IReadOnlyList<Guid>? ExcludedMemberIds = null);

/// <summary>Beschreibt den bestätigten vollständigen XML-Export über Einzelauswahl oder alle gefilterten Mitglieder.</summary>
public sealed record MemberXmlExportRequest(
    MemberListQuery Filter,
    IReadOnlyList<Guid>? MemberIds,
    bool Confirmed,
    bool SelectAll = false,
    IReadOnlyList<Guid>? ExcludedMemberIds = null);

public sealed record MemberTablePreferenceRequest(
    string[] VisibleColumns,
    string SortField,
    string SortDirection,
    int PageSize,
    string? FrozenColumn);

public sealed record MemberTablePreferenceResponse(
    IReadOnlyList<string> VisibleColumns,
    string SortField,
    string SortDirection,
    int PageSize,
    string? FrozenColumn);
