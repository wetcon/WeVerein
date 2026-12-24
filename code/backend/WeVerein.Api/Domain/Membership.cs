namespace WeVerein.Api.Domain;

public sealed class Membership
{
    public Guid MembershipId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public required string Status { get; set; }
    public required string GroupIds { get; set; }
    public Guid? FeePlanId { get; set; }
}
