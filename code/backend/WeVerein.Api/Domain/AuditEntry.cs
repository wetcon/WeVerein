using System.ComponentModel.DataAnnotations.Schema;

namespace WeVerein.Api.Domain;

public sealed class AuditEntry
{
    public Guid AuditEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid AdministratorId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public required string ChangeSummary { get; set; }

    [NotMapped]
    public Guid ActorId
    {
        get => AdministratorId;
        set => AdministratorId = value;
    }
}
