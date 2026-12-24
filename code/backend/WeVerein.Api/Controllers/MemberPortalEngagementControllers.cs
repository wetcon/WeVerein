using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeVerein.Api.Contracts;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die Abstimmungen des Mitgliederbereichs bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access")]
public sealed class MemberPollController(IPollService polls) : ControllerBase
{
    /// <summary>Liefert dem Mitglied die zugänglichen Abstimmungen.</summary>
    [HttpGet("polls")]
    public async Task<ActionResult<IReadOnlyList<MemberPollResponse>>> List(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await polls.GetMemberPollsAsync(accountId, cancellationToken));
    }

    /// <summary>Speichert die Stimmabgabe des Mitglieds.</summary>
    [HttpPost("polls/{pollId:guid}/votes")]
    public async Task<ActionResult<MemberPollResponse>> Vote(Guid pollId, PollVoteRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await polls.VoteAsync(accountId, pollId, request, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
        catch (InvalidOperationException exception) { return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message }); }
    }
}

/// <summary>Stellt Chats und Meldungen für Mitglieder im Mitgliederbereich bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access")]
public sealed class MemberChatController(IChatService chats) : ControllerBase
{
    [HttpGet("chat-rooms")]
    public async Task<ActionResult<IReadOnlyList<MemberChatRoomResponse>>> Rooms(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await chats.GetMemberRoomsAsync(accountId, cancellationToken));
    }

    [HttpGet("chat-options")]
    public async Task<ActionResult<ChatOptionsResponse>> Options(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await chats.GetMemberOptionsAsync(accountId, cancellationToken));
    }

    [HttpPost("chat-rooms/direct")]
    public async Task<ActionResult<MemberChatRoomResponse>> Direct(DirectChatRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        if (request.MemberId is not { } memberId || memberId == Guid.Empty) { ModelState.AddModelError(nameof(request.MemberId), "MemberId is required."); return ValidationProblem(ModelState); }
        try { return StatusCode(StatusCodes.Status201Created, await chats.CreateOrGetDirectRoomAsync(accountId, memberId, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    [HttpPost("chat-rooms/{roomId:guid}/join")]
    public async Task<ActionResult<MemberChatRoomResponse>> Join(Guid roomId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { return Ok(await chats.JoinRoomAsync(accountId, roomId, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException exception) { return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message }); }
    }

    [HttpGet("chat-rooms/{roomId:guid}/messages")]
    public async Task<ActionResult<IReadOnlyList<ChatMessageResponse>>> Messages(Guid roomId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await chats.GetMemberMessagesAsync(accountId, roomId, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpPost("chat-rooms/{roomId:guid}/messages")]
    public async Task<ActionResult<ChatMessageResponse>> Send(Guid roomId, ChatMessageRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { return StatusCode(StatusCodes.Status201Created, await chats.SendMessageAsync(accountId, roomId, request, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
        catch (UnauthorizedAccessException exception) { return Problem(statusCode: StatusCodes.Status403Forbidden, title: exception.Message); }
    }

    /// <summary>Speichert den Lesestand des Mitglieds für einen zugänglichen Chatraum.</summary>
    [HttpPost("chat-rooms/{roomId:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid roomId, ChatReadRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { await chats.MarkReadAsync(accountId, roomId, request, cancellationToken); return NoContent(); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpPost("chat-messages/{messageId:guid}/reports")]
    public async Task<ActionResult<ChatMessageResponse>> Report(Guid messageId, ChatReportRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { return Ok(await chats.ReportMessageAsync(accountId, messageId, request, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
        catch (UnauthorizedAccessException exception) { return Problem(statusCode: StatusCodes.Status403Forbidden, title: exception.Message); }
    }
}

/// <summary>Legt fest, mit welchem Mitglied ein Direktchat eröffnet wird.</summary>
public sealed class DirectChatRequest
{
    public Guid? MemberId { get; init; }
}

/// <summary>Stellt das Mitgliederforum für Mitglieder im Mitgliederbereich bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access")]
public sealed class MemberForumController(IForumService forum) : ControllerBase
{
    [HttpGet("forum-threads")]
    public async Task<ActionResult<IReadOnlyList<ForumThreadResponse>>> List(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await forum.GetThreadsAsync(accountId, cancellationToken));
    }

    [HttpGet("forum-groups")]
    public async Task<ActionResult<IReadOnlyList<GroupOptionResponse>>> Groups(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await forum.GetMemberGroupsAsync(accountId, cancellationToken));
    }

    [HttpPost("forum-threads")]
    public async Task<ActionResult<ForumThreadResponse>> Create(ForumThreadRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { return StatusCode(StatusCodes.Status201Created, await forum.CreateThreadAsync(accountId, request, cancellationToken)); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    [HttpPatch("forum-threads/{threadId:guid}")]
    public async Task<ActionResult<ForumThreadResponse>> UpdateStatus(Guid threadId, ForumThreadStatusRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try
        {
            var updated = await forum.UpdateStatusAsync(accountId, threadId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
        catch (UnauthorizedAccessException exception) { return Problem(statusCode: StatusCodes.Status403Forbidden, title: exception.Message); }
    }

    [HttpPost("forum-threads/{threadId:guid}/posts")]
    public async Task<ActionResult<ForumPostResponse>> AddPost(Guid threadId, ForumPostRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { return StatusCode(StatusCodes.Status201Created, await forum.AddPostAsync(accountId, threadId, request, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
        catch (InvalidOperationException exception) { return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message }); }
    }
}
