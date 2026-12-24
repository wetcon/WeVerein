namespace WeVerein.Api.Contracts;

/// <summary>Fields used to create or replace a contact.</summary>
public sealed record ContactRequest
{
    public string? ContactType { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CompanyName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Address { get; init; }
    public string? Notes { get; init; }
    public Guid? MemberId { get; init; }
    public string? EmailConsentStatus { get; init; }
}

/// <summary>Fields used to partially update a contact.</summary>
public sealed record PartialContactRequest
{
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CompanyName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Address { get; init; }
    public string? Notes { get; init; }
    public Guid? MemberId { get; init; }
    public string? EmailConsentStatus { get; init; }
}

/// <summary>A contact belonging to the current organization.</summary>
public sealed record ContactResponse(
    Guid ContactId, string ContactType, string? FirstName, string? LastName,
    string? CompanyName, string? Email, string? Phone, string? Address,
    string? Notes, Guid? MemberId, string EmailConsentStatus = "Unknown");

/// <summary>Contact filters and page selection.</summary>
public sealed record ContactQuery
{
    public string? Name { get; init; }
    public string? ContactType { get; init; }
    public string? Email { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

/// <summary>A page of filtered contacts.</summary>
public sealed record ContactListResponse(
    IReadOnlyList<ContactResponse> Items, int TotalCount, int Page, int PageSize);
