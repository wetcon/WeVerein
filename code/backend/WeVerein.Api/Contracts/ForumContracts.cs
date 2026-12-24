namespace WeVerein.Api.Contracts;

/// <summary>Enthält Felder zum Eröffnen eines Forumsthemas.</summary>
public sealed class ForumThreadRequest
{
    public string? Title { get; init; }
    public string? Visibility { get; init; }
    public IReadOnlyList<Guid>? TargetGroupIds { get; init; }
    public string? OpeningPost { get; init; }
}

/// <summary>Ändert den Status eines eigenen Forumsthemas.</summary>
public sealed class ForumThreadStatusRequest
{
    public string? Status { get; init; }
}

/// <summary>Enthält den Text eines neuen Forumsbeitrags.</summary>
public sealed class ForumPostRequest
{
    public string? Body { get; init; }
}

/// <summary>Beschreibt einen unveränderlichen Forumsbeitrag.</summary>
public sealed record ForumPostResponse(
    Guid ForumPostId,
    Guid ForumThreadId,
    Guid AuthorId,
    string AuthorName,
    string Body,
    DateTimeOffset CreatedAt,
    bool IsOpeningPost = false);

/// <summary>Beschreibt ein Forumsthema samt Beiträgen.</summary>
public sealed record ForumThreadResponse(
    Guid ForumThreadId,
    string Title,
    Guid CreatedBy,
    string AuthorName,
    DateTimeOffset CreatedAt,
    string Visibility,
    IReadOnlyList<Guid> TargetGroupIds,
    string Status,
    bool IsOwnThread,
    IReadOnlyList<ForumPostResponse> Posts);
