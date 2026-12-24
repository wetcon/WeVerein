namespace WeVerein.Api.Domain;

public sealed class MemberTablePreference
{
    public Guid OrganizationId { get; set; }
    public Guid AdministratorId { get; set; }
    public required string VisibleColumns { get; set; }
    public required string SortField { get; set; }
    public required string SortDirection { get; set; }
    public int PageSize { get; set; }
    public string? FrozenColumn { get; set; }
}
