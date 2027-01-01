namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt eine konfigurierbare Zusatzfrage eines Kurs-Anmeldeformulars.</summary>
public sealed record CourseFormField(string Key, string Label, string Type, bool Required);

/// <summary>Enthält eine Zusatzfrage in einer Kurs-Anfrage.</summary>
public sealed class CourseFormFieldRequest
{
    public string? Key { get; init; }
    public string? Label { get; init; }
    public string? Type { get; init; }
    public bool Required { get; init; }
}

/// <summary>Enthält einen Termin in einer Kurs-Anfrage.</summary>
public sealed class CourseSessionRequest
{
    public Guid? CourseSessionId { get; init; }
    public string? Title { get; init; }
    public DateTimeOffset? StartsAt { get; init; }
    public DateTimeOffset? EndsAt { get; init; }
}

/// <summary>Beschreibt einen Kurstermin in Antworten.</summary>
public sealed record CourseSessionResponse(Guid CourseSessionId, string? Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>Erstellt oder ändert ein Kursangebot mit Terminen, Kursleitung und Zusatzfragen.</summary>
public sealed class CourseRequest
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Category { get; init; }
    public Guid? LocationId { get; init; }
    public string? LocationName { get; init; }
    public decimal? MemberPrice { get; init; }
    public decimal? ExternalPrice { get; init; }
    public string? Currency { get; init; }
    public int? MinParticipants { get; init; }
    public int? MaxParticipants { get; init; }
    public DateTimeOffset? RegistrationDeadline { get; init; }
    public decimal? CancellationFee { get; init; }
    public bool? RequiresParticipationProof { get; init; }
    public bool? IsPublished { get; init; }

    /// <summary>Legt fest, ob der Kurs ausschließlich für Mitglieder buchbar ist.</summary>
    public bool? IsMembersOnly { get; init; }
    public string? LeaderName { get; init; }
    public IReadOnlyList<CourseSessionRequest>? Sessions { get; init; }
    public IReadOnlyList<Guid>? LeaderAdministratorIds { get; init; }
    public IReadOnlyList<CourseFormFieldRequest>? FormFields { get; init; }
}

/// <summary>Enthält einen Kurs mit Preisen, Terminen, Leitung und Verwaltungszahlen.</summary>
public sealed record CourseResponse(
    Guid CourseId,
    string Title,
    string? Description,
    string? Category,
    Guid? LocationId,
    string? LocationName,
    decimal MemberPrice,
    decimal ExternalPrice,
    string Currency,
    int MinParticipants,
    int MaxParticipants,
    DateTimeOffset RegistrationDeadline,
    decimal CancellationFee,
    bool RequiresParticipationProof,
    bool IsPublished,
    bool IsMembersOnly,
    string? LeaderName,
    IReadOnlyList<CourseSessionResponse> Sessions,
    IReadOnlyList<Guid> LeaderAdministratorIds,
    IReadOnlyList<string> LeaderNames,
    IReadOnlyList<CourseFormField> FormFields,
    int ConfirmedCount,
    int WaitlistCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Enthält die für die Kursleitung auswählbaren Administrationskonten.</summary>
public sealed record CourseLeaderResponse(Guid AdministratorId, string Name, string Email);

/// <summary>Speichert Vereinsbezug und Mitgliederbereich-Link für die Kursansicht.</summary>
public sealed class CourseEmbedSettingsRequest
{
    public string? MemberPortalUrl { get; init; }
}

/// <summary>Liefert Angaben zur Erzeugung des Links und iframe-Einbettungscodes der Kursansicht.</summary>
public sealed record CourseEmbedSettingsResponse(Guid OrganizationId, string? MemberPortalUrl);

/// <summary>Beschreibt eine Kursanmeldung für die Verwaltung und Kursleitung.</summary>
public sealed record CourseEnrollmentAdminResponse(
    Guid CourseEnrollmentId,
    Guid CourseId,
    string CourseTitle,
    Guid? MemberId,
    Guid? ParticipantId,
    string ParticipantName,
    string? CompanyName,
    string? Email,
    string? Phone,
    string? Address,
    string Status,
    decimal PriceAtEnrollment,
    decimal CancellationFee,
    decimal AmountDue,
    string Currency,
    string PaymentStatus,
    DateTimeOffset? PaidAt,
    string? PayerName,
    string? PayerEmail,
    string? PayerInvoiceAddress,
    bool HasPayerMandate,
    IReadOnlyDictionary<string, string?> Answers,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? OfferExpiresAt,
    DateTimeOffset? ContactDeletedAt,
    int? WaitlistPosition);

/// <summary>Enthält den Anzeigenamen und die Buchungen eines Teilnehmers.</summary>
public sealed record ParticipantResponse(
    Guid ParticipantId,
    string Name,
    string? CompanyName,
    string? Email,
    string? Phone,
    string? Address,
    DateTimeOffset? ContactDeletedAt,
    IReadOnlyList<ParticipantBookingResponse> Bookings);

/// <summary>Beschreibt eine Buchung in der Historie eines Teilnehmers.</summary>
public sealed record ParticipantBookingResponse(
    Guid CourseEnrollmentId,
    Guid CourseId,
    string CourseTitle,
    string Status,
    decimal PriceAtEnrollment,
    string Currency,
    string PaymentStatus,
    DateTimeOffset CreatedAt);

/// <summary>Sendet eine Nachricht an alle bestätigten Teilnehmenden eines Kurses.</summary>
public sealed class CourseEmailRequest
{
    public string? Subject { get; init; }
    public string? Body { get; init; }
}

/// <summary>Meldet die Zahl der Empfänger und Versandresultate einer Kurs-E-Mail.</summary>
public sealed record CourseEmailResultResponse(int RecipientCount, int SentCount, int FailedCount);

/// <summary>Markiert die Anwesenheit einer Anmeldung bei einem Kurstermin.</summary>
public sealed class CourseAttendanceRequest
{
    public bool Attended { get; init; }
}

/// <summary>Beschreibt einen gespeicherten Anwesenheitsstand.</summary>
public sealed record CourseAttendanceResponse(
    Guid CourseAttendanceId,
    Guid CourseSessionId,
    Guid CourseEnrollmentId,
    bool Attended,
    DateTimeOffset RecordedAt);

/// <summary>Beschreibt einen veröffentlichten Kurs in der öffentlichen Ansicht ohne Teilnehmerdaten.</summary>
public sealed record PublicCourseResponse(
    Guid CourseId,
    string Title,
    string? Description,
    string? Category,
    string? LocationName,
    decimal MemberPrice,
    decimal ExternalPrice,
    string Currency,
    DateTimeOffset RegistrationDeadline,
    int MinParticipants,
    int MaxParticipants,
    int AvailableSpots,
    bool IsRegistrationOpen,
    bool IsMembersOnly,
    IReadOnlyList<CourseSessionResponse> Sessions,
    IReadOnlyList<CourseFormField> FormFields);

/// <summary>Enthält den öffentlichen Kurskatalog eines Vereins mit konfigurierbarem Portal-Link.</summary>
public sealed record PublicCourseCatalogResponse(
    Guid OrganizationId,
    string OrganizationName,
    string? MemberPortalUrl,
    IReadOnlyList<PublicCourseResponse> Courses);

/// <summary>Meldet eine externe Kursanmeldung mit Teilnehmer- und abweichenden Zahlerdaten an.</summary>
public sealed class PublicCourseEnrollmentRequest
{
    public Guid CourseId { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CompanyName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Street { get; init; }
    public string? City { get; init; }
    public string? PostalCode { get; init; }
    public bool PayerIsParticipant { get; init; } = true;
    public string? PayerName { get; init; }
    public string? PayerEmail { get; init; }
    public string? PayerInvoiceAddress { get; init; }
    public string? PayerIban { get; init; }
    public string? PayerAccountHolder { get; init; }
    public string? PayerBic { get; init; }
    public bool PayerMandateConsent { get; init; }
    public IReadOnlyDictionary<string, string?>? Answers { get; init; }
}

/// <summary>Quittiert eine externe Anmeldung mit Status, Nachricht und Reservierungsfrist.</summary>
public sealed record PublicCourseEnrollmentResponse(
    Guid CourseEnrollmentId,
    string Status,
    string Message,
    DateTimeOffset? ReservationExpiresAt,
    string ConfirmationEmailStatus);

/// <summary>Bestätigt eine externe Anmeldung über das zugesandte Token.</summary>
public sealed class PublicCourseConfirmationRequest
{
    public string? Token { get; init; }
}

/// <summary>Liefert das Ergebnis der E-Mail-Bestätigung einer Kursanmeldung.</summary>
public sealed record PublicCourseConfirmationResponse(
    bool Confirmed,
    string Status,
    string Message,
    string? CourseTitle,
    string? OrganizationName);

/// <summary>Beschreibt einen für Mitglieder buchbaren Kurs mit beiden Preisen und freien Plätzen.</summary>
public sealed record MemberAvailableCourseResponse(
    Guid CourseId,
    string Title,
    string? Description,
    string? Category,
    string? LocationName,
    decimal MemberPrice,
    decimal ExternalPrice,
    string Currency,
    DateTimeOffset RegistrationDeadline,
    int MinParticipants,
    int MaxParticipants,
    int AvailableSpots,
    bool IsRegistrationOpen,
    IReadOnlyList<CourseSessionResponse> Sessions,
    IReadOnlyList<CourseFormField> FormFields);

/// <summary>Beschreibt eine eigene Kursbuchung in der Mitglieder-App.</summary>
public sealed record MemberCourseEnrollmentResponse(
    Guid CourseEnrollmentId,
    Guid CourseId,
    string CourseTitle,
    string? Category,
    string? LocationName,
    string Status,
    decimal PriceAtEnrollment,
    decimal CancellationFee,
    decimal AmountDue,
    string Currency,
    string PaymentStatus,
    DateTimeOffset? PaidAt,
    DateTimeOffset? OfferExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<CourseSessionResponse> Sessions,
    IReadOnlyDictionary<string, string?> Answers,
    string? ParticipantName = null,
    Guid? TargetMemberId = null,
    bool IsPayerGroupMember = false);

/// <summary>Beschreibt eine auswählbare Person der Zahlergemeinschaft eines Mitglieds.</summary>
public sealed record MemberPayerGroupMemberResponse(
    Guid MemberId,
    string DisplayName,
    string? MemberNumber);

/// <summary>Bucht einen Kurs als angemeldetes Mitglied für sich selbst oder eine Person der Zahlergemeinschaft.</summary>
public sealed class MemberCourseEnrollmentRequest
{
    public Guid CourseId { get; init; }
    public IReadOnlyDictionary<string, string?>? Answers { get; init; }
    /// <summary>Optionale Zielperson der Zahlergemeinschaft; ohne Angabe bucht das Mitglied für sich selbst.</summary>
    public Guid? TargetMemberId { get; init; }
}

/// <summary>Erstellt einen gebündelten Kurslauf für offene Kursgebühren.</summary>
public sealed class CreateCoursePaymentRunRequest
{
    public DateOnly? PlannedCollectionDate { get; init; }
}

/// <summary>Bestätigt die Erzeugung einer Kurs-SEPA-Datei.</summary>
public sealed class ExportCoursePaymentRunRequest
{
    public bool Confirmed { get; init; }
}

/// <summary>Bestätigt den manuellen Einzug eines Kurslaufs.</summary>
public sealed class ConfirmCoursePaymentCollectionRequest
{
    public bool Confirmed { get; init; }
}

/// <summary>Erfasst eine Rückgabe oder Stornierung einer Kursabbuchung.</summary>
public sealed class ReturnCoursePaymentRequest
{
    public string? Reason { get; init; }
}

/// <summary>Fasst einen Kurslauf für Listenansichten zusammen.</summary>
public sealed record CoursePaymentRunSummaryResponse(
    Guid CoursePaymentRunId,
    string Status,
    DateOnly? PlannedCollectionDate,
    DateTimeOffset CreatedAt,
    int ItemCount,
    int IncludedCount,
    int SkippedCount,
    decimal TotalAmount,
    Guid? PaymentFileId,
    string? FileName);

/// <summary>Enthält einen Kurslauf mit allen geprüften Anmeldungen und Blockern.</summary>
public sealed record CoursePaymentRunResponse(
    Guid CoursePaymentRunId,
    string Status,
    DateOnly? PlannedCollectionDate,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CoursePaymentItemResponse> Items,
    IReadOnlyList<string> ExportBlockers,
    CoursePaymentFileResponse? PaymentFile);

/// <summary>Beschreibt eine Anmeldung in der Vorschau eines Kurslaufs.</summary>
public sealed record CoursePaymentItemResponse(
    Guid CourseEnrollmentId,
    Guid CourseId,
    string CourseTitle,
    Guid? MemberId,
    Guid? ParticipantId,
    string ParticipantName,
    string PayerName,
    decimal Amount,
    string Currency,
    bool Included,
    string? SkipReason,
    string PaymentStatus,
    string? MandateReference);

/// <summary>Beschreibt die zu einem Kurslauf gespeicherte SEPA-Datei.</summary>
public sealed record CoursePaymentFileResponse(
    Guid PaymentFileId,
    string FileName,
    int TransactionCount,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    string Status);
