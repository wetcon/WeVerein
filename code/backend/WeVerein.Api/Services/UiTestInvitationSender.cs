using System.Collections.Concurrent;

namespace WeVerein.Api.Services;

/// <summary>Erfasst Einladungen ausschließlich für den isolierten UI-Testmodus ohne Netzwerkversand.</summary>
public sealed class UiTestInvitationSender : IMemberInvitationSender
{
    private readonly ConcurrentDictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Bewahrt das letzte Testtoken für eine synthetische Adresse im Arbeitsspeicher auf.</summary>
    public Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        tokens[email] = token;
        return Task.CompletedTask;
    }

    /// <summary>Liest das aktuelle Testtoken einer Adresse.</summary>
    public string? GetToken(string email) => tokens.GetValueOrDefault(email);

    /// <summary>Entfernt alle Einladungen beim Zurücksetzen des Teststacks.</summary>
    public void Clear() => tokens.Clear();
}
