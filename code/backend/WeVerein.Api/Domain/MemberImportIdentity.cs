namespace WeVerein.Api.Domain;

/// <summary>Erkennt eine unverändert wiederholte allgemeine Mitgliederimportzeile je Organisation.</summary>
public sealed class MemberImportIdentity
{
    public Guid OrganizationId { get; set; }
    public required string RowHash { get; set; }
    public Guid MemberId { get; set; }
}
