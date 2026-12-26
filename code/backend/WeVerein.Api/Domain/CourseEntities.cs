namespace WeVerein.Api.Domain;

/// <summary>Beschreibt ein Kursangebot mit Preisen, Kapazität, Frist und Stornobetrag.</summary>
public sealed class Course
{
    public Guid CourseId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public Guid? LocationId { get; set; }
    public string? LocationText { get; set; }
    public string? LeaderName { get; set; }
    public decimal MemberPrice { get; set; }
    public decimal ExternalPrice { get; set; }
    public required string Currency { get; set; }
    public int MinParticipants { get; set; }
    public int MaxParticipants { get; set; }
    public DateTimeOffset RegistrationDeadline { get; set; }
    public decimal CancellationFee { get; set; }
    public bool RequiresParticipationProof { get; set; } = true;
    public string FormFields { get; set; } = "[]";
    public bool IsPublished { get; set; }

    /// <summary>Kennzeichnet Kurse, die ausschließlich Mitgliedern zur Buchung angeboten werden.</summary>
    public bool IsMembersOnly { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Speichert einen einzelnen Termin einer Kursreihe oder eines Einzeltermins.</summary>
public sealed class CourseSession
{
    public Guid CourseSessionId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CourseId { get; set; }
    public string? Title { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
}

/// <summary>Speichert Kontaktdaten einer Person ohne Mitgliedsbezug, die an Kursen teilnimmt.</summary>
public sealed class Participant
{
    public Guid ParticipantId { get; set; }
    public Guid OrganizationId { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? CompanyName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? AddressStreet { get; set; }
    public string? AddressCity { get; set; }
    public string? AddressPostalCode { get; set; }
    public DateTimeOffset? ContactDeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Ordnet ein Administrationskonto als Kursleitung einem Kurs zu.</summary>
public sealed class CourseLeaderAssignment
{
    public Guid CourseLeaderAssignmentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CourseId { get; set; }
    public Guid AdministratorId { get; set; }
}

/// <summary>Bildet eine Anmeldung, Wartelistenposition oder angebotene Nachrückposition je Kurs ab.</summary>
public sealed class CourseEnrollment
{
    public Guid CourseEnrollmentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CourseId { get; set; }
    public Guid? MemberId { get; set; }
    public Guid? ParticipantId { get; set; }

    /// <summary>Kennzeichnet den Anmeldestatus (PendingConfirmation, Confirmed, Waitlisted, Offered, Cancelled).</summary>
    public string Status { get; set; } = "Confirmed";
    public decimal PriceAtEnrollment { get; set; }
    public decimal CancellationFee { get; set; }
    public required string Currency { get; set; }
    public Guid? PayerMemberId { get; set; }
    public string? PayerName { get; set; }
    public string? PayerEmail { get; set; }
    public string? PayerInvoiceAddress { get; set; }
    public string? PayerIban { get; set; }
    public string? PayerAccountHolder { get; set; }
    public string? PayerBic { get; set; }
    public string? PayerMandateReference { get; set; }
    public DateOnly? PayerMandateGrantedAt { get; set; }
    public string Answers { get; set; } = "{}";
    public string? ConfirmationTokenHash { get; set; }
    public DateTimeOffset? ConfirmationTokenExpiresAt { get; set; }
    public string PaymentStatus { get; set; } = "Open";
    public Guid? CoursePaymentRunId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? OfferedAt { get; set; }
    public DateTimeOffset? OfferExpiresAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
}

/// <summary>Führt die Warteschlange eines Kurses mit Zeitpunkt der Anmeldung und Nachrückstatus.</summary>
public sealed class CourseWaitlistEntry
{
    public Guid CourseWaitlistEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CourseId { get; set; }
    public Guid CourseEnrollmentId { get; set; }
    public string Status { get; set; } = "Waiting";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? OfferedAt { get; set; }
    public DateTimeOffset? OfferExpiresAt { get; set; }
}

/// <summary>Protokolliert die Anwesenheit einer Anmeldung bei einem kurstermin.</summary>
public sealed class CourseAttendance
{
    public Guid CourseAttendanceId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CourseId { get; set; }
    public Guid CourseSessionId { get; set; }
    public Guid CourseEnrollmentId { get; set; }
    public bool Attended { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>Bündelt offene Kursgebühren mehrerer Kurse für einen SEPA-Lastschriftlauf.</summary>
public sealed class CoursePaymentRun
{
    public Guid CoursePaymentRunId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Status { get; set; }
    public DateOnly? PlannedCollectionDate { get; set; }
    public Guid? PaymentFileId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Protokolliert ausgeführte Abbuchungen und Stornierungen einer Kursanmeldung.</summary>
public sealed class CoursePaymentEvent
{
    public Guid CoursePaymentEventId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CourseEnrollmentId { get; set; }
    public Guid? CoursePaymentRunId { get; set; }
    public required string Kind { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? Reason { get; set; }
}
