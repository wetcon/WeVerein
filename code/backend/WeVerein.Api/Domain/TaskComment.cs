namespace WeVerein.Api.Domain;

/// <summary>Dokumentiert einen Kommentar zu einer Aufgabe mit verfassendem Konto und Zeitpunkt.</summary>
public sealed class TaskComment
{
    public Guid TaskCommentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid TaskId { get; set; }
    public Guid AuthorId { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
