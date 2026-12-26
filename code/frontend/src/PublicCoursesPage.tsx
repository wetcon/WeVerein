import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import BrandWordmark from './BrandWordmark'

type PublicSession = { courseSessionId: string; title: string | null; startsAt: string; endsAt: string }
type PublicFormField = { key: string; label: string; type: string; required: boolean }
type PublicCourse = {
  courseId: string; title: string; description: string | null; category: string | null; locationName: string | null
  memberPrice: number; externalPrice: number; currency: string; registrationDeadline: string
  minParticipants: number; maxParticipants: number; availableSpots: number; isRegistrationOpen: boolean
  isMembersOnly: boolean
  sessions: PublicSession[]; formFields: PublicFormField[]
}
type Catalog = { organizationId: string; organizationName: string; memberPortalUrl: string | null; courses: PublicCourse[] }
type EnrollResult = { status: string; message: string; reservationExpiresAt: string | null; confirmationEmailStatus: string }
type ConfirmResult = { confirmed: boolean; status: string; message: string; courseTitle: string | null; organizationName: string | null }

/** Liest eine Fehlermeldung der öffentlichen API ohne interne Details. */
async function publicError(response: Response, fallback: string) {
  try {
    const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
    return Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? fallback
  } catch { return fallback }
}

/** Formatiert einen Betrag im Währungsformat. */
function money(value: number, currency: string) {
  try { return new Intl.NumberFormat('de-DE', { style: 'currency', currency }).format(value) }
  catch { return `${value.toLocaleString('de-DE')} ${currency}` }
}

/** Formatiert einen Zeitpunkt in deutscher Darstellung. */
function dateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
}

/** Zeigt die öffentliche, einbettbare Kursansicht eines Vereins oder die Bestätigung einer Anmeldung. */
export default function PublicCoursesPage({
  organizationId, category, courseId, confirmationToken,
}: {
  organizationId?: string
  category?: string | null
  courseId?: string | null
  confirmationToken?: string
}) {
  const [catalog, setCatalog] = useState<Catalog | null>(null)
  const [confirmation, setConfirmation] = useState<ConfirmResult | null>(null)
  const [confirmationUnavailable, setConfirmationUnavailable] = useState(false)
  const [loading, setLoading] = useState(true)
  const [unavailable, setUnavailable] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [bookingCourseId, setBookingCourseId] = useState<string | null>(null)
  const [values, setValues] = useState<Record<string, string>>({})
  const [answers, setAnswers] = useState<Record<string, Record<string, string>>>({})
  const [separatePayer, setSeparatePayer] = useState(false)
  const [mandateConsent, setMandateConsent] = useState(false)

  useEffect(() => {
    let active = true
    setLoading(true); setError(''); setUnavailable(false); setConfirmationUnavailable(false)
    if (confirmationToken) {
      fetch('/api/public/courses/enrollments/confirm', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ token: confirmationToken }),
      }).then(async (response) => {
        if (response.status === 404) { if (active) setConfirmationUnavailable(true); return null }
        if (!response.ok) throw new Error('Die Bestätigung konnte nicht geprüft werden.')
        return await response.json() as ConfirmResult
      }).then((result) => { if (active && result) setConfirmation(result) })
        .catch(() => { if (active) setError('Die Bestätigung konnte nicht geprüft werden.') })
        .finally(() => { if (active) setLoading(false) })
      return () => { active = false }
    }
    if (!organizationId) { setUnavailable(true); setLoading(false); return () => { active = false } }
    const query = new URLSearchParams()
    if (category) query.set('category', category)
    if (courseId) query.set('courseId', courseId)
    fetch(`/api/public/courses/${encodeURIComponent(organizationId)}${query.size ? `?${query}` : ''}`, { cache: 'no-store' })
      .then(async (response) => {
        if (response.status === 404) { if (active) setUnavailable(true); return null }
        if (!response.ok) throw new Error('Das Kursprogramm konnte nicht geladen werden.')
        return await response.json() as Catalog
      })
      .then((result) => { if (active && result) setCatalog(result) })
      .catch(() => { if (active) setError('Das Kursprogramm konnte nicht geladen werden.') })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [organizationId, category, courseId, confirmationToken])

  /** Setzt das Buchungsformular für einen Kurs zurück. */
  function openBooking(course: PublicCourse) {
    setBookingCourseId(bookingCourseId === course.courseId ? null : course.courseId)
    setValues({}); setSeparatePayer(false); setMandateConsent(false); setError(''); setMessage('')
    setAnswers((current) => ({ ...current, [course.courseId]: {} }))
  }

  /** Aktualisiert eine Zusatzantwort des Kurses. */
  function setAnswer(courseKey: string, fieldKey: string, value: string) {
    setAnswers((current) => ({ ...current, [courseKey]: { ...(current[courseKey] ?? {}), [fieldKey]: value } }))
  }

  /** Übermittelt eine externe Anmeldung mit Double-Opt-in und SEPA-Verbindung. */
  async function submitEnrollment(event: FormEvent<HTMLFormElement>, course: PublicCourse) {
    event.preventDefault()
    if (!organizationId) return
    if (!mandateConsent) { setError('Bitte erteilen Sie die Zustimmung zum SEPA-Lastschriftmandat.'); return }
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/public/courses/${encodeURIComponent(organizationId)}/enrollments`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          courseId: course.courseId,
          firstName: values.firstName, lastName: values.lastName, companyName: values.companyName || null,
          email: values.email, phone: values.phone || null, street: values.street || null,
          city: values.city || null, postalCode: values.postalCode || null,
          payerIsParticipant: !separatePayer,
          payerName: separatePayer ? values.payerName : null,
          payerEmail: separatePayer ? values.payerEmail || null : null,
          payerInvoiceAddress: separatePayer ? values.payerInvoiceAddress : null,
          payerIban: values.payerIban, payerAccountHolder: values.payerAccountHolder || null,
          payerBic: values.payerBic || null, payerMandateConsent: mandateConsent,
          answers: answers[course.courseId] ?? {},
        }),
      })
      if (response.status === 429) throw new Error('Zu viele Anmeldeversuche. Bitte versuchen Sie es später erneut.')
      if (!response.ok) throw new Error(await publicError(response, 'Die Anmeldung konnte nicht übermittelt werden.'))
      const result = await response.json() as EnrollResult
      setMessage(result.message)
      setBookingCourseId(null)
      setValues({}); setMandateConsent(false); setSeparatePayer(false)
      if (result.confirmationEmailStatus === 'Failed')
        setError('Die Bestätigungs-E-Mail konnte nicht versendet werden. Bitte wenden Sie sich an den Verein.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Anmeldung konnte nicht übermittelt werden.')
    } finally { setBusy(false) }
  }

  if (confirmationToken) {
    return <main className="dt-centered">
      <section className="dt-card dt-access-card">
        <p className="dt-brand"><BrandWordmark /></p>
        <p className="dt-kicker">Kursanmeldung</p>
        {loading && <p role="status">Bestätigung wird geprüft.</p>}
        {confirmationUnavailable && <><h1>Bestätigung nicht möglich<span className="dt-dot">.</span></h1>
          <p role="alert">Der Bestätigungslink ist ungültig oder bereits abgelaufen.</p></>}
        {error && <p className="dt-error" role="alert">{error}</p>}
        {confirmation && <>
          <h1>{confirmation.confirmed ? 'Kursanmeldung bestätigt' : 'Bestätigung nicht möglich'}<span className="dt-dot">.</span></h1>
          <p role="status">{confirmation.message}</p>
          {confirmation.courseTitle && <p><strong>{confirmation.courseTitle}</strong>{confirmation.organizationName && <> · {confirmation.organizationName}</>}</p>}
        </>}
      </section>
    </main>
  }

  if (unavailable) {
    return <main className="dt-centered"><section className="dt-card dt-access-card">
      <p className="dt-brand"><BrandWordmark /></p>
      <p className="dt-kicker">Kursprogramm</p>
      <h1>Kursprogramm nicht verfügbar<span className="dt-dot">.</span></h1>
      <p>Der Verein oder das angefragte Kursprogramm ist nicht freigegeben.</p>
    </section></main>
  }

  return <main className="dt-centered public-courses">
    <section className="dt-card dt-card--lg public-courses__card">
      <p className="dt-brand"><BrandWordmark /></p>
      <p className="dt-kicker">Kursprogramm</p>
      {loading && <p role="status">Kursprogramm wird geladen.</p>}
      {error && <p className="dt-error" role="alert">{error}</p>}
      {message && <p className="dt-success" role="status">{message}</p>}
      {catalog && <>
        <h1>{catalog.organizationName}<span className="dt-dot">.</span></h1>
        <p>Aktuelle Kurse des Vereins. Für Mitglieder gilt der Mitgliederpreis bei Buchung in der Mitglieder-App.</p>
        {catalog.courses.length === 0 ? <p>Derzeit sind keine Kurse veröffentlicht.</p> : <ul className="public-course-list">
          {catalog.courses.map((course) => <li key={course.courseId} className="public-course">
            <div className="public-course__head">
              <div><h2>{course.title}</h2>{course.category && <p className="dt-kicker">{course.category}</p>}</div>
              <div className="public-course__badges">
                {course.isMembersOnly && <span className="dt-badge dt-badge--orange">Nur für Mitglieder</span>}
                <span className={`dt-badge ${course.availableSpots > 0 ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{course.availableSpots > 0 ? `${course.availableSpots} freie Plätze` : 'Ausgebucht'}</span>
              </div>
            </div>
            {course.description && <p>{course.description}</p>}
            <section className="public-course__sessions" aria-labelledby={`course-sessions-${course.courseId}`}>
              <h3 id={`course-sessions-${course.courseId}`}>Termine</h3>
              <div className="dt-table-scroll">
                <table className="dt-table public-course-session-table">
                  <thead><tr><th scope="col">Termin</th><th scope="col">Beginn</th><th scope="col">Ende</th></tr></thead>
                  <tbody>{course.sessions.map((session, index) => <tr key={session.courseSessionId}>
                    <td>{session.title || `Termin ${index + 1}`}</td>
                    <td>{dateTime(session.startsAt)}</td>
                    <td>{dateTime(session.endsAt)}</td>
                  </tr>)}</tbody>
                </table>
              </div>
            </section>
            <dl className="profile-details">
              {course.locationName && <div><dt>Ort</dt><dd>{course.locationName}</dd></div>}
              <div><dt>Mitgliederpreis</dt><dd>{money(course.memberPrice, course.currency)}</dd></div>
              <div><dt>Externenpreis</dt><dd>{money(course.externalPrice, course.currency)}</dd></div>
              <div><dt>Anmeldefrist</dt><dd>{dateTime(course.registrationDeadline)}</dd></div>
              <div><dt>Teilnehmende</dt><dd>mindestens {course.minParticipants}, höchstens {course.maxParticipants}</dd></div>
            </dl>
            {course.isMembersOnly
              ? <p className="dt-muted">Dieser Kurs ist nur für Mitglieder buchbar.{catalog.memberPortalUrl && <> Buchen Sie in der <a href={catalog.memberPortalUrl}>Mitglieder-App</a>.</>}</p>
              : catalog.memberPortalUrl && <p className="dt-muted">Mitglieder buchen zum Mitgliederpreis in der <a href={catalog.memberPortalUrl}>Mitglieder-App</a>.</p>}
            {!course.isRegistrationOpen
              ? <p className="dt-muted">Die Anmeldefrist für diesen Kurs ist abgelaufen.</p>
              : !course.isMembersOnly && <div className="profile-actions"><button className="dt-btn dt-btn--primary" type="button" onClick={() => openBooking(course)}>{bookingCourseId === course.courseId ? 'Anmeldung schließen' : 'Anmelden'}</button></div>}
            {!course.isMembersOnly && bookingCourseId === course.courseId && <form className="dt-form public-course-booking" onSubmit={(event) => void submitEnrollment(event, course)}>
              <h3>Anmeldung zum Externenpreis ({money(course.externalPrice, course.currency)})</h3>
              <p className="dt-muted">Nach dem Absenden erhalten Sie eine E-Mail zur Bestätigung. Der Platz ist eine Stunde reserviert.</p>
              <div className="event-form-grid">
                <label className="dt-field"><span className="dt-field__label">Vorname *</span><input className="dt-input" required maxLength={100} value={values.firstName ?? ''} onChange={(event) => setValues({ ...values, firstName: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Nachname *</span><input className="dt-input" required maxLength={100} value={values.lastName ?? ''} onChange={(event) => setValues({ ...values, lastName: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Firma</span><input className="dt-input" maxLength={200} value={values.companyName ?? ''} onChange={(event) => setValues({ ...values, companyName: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">E-Mail-Adresse *</span><input className="dt-input" type="email" required maxLength={320} value={values.email ?? ''} onChange={(event) => setValues({ ...values, email: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Telefon</span><input className="dt-input" maxLength={100} value={values.phone ?? ''} onChange={(event) => setValues({ ...values, phone: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Straße</span><input className="dt-input" maxLength={500} value={values.street ?? ''} onChange={(event) => setValues({ ...values, street: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Postleitzahl</span><input className="dt-input" maxLength={20} value={values.postalCode ?? ''} onChange={(event) => setValues({ ...values, postalCode: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Ort</span><input className="dt-input" maxLength={200} value={values.city ?? ''} onChange={(event) => setValues({ ...values, city: event.target.value })} /></label>
              </div>
              {course.formFields.map((field) => <label className="dt-field" key={field.key}>
                <span className="dt-field__label">{field.label}{field.required && ' *'}</span>
                {field.type === 'Checkbox' ? <span className="dt-check"><input type="checkbox" required={field.required} checked={answers[course.courseId]?.[field.key] === 'true'} onChange={(event) => setAnswer(course.courseId, field.key, event.target.checked ? 'true' : 'false')} />{field.label}</span>
                  : field.type === 'Textarea' ? <textarea className="dt-input" rows={3} required={field.required} value={answers[course.courseId]?.[field.key] ?? ''} onChange={(event) => setAnswer(course.courseId, field.key, event.target.value)} />
                    : <input className="dt-input" type={field.type === 'Date' ? 'date' : field.type === 'Email' ? 'email' : 'text'} required={field.required} value={answers[course.courseId]?.[field.key] ?? ''} onChange={(event) => setAnswer(course.courseId, field.key, event.target.value)} />}
              </label>)}
              <label className="dt-check"><input type="checkbox" checked={separatePayer} onChange={(event) => setSeparatePayer(event.target.checked)} />Zahlende Person ist nicht die Teilnehmerperson</label>
              {separatePayer && <div className="event-form-grid">
                <label className="dt-field"><span className="dt-field__label">Name der zahlenden Person *</span><input className="dt-input" required maxLength={200} value={values.payerName ?? ''} onChange={(event) => setValues({ ...values, payerName: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">E-Mail der zahlenden Person</span><input className="dt-input" type="email" maxLength={320} value={values.payerEmail ?? ''} onChange={(event) => setValues({ ...values, payerEmail: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Rechnungsadresse der zahlenden Person *</span><input className="dt-input" required maxLength={1000} value={values.payerInvoiceAddress ?? ''} onChange={(event) => setValues({ ...values, payerInvoiceAddress: event.target.value })} /></label>
              </div>}
              <fieldset className="dt-field admin-field-wide"><legend className="dt-field__label">SEPA-Verbindung *</legend>
                <div className="event-form-grid">
                  <label className="dt-field"><span className="dt-field__label">IBAN *</span><input className="dt-input" required maxLength={34} value={values.payerIban ?? ''} onChange={(event) => setValues({ ...values, payerIban: event.target.value })} /></label>
                  <label className="dt-field"><span className="dt-field__label">Kontoinhaber *</span><input className="dt-input" required maxLength={200} value={values.payerAccountHolder ?? ''} onChange={(event) => setValues({ ...values, payerAccountHolder: event.target.value })} /></label>
                  <label className="dt-field"><span className="dt-field__label">BIC (optional)</span><input className="dt-input" maxLength={11} value={values.payerBic ?? ''} onChange={(event) => setValues({ ...values, payerBic: event.target.value })} /></label>
                </div>
                <label className="dt-check"><input type="checkbox" required checked={mandateConsent} onChange={(event) => setMandateConsent(event.target.checked)} />Hiermit erteile ich dem Verein ein SEPA-Lastschriftmandat für die Kursgebühr.</label>
              </fieldset>
              <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}>{busy ? 'Anmeldung wird übermittelt' : 'Kursanmeldung absenden'}</button>
            </form>}
          </li>)}
        </ul>}
      </>}
    </section>
  </main>
}
