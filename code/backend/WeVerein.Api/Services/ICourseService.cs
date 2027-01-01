using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Kursprogramm, öffentliche und interne Anmeldungen, Warteliste, Teilnehmer und Nachweise.</summary>
public interface ICourseService
{
    /// <summary>Prüft, ob ein Administrationskonto Kurszugriff über Berechtigung oder Kursleitung besitzt.</summary>
    Task<bool> HasCourseAccessAsync(Guid organizationId, Guid administratorId, CancellationToken cancellationToken);

    /// <summary>Liefert die Einstellungen für Kurs-Einbettung und Mitgliederbereich-Link.</summary>
    Task<CourseEmbedSettingsResponse> GetEmbedSettingsAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Speichert den konfigurierbaren Mitgliederbereich-Link für die Kursansicht.</summary>
    Task<CourseEmbedSettingsResponse> UpdateEmbedSettingsAsync(
        Guid organizationId, Guid actorId, CourseEmbedSettingsRequest request, CancellationToken cancellationToken);

    /// <summary>Listet alle Kurse der Organisation oder ausschließlich die Kurse der eigenen Kursleitung.</summary>
    Task<IReadOnlyList<CourseResponse>> ListCoursesAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken);

    /// <summary>Liefert einen Kurs, sofern er für das Konto lesbar ist.</summary>
    Task<CourseResponse?> GetCourseAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken);

    /// <summary>Legt einen Kurs mit Terminen, Leitung und Zusatzfragen an.</summary>
    Task<CourseResponse> CreateCourseAsync(
        Guid organizationId, Guid actorId, CourseRequest request, CancellationToken cancellationToken);

    /// <summary>Ändert einen Kurs und protokolliert die Änderung.</summary>
    Task<CourseResponse?> UpdateCourseAsync(
        Guid organizationId, Guid actorId, Guid courseId, CourseRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert aktive Administrationskonten zur Auswahl als Kursleitung.</summary>
    Task<IReadOnlyList<CourseLeaderResponse>> ListAvailableLeadersAsync(
        Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Listet Anmeldungen, Warteliste und Zahlungsstände eines Kurses für Verwaltung oder Kursleitung.</summary>
    Task<IReadOnlyList<CourseEnrollmentAdminResponse>?> ListEnrollmentsAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken);

    /// <summary>Storniert eine Anmeldung durch die Verwaltung und stößt das Nachrücken an.</summary>
    Task<CourseEnrollmentAdminResponse?> CancelEnrollmentAsync(
        Guid organizationId, Guid actorId, Guid courseId, Guid enrollmentId, CancellationToken cancellationToken);

    /// <summary>Markiert die Kursgebühr einer Anmeldung manuell als bezahlt.</summary>
    Task<CourseEnrollmentAdminResponse?> MarkEnrollmentPaidAsync(
        Guid organizationId, Guid actorId, Guid courseId, Guid enrollmentId, CancellationToken cancellationToken);

    /// <summary>Exportiert die Teilnehmerliste eines Kurses als CSV-Datei.</summary>
    Task<CourseExportFile?> ExportEnrollmentsAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken);

    /// <summary>Versendet eine Nachricht an alle bestätigten Teilnehmenden eines Kurses.</summary>
    Task<CourseEmailResultResponse?> EmailParticipantsAsync(
        Guid organizationId, Guid actorId, Guid courseId, CourseEmailRequest request, CancellationToken cancellationToken);

    /// <summary>Speichert die Anwesenheit einer Anmeldung bei einem Kurstermin.</summary>
    Task<CourseAttendanceResponse?> SetAttendanceAsync(
        Guid organizationId, Guid actorId, Guid courseId, Guid sessionId, Guid enrollmentId,
        bool attended, CancellationToken cancellationToken);

    /// <summary>Listet Personen der Teilnehmerdatenbank samt Buchungshistorie.</summary>
    Task<IReadOnlyList<ParticipantResponse>> ListParticipantsAsync(
        Guid organizationId, string? search, CancellationToken cancellationToken);

    /// <summary>Liefert eine veröffentlichte Kursansicht mit ausschließlich Kursdaten und freien Plätzen.</summary>
    Task<PublicCourseCatalogResponse?> GetPublicCatalogAsync(
        Guid organizationId, string? category, Guid? courseId, CancellationToken cancellationToken);

    /// <summary>Nimmt eine externe Kursanmeldung an und startet gegebenenfalls das Double-Opt-in.</summary>
    Task<PublicCourseEnrollmentResponse?> SubmitPublicEnrollmentAsync(
        Guid organizationId, PublicCourseEnrollmentRequest request, string? fallbackBaseUrl,
        CancellationToken cancellationToken);

    /// <summary>Bestätigt eine externe Anmeldung oder einen nachgerückten Platz über das Token.</summary>
    Task<PublicCourseConfirmationResponse?> ConfirmPublicEnrollmentAsync(
        string token, CancellationToken cancellationToken);

    /// <summary>Liefert die für Mitglieder buchbaren veröffentlichten Kurse.</summary>
    Task<IReadOnlyList<MemberAvailableCourseResponse>> GetMemberCoursesAsync(
        Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Liefert die auswählbaren Personen der Zahlergemeinschaft des angemeldeten Mitglieds.</summary>
    Task<IReadOnlyList<MemberPayerGroupMemberResponse>> GetMemberPayerGroupAsync(
        Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Liefert die eigenen Kursbuchungen und die Buchungen für Personen der Zahlergemeinschaft.</summary>
    Task<IReadOnlyList<MemberCourseEnrollmentResponse>> GetMemberEnrollmentsAsync(
        Guid memberAccountId, CancellationToken cancellationToken);

    /// <summary>Bucht einen Kurs als Mitglied für sich selbst oder eine Person der Zahlergemeinschaft zum Mitgliederpreis.</summary>
    Task<MemberCourseEnrollmentResponse> EnrollMemberAsync(
        Guid memberAccountId, MemberCourseEnrollmentRequest request, CancellationToken cancellationToken);

    /// <summary>Storniert eine eigene Kursbuchung oder eine Buchung für eine Person der Zahlergemeinschaft und stößt das Nachrücken an.</summary>
    Task<MemberCourseEnrollmentResponse?> CancelMemberEnrollmentAsync(
        Guid memberAccountId, Guid enrollmentId, CancellationToken cancellationToken);

    /// <summary>Bestätigt einen nachgerückten Platz innerhalb der 24-Stunden-Frist.</summary>
    Task<MemberCourseEnrollmentResponse?> ConfirmMemberOfferedPlaceAsync(
        Guid memberAccountId, Guid enrollmentId, CancellationToken cancellationToken);

    /// <summary>Gibt abgelaufene Reservierungen frei, lässt Wartelisten nachrücken und löscht Kontaktdaten nach Kursende.</summary>
    Task<int> ProcessBackgroundAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Enthält eine erzeugte CSV-Exportdatei der Kursteilnehmerliste.</summary>
public sealed record CourseExportFile(string FileName, string ContentType, byte[] Data);

/// <summary>Verwaltet gebündelte Kursläufe und die SEPA-Dateierzeugung für Kursgebühren.</summary>
public interface ICoursePaymentService
{
    /// <summary>Listet die Kursläufe der Organisation.</summary>
    Task<IReadOnlyList<CoursePaymentRunSummaryResponse>> ListAsync(
        Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Liefert einen Kurslauf mit geprüften Positionen und Blockern.</summary>
    Task<CoursePaymentRunResponse?> GetAsync(
        Guid organizationId, Guid runId, CancellationToken cancellationToken);

    /// <summary>Legt einen vorbereiteten Kurslauf für alle offenen Kursgebühren an.</summary>
    Task<CoursePaymentRunResponse> CreateAsync(
        Guid organizationId, Guid actorId, CreateCoursePaymentRunRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht einen noch nicht exportierten Kurslauf.</summary>
    Task<bool> DeleteAsync(
        Guid organizationId, Guid actorId, Guid runId, CancellationToken cancellationToken);

    /// <summary>Erzeugt nach Bestätigung die SEPA-XML-Datei für den Kurslauf.</summary>
    Task<CoursePaymentRunResponse?> ExportAsync(
        Guid organizationId, Guid actorId, Guid runId, ExportCoursePaymentRunRequest request,
        CancellationToken cancellationToken);

    /// <summary>Bestätigt den erfolgreichen Einzug und schreibt Kurs-Abbuchungsereignisse.</summary>
    Task<CoursePaymentRunResponse?> ConfirmCollectionAsync(
        Guid organizationId, Guid actorId, Guid runId, ConfirmCoursePaymentCollectionRequest request,
        CancellationToken cancellationToken);

    /// <summary>Erfasst eine Rückgabe für eine Anmeldung eines Kurslaufs.</summary>
    Task<CoursePaymentRunResponse?> ReturnEnrollmentAsync(
        Guid organizationId, Guid actorId, Guid runId, Guid enrollmentId, ReturnCoursePaymentRequest request,
        CancellationToken cancellationToken);
}
