namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt Umfang und Hinderungsgründe der BLSV-Bestandserhebung vor dem Download.</summary>
public sealed record BlsvExportPreviewResponse(
    int MemberCount,
    int RowCount,
    int SkippedCompanyCount,
    IReadOnlyList<string> GroupsWithoutCode,
    IReadOnlyList<BlsvExportIssueResponse> Issues);

/// <summary>Benennt ein Mitglied und die Angaben, die für seine Meldung fehlen.</summary>
public sealed record BlsvExportIssueResponse(
    Guid MemberId,
    long? MemberNumber,
    string Name,
    IReadOnlyList<string> MissingFields);
