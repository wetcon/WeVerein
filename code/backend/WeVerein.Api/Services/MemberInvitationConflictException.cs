namespace WeVerein.Api.Services;

/// <summary>Meldet einen fachlichen Konflikt bei Massen-Einladungen, etwa einen bereits laufenden Lauf.</summary>
public sealed class MemberInvitationConflictException(string message) : InvalidOperationException(message);
