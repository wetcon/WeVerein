namespace WeVerein.Api.Contracts;

/// <summary>Bestätigt den Versand einer Termineinladung ausdrücklich.</summary>
public sealed class EventInvitationRequest
{
    public bool Confirmed { get; init; }
}

/// <summary>Beschreibt einen adressierbaren Empfänger einer Termineinladung.</summary>
public sealed record EventInvitationRecipientPreview(string Name, string Email);

/// <summary>Beschreibt einen übersprungenen Empfänger samt Grund.</summary>
public sealed record EventInvitationSkippedRecipient(string Name, string? Email, string Reason);

/// <summary>Zeigt den Empfängerkreis und die übersprungenen Mitglieder vor dem Versand.</summary>
public sealed record EventInvitationPreviewResponse(
    Guid EventId,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool IsResend,
    int RecipientCount,
    int SkippedCount,
    IReadOnlyList<EventInvitationRecipientPreview> Recipients,
    IReadOnlyList<EventInvitationSkippedRecipient> Skipped)
{
    /// <summary>Bewahrt den Empfängerkreis der bestätigten Vorschau auch für Mitglieder ohne E-Mail.</summary>
    internal IReadOnlyList<Guid> TargetIds { get; init; } = [];
}

/// <summary>Zusammenfassung eines ausgeführten Einladungsversands.</summary>
public sealed record EventInvitationSendResponse(
    Guid EventInvitationId,
    int RecipientCount,
    int SentCount,
    int FailedCount,
    int SkippedCount,
    string Status);
