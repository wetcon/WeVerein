using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet und moderiert Chaträume in der Vereinsverwaltung.</summary>
[ApiController]
[Route("api/chat-rooms")]
public sealed class ChatController(IChatService chats) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "ChatRoomsRead")]
    public async Task<ActionResult<IReadOnlyList<ChatRoomResponse>>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return Ok(await chats.GetRoomsAsync(organizationId, actorId, cancellationToken));
    }

    [HttpGet("options")]
    [Authorize(Policy = "TasksRead")]
    public async Task<ActionResult<ChatOptionsResponse>> Options(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await chats.GetOptionsAsync(organizationId, cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = "TasksRead")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<ActionResult<ChatRoomResponse>> Create(ChatRoomRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var created = await chats.CreateGroupRoomAsync(organizationId, actorId, request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    [HttpPatch("{roomId:guid}")]
    [Authorize(Policy = "TasksRead")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<ActionResult<ChatRoomResponse>> Update(Guid roomId, ChatRoomRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await chats.UpdateGroupRoomAsync(organizationId, actorId, roomId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    /// <summary>Löscht nach Bestätigung einen Chat der eigenen Organisation.</summary>
    [HttpDelete("{roomId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<IActionResult> Delete(Guid roomId, [FromQuery] bool confirmed, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!confirmed) return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Das Löschen des Chats muss ausdrücklich bestätigt werden.");
        return await chats.DeleteRoomAsync(organizationId, actorId, roomId, cancellationToken) ? NoContent() : NotFound();
    }

    [HttpPost("{roomId:guid}/members")]
    [Authorize(Policy = "TasksRead")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<ActionResult<ChatRoomResponse>> AddMember(Guid roomId, ChatMembershipRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await chats.AddMembershipAsync(organizationId, actorId, roomId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    [HttpDelete("{roomId:guid}/members/{memberId:guid}")]
    [Authorize(Policy = "TasksRead")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<IActionResult> RemoveMember(Guid roomId, Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return await chats.RemoveMembershipAsync(organizationId, actorId, roomId, memberId, cancellationToken) ? NoContent() : NotFound(); }
        catch (ArgumentException exception) { return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message }); }
    }

    [HttpGet("{roomId:guid}/messages")]
    [Authorize(Policy = "TasksRead")]
    public async Task<ActionResult<IReadOnlyList<ChatMessageResponse>>> Messages(Guid roomId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var messages = await chats.GetRoomMessagesAsync(organizationId, roomId, cancellationToken);
        return messages is null ? NotFound() : Ok(messages);
    }
}

/// <summary>Moderiert gemeldete Chatnachrichten in der Vereinsverwaltung.</summary>
[ApiController]
[Authorize(Policy = "TasksWrite")]
[Route("api/chat-messages")]
public sealed class ChatMessagesController(IChatService chats) : ControllerBase
{
    [HttpPatch("{messageId:guid}")]
    public async Task<ActionResult<ChatMessageResponse>> Moderate(Guid messageId, ChatModerationRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await chats.ModerateMessageAsync(organizationId, actorId, messageId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }
}
