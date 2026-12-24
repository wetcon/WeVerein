namespace WeVerein.Api.Domain;

/// <summary>Beschreibt eine Abstimmung mit Zeitraum, Teilnehmerkreis und Ergebnisregeln.</summary>
public sealed class Poll
{
    public Guid PollId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public required string SelectionMode { get; set; }
    public required string Visibility { get; set; }
    public string TargetGroupIds { get; set; } = "[]";
    public DateTimeOffset OpensAt { get; set; }
    public DateTimeOffset ClosesAt { get; set; }
    public required string ResultVisibility { get; set; }
    public bool IsAnonymous { get; set; } = true;
    public required string Status { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Speichert eine Antwortoption einer Abstimmung mit Sortierreihenfolge.</summary>
public sealed class PollOption
{
    public Guid PollOptionId { get; set; }
    public Guid PollId { get; set; }
    public required string Text { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Speichert die Auswahl eines stimmberechtigten Mitglieds für eine Abstimmungsoption.</summary>
public sealed class PollVote
{
    public Guid PollVoteId { get; set; }
    public Guid PollId { get; set; }
    public Guid PollOptionId { get; set; }
    public Guid VoterMemberId { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
}

/// <summary>Beschreibt einen Direkt- oder Gruppenchatraum innerhalb einer Organisation.</summary>
public sealed class ChatRoom
{
    public Guid ChatRoomId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string RoomType { get; set; }
    public Guid? GroupId { get; set; }
    public required string PostingPolicy { get; set; }
    public string ReactionPolicy { get; set; } = "Disabled";
    public bool IsPublic { get; set; }
}

/// <summary>Ordnet ein Mitglied einem Chatraum mit seiner Rolle zu.</summary>
public sealed class ChatMembership
{
    public Guid OrganizationId { get; set; }
    public Guid ChatRoomId { get; set; }
    public Guid MemberId { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    public DateTimeOffset? LastReadAt { get; set; }
    public required string Role { get; set; }
}

/// <summary>Speichert eine unveränderliche Chatnachricht samt Meldungs- und Moderationsstatus.</summary>
public sealed class ChatMessage
{
    public Guid ChatMessageId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ChatRoomId { get; set; }
    public Guid SenderId { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public string AttachmentIds { get; set; } = "[]";
    public string ReportStatus { get; set; } = "None";
    public Guid? ReportedByMemberId { get; set; }
    public DateTimeOffset? ReportedAt { get; set; }
    public string? ReportReason { get; set; }
    public bool IsHidden { get; set; }
    public DateTimeOffset? HiddenAt { get; set; }
    public Guid? HiddenBy { get; set; }
}

/// <summary>Beschreibt ein Thema im Mitgliederforum mit Sichtbarkeit und Status.</summary>
public sealed class ForumThread
{
    public Guid ForumThreadId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string Visibility { get; set; }
    public string TargetGroupIds { get; set; } = "[]";
    public required string Status { get; set; }
}

/// <summary>Speichert einen unveränderlichen Beitrag eines Forumsthemas.</summary>
public sealed class ForumPost
{
    public Guid ForumPostId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ForumThreadId { get; set; }
    public Guid AuthorId { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
