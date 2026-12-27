namespace WeVerein.Api.Domain;

/// <summary>Belegt die adressierten Mitglieder unabhängig vom E-Mail-Ergebnis.</summary>
public sealed class EventInvitationRecipient
{
    public Guid EventInvitationId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
}

/// <summary>Verknüpft einen persönlichen Hinweis mit dem jeweils neu zu prüfenden Termin.</summary>
public sealed class EventNotice
{
    public Guid EventNoticeId { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid MemberAccountId { get; set; }
    public Guid EventId { get; set; }
    public Guid EventKey { get; set; }
    public required string Kind { get; set; }
    public required string Changes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public bool ShowInInbox { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public Event Event { get; set; } = null!;
}

/// <summary>Speichert ein geschütztes Browserabonnement eines Mitgliedskontos.</summary>
public sealed class PushDevice
{
    public Guid PushDeviceId { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid MemberAccountId { get; set; }
    public required string Label { get; set; }
    public required string EndpointHash { get; set; }
    public required string ProtectedSubscription { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool Simulated { get; set; }
}

/// <summary>Hält den Versandzustand je Gerät über Neustarts hinweg fest.</summary>
public sealed class PushDelivery
{
    public Guid PushDeliveryId { get; set; } = Guid.NewGuid();
    public Guid EventNoticeId { get; set; }
    public Guid PushDeviceId { get; set; }
    public string Status { get; set; } = "Pending";
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public EventNotice Notice { get; set; } = null!;
    public PushDevice Device { get; set; } = null!;
}

/// <summary>Speichert die organisationsgebundenen VAPID-Werte; der private Schlüssel wird nur verschlüsselt abgelegt.</summary>
public sealed class OrganizationWebPushSettings
{
    public Guid OrganizationId { get; set; }
    public required string PublicKey { get; set; }
    public string? EncryptedPrivateKey { get; set; }
    public required string Subject { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedBy { get; set; }
}
