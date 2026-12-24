namespace WeVerein.Api.Contracts;

/// <summary>Enthält Felder zum Anlegen oder Ändern eines Gruppenchats.</summary>
public sealed class ChatRoomRequest
{
    public string? Name { get; init; }
    public string? RoomType { get; init; }
    public Guid? GroupId { get; init; }
    public bool? IsPublic { get; init; }
    public string? PostingPolicy { get; init; }
}

/// <summary>Legt ein Mitglied in einem Chatraum an.</summary>
public sealed class ChatMembershipRequest
{
    public Guid? MemberId { get; init; }
    public string? Role { get; init; }
}

/// <summary>Enthält Text und optionale reservierte Anhänge einer Chatnachricht.</summary>
public sealed class ChatMessageRequest
{
    public string? Body { get; init; }
    public IReadOnlyList<Guid>? AttachmentIds { get; init; }
}

/// <summary>Enthält einen optionalen Meldegrund.</summary>
public sealed class ChatReportRequest
{
    public string? Reason { get; init; }
}

/// <summary>Enthält Moderationsänderungen an einer Chatnachricht.</summary>
public sealed class ChatModerationRequest
{
    public string? ReportStatus { get; init; }
    public bool? IsHidden { get; init; }
}

/// <summary>Beschreibt eine Mitgliedschaft in einem Chatraum.</summary>
public sealed record ChatMembershipResponse(Guid MemberId, string MemberName, string Role, DateTimeOffset JoinedAt);

/// <summary>Beschreibt eine Chatnachricht samt Meldungs- und Moderationsangaben.</summary>
public sealed record ChatMessageResponse(
    Guid ChatMessageId,
    Guid ChatRoomId,
    Guid SenderId,
    string SenderName,
    string Body,
    DateTimeOffset SentAt,
    string ReportStatus,
    Guid? ReportedByMemberId,
    string? ReportedByName,
    DateTimeOffset? ReportedAt,
    string? ReportReason,
    bool IsHidden);

/// <summary>Beschreibt einen Chatraum für die Verwaltung und Moderation.</summary>
public sealed record ChatRoomResponse(
    Guid ChatRoomId,
    string Name,
    string RoomType,
    Guid? GroupId,
    string? GroupName,
    string PostingPolicy,
    bool IsPublic,
    IReadOnlyList<ChatMembershipResponse> Members);

/// <summary>Beschreibt einen Chatraum für das angemeldete Mitglied.</summary>
public sealed record MemberChatRoomResponse(
    Guid ChatRoomId,
    string Name,
    string RoomType,
    Guid? GroupId,
    string? GroupName,
    bool IsPublic,
    bool Joined,
    bool CanJoin,
    bool CanPost,
    string? MyRole,
    MemberChatPreviewResponse? LatestMessage,
    int UnreadCount,
    int MemberCount);

/// <summary>Benennt die neueste Nachricht, die das Mitglied im geöffneten Verlauf gesehen hat.</summary>
public sealed class ChatReadRequest
{
    public Guid? ChatMessageId { get; init; }
}

/// <summary>Enthält die gekürzte letzte sichtbare Nachricht eines beigetretenen Chats.</summary>
public sealed record MemberChatPreviewResponse(string Body, DateTimeOffset SentAt);

/// <summary>Enthält auswählbare Mitglieder und Gruppen für die Chatverwaltung.</summary>
public sealed record ChatOptionsResponse(
    IReadOnlyList<MemberOptionResponse> Members,
    IReadOnlyList<GroupOptionResponse> Groups);

/// <summary>Enthält Kennung und Anzeigename eines Mitglieds für Auswahlfelder.</summary>
public sealed record MemberOptionResponse(Guid MemberId, string Name);
