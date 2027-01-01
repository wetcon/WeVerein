import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import EmailLogsPanel from './EmailLogsPanel'
import LocationInput from './LocationInput'
import { addHoursLocal, applyEndTimeChange, applyStartTimeChange, formatLocalInput, futureLocal, parseLocalInput, toLocalInput } from './localDateTime'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'
import type { CoursesSection } from './CoursesNavigation'

type Session = { courseSessionId: string; title: string | null; startsAt: string; endsAt: string }
type FormField = { key: string; label: string; type: string; required: boolean }
type Course = {
  courseId: string; title: string; description: string | null; category: string | null
  locationId: string | null; locationName: string | null; memberPrice: number; externalPrice: number
  currency: string; minParticipants: number; maxParticipants: number; registrationDeadline: string
  cancellationFee: number; requiresParticipationProof: boolean; isPublished: boolean; isMembersOnly: boolean
  leaderName: string | null
  sessions: Session[]; leaderAdministratorIds: string[]; leaderNames: string[]; formFields: FormField[]
  confirmedCount: number; waitlistCount: number; createdAt: string; updatedAt: string
}
type Leader = { administratorId: string; name: string; email: string }
type LocationItem = { locationId: string; name: string; isActive: boolean }
type Enrollment = {
  courseEnrollmentId: string; courseId: string; courseTitle: string; memberId: string | null
  participantId: string | null; participantName: string; companyName: string | null; email: string | null
  phone: string | null; address: string | null; status: string; priceAtEnrollment: number
  cancellationFee: number; amountDue: number; currency: string; paymentStatus: string; paidAt: string | null
  payerName: string | null; payerEmail: string | null; payerInvoiceAddress: string | null
  hasPayerMandate: boolean; answers: Record<string, string | null>; createdAt: string
  confirmedAt: string | null; cancelledAt: string | null; offerExpiresAt: string | null
  contactDeletedAt: string | null; waitlistPosition: number | null
}
type Participant = {
  participantId: string; name: string; companyName: string | null; email: string | null; phone: string | null
  address: string | null; contactDeletedAt: string | null
  bookings: { courseEnrollmentId: string; courseId: string; courseTitle: string; status: string; priceAtEnrollment: number; currency: string; paymentStatus: string; createdAt: string }[]
}
type EmbedSettings = { organizationId: string; memberPortalUrl: string | null }
type CoursePaymentItem = {
  courseEnrollmentId: string; courseId: string; courseTitle: string; memberId: string | null
  participantId: string | null; participantName: string; payerName: string; amount: number; currency: string
  included: boolean; skipReason: string | null; paymentStatus: string; mandateReference: string | null
}
type CoursePaymentFile = { paymentFileId: string; fileName: string; transactionCount: number; totalAmount: number; createdAt: string; status: string }
type CoursePaymentRun = {
  coursePaymentRunId: string; status: string; plannedCollectionDate: string | null; createdAt: string
  items: CoursePaymentItem[]; exportBlockers: string[]; paymentFile: CoursePaymentFile | null
}
type CoursePaymentRunSummary = {
  coursePaymentRunId: string; status: string; plannedCollectionDate: string | null; createdAt: string
  itemCount: number; includedCount: number; skippedCount: number; totalAmount: number; paymentFileId: string | null; fileName: string | null
}
type RepeatInterval = 'täglich' | 'wöchentlich' | 'monatlich'
type SessionDraft = {
  courseSessionId?: string; title: string; startsAt: string; endsAt: string; suggestedEndsAt?: string
}
type CourseDraft = {
  courseId?: string; title: string; description: string; category: string; locationName: string
  memberPrice: string; externalPrice: string; currency: string; minParticipants: string; maxParticipants: string
  registrationDeadline: string; cancellationFee: string; requiresParticipationProof: boolean; isPublished: boolean
  isMembersOnly: boolean
  leaderName: string
  repeatCount: string; repeatInterval: RepeatInterval
  sessions: SessionDraft[]
  leaderIds: string[]; formFields: { key: string; label: string; type: string; required: boolean }[]
}
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  permissions: string[]
  busy: boolean
  onLogout: () => void
}

const statusLabels: Record<string, string> = {
  PendingConfirmation: 'E-Mail-Bestätigung offen', Confirmed: 'Bestätigt', Waitlisted: 'Warteliste',
  Offered: 'Platz zu bestätigen', Cancelled: 'Storniert', Open: 'Offen', Included: 'In Datei aufgenommen',
  Paid: 'Bezahlt', Failed: 'Fehlgeschlagen', Draft: 'Vorbereitet', Exported: 'Datei erstellt', Collected: 'Einzug bestätigt',
}
const fieldTypes = ['Text', 'Textarea', 'Checkbox', 'Date', 'Email']
const repeatIntervals: RepeatInterval[] = ['täglich', 'wöchentlich', 'monatlich']

/** Führt eine JSON-API-Anfrage aus und liefert eine verständliche Fehlermeldung. */
async function api<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, {
    credentials: 'same-origin', ...init,
    headers: { ...(init?.body ? { 'Content-Type': 'application/json' } : {}), ...(init?.headers ?? {}) },
  })
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    try {
      const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
      message = Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? message
    } catch { /* Standardmeldung bleibt */ }
    throw new Error(message)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Liest die Wiederholungsanzahl als ganze Zahl von 0 bis 100. */
function parseRepeatCount(value: string) {
  const trimmed = value.trim()
  if (!/^\d+$/.test(trimmed)) return null
  const count = Number(trimmed)
  return count >= 0 && count <= 100 ? count : null
}

/** Verschiebt ein Datum um Kalendertage oder Kalendermonate ab dem Ausgangsdatum. */
function shiftSessionDate(base: Date, step: number, interval: RepeatInterval) {
  if (interval === 'täglich') {
    const result = new Date(base)
    result.setDate(base.getDate() + step)
    return result
  }
  if (interval === 'wöchentlich') {
    const result = new Date(base)
    result.setDate(base.getDate() + step * 7)
    return result
  }
  const monthIndex = base.getMonth() + step
  const year = base.getFullYear() + Math.floor(monthIndex / 12)
  const month = ((monthIndex % 12) + 12) % 12
  const lastDay = new Date(year, month + 1, 0).getDate()
  return new Date(year, month, Math.min(base.getDate(), lastDay), base.getHours(),
    base.getMinutes(), base.getSeconds(), base.getMilliseconds())
}

/** Erzeugt zusätzliche Termine aus dem ersten Termin anhand von Anzahl und Abstand und behält manuell erfasste Termine. */
function repeatSessions(sessions: SessionDraft[], count: number, interval: RepeatInterval) {
  const first = sessions[0]
  const start = parseLocalInput(first.startsAt)
  const end = parseLocalInput(first.endsAt)
  if (!start || !end) return sessions
  const duration = end.getTime() - start.getTime()
  const manual = sessions.slice(1 + count)
  const result: SessionDraft[] = [{ ...first }]
  for (let step = 1; step <= count; step++) {
    const nextStart = shiftSessionDate(start, step, interval)
    result.push({
      title: first.title,
      startsAt: formatLocalInput(nextStart),
      endsAt: formatLocalInput(new Date(nextStart.getTime() + duration)),
    })
  }
  return [...result, ...manual]
}

/** Formatiert einen Zeitpunkt in deutscher Datums- und Zeitdarstellung. */
function displayDateTime(value: string | null) {
  return value ? new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)) : '–'
}

/** Formatiert einen Betrag im Währungsformat. */
function money(value: number, currency = 'EUR') {
  try { return new Intl.NumberFormat('de-DE', { style: 'currency', currency }).format(value) }
  catch { return `${value.toLocaleString('de-DE')} ${currency}` }
}

/** Erzeugt einen leeren Kursentwurf mit einem Standardtermin. */
function emptyDraft(): CourseDraft {
  const start = futureLocal(72)
  const end = addHoursLocal(start, 1)
  return {
    title: '', description: '', category: '', locationName: '', memberPrice: '60', externalPrice: '80', currency: 'EUR',
    minParticipants: '1', maxParticipants: '10', registrationDeadline: futureLocal(48), cancellationFee: '0',
    requiresParticipationProof: true, isPublished: false, isMembersOnly: false, leaderName: '',
    repeatCount: '0', repeatInterval: 'wöchentlich',
    sessions: [{ title: '', startsAt: start, endsAt: end, suggestedEndsAt: end }], leaderIds: [], formFields: [],
  }
}

/** Erzeugt einen Kursentwurf aus einem gespeicherten Kurs. */
function draftFromCourse(course: Course): CourseDraft {
  return {
    courseId: course.courseId, title: course.title, description: course.description ?? '',
    category: course.category ?? '', locationName: course.locationName ?? '', memberPrice: String(course.memberPrice),
    externalPrice: String(course.externalPrice), currency: course.currency,
    minParticipants: String(course.minParticipants), maxParticipants: String(course.maxParticipants),
    registrationDeadline: toLocalInput(course.registrationDeadline), cancellationFee: String(course.cancellationFee),
    requiresParticipationProof: course.requiresParticipationProof, isPublished: course.isPublished,
    isMembersOnly: course.isMembersOnly,
    leaderName: course.leaderName ?? '',
    repeatCount: '0', repeatInterval: 'wöchentlich',
    sessions: course.sessions.map((session) => ({
      courseSessionId: session.courseSessionId, title: session.title ?? '',
      startsAt: toLocalInput(session.startsAt), endsAt: toLocalInput(session.endsAt),
    })),
    leaderIds: course.leaderAdministratorIds,
    formFields: course.formFields.map((field) => ({ key: field.key, label: field.label, type: field.type, required: field.required })),
  }
}

/** Verwaltet das Kursprogramm, Anmeldungen, Teilnehmende, Kursläufe und Email Logs im Adminbereich. */
export default function CoursesPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout,
}: Props) {
  const canWrite = permissions.includes('courses.write')
  const canRead = permissions.includes('courses.read')
  const canFinanceRead = permissions.includes('finance.read')
  const canFinanceWrite = permissions.includes('finance.write')
  const canViewRuns = canRead && (canFinanceRead || canFinanceWrite)
  const canManageRuns = canWrite && canFinanceWrite
  const [section, setSection] = useState<CoursesSection>(() => {
    const value = new URLSearchParams(window.location.search).get('kursabschnitt')
    return value === 'participants' || value === 'runs' || value === 'emailLogs' ? value : 'program'
  })
  const [courses, setCourses] = useState<Course[]>([])
  const [hideEndedCourses, setHideEndedCourses] = useState(true)
  const [leaders, setLeaders] = useState<Leader[]>([])
  const [locations, setLocations] = useState<LocationItem[]>([])
  const [embed, setEmbed] = useState<EmbedSettings | null>(null)
  const [memberPortalUrl, setMemberPortalUrl] = useState('')
  const [embedFilterType, setEmbedFilterType] = useState<'all' | 'category' | 'course'>('all')
  const [embedFilterValue, setEmbedFilterValue] = useState('')
  const [draft, setDraft] = useState<CourseDraft | null>(null)
  const [selectedCourseId, setSelectedCourseId] = useState<string | null>(null)
  const [enrollments, setEnrollments] = useState<Enrollment[]>([])
  const [emailSubject, setEmailSubject] = useState('')
  const [emailBody, setEmailBody] = useState('')
  const [participants, setParticipants] = useState<Participant[]>([])
  const [participantSearch, setParticipantSearch] = useState('')
  const [runs, setRuns] = useState<CoursePaymentRunSummary[]>([])
  const [selectedRun, setSelectedRun] = useState<CoursePaymentRun | null>(null)
  const [newRunDate, setNewRunDate] = useState(() => new Date(Date.now() + 5 * 86_400_000).toISOString().slice(0, 10))
  const [returnTarget, setReturnTarget] = useState<string | null>(null)
  const [returnReason, setReturnReason] = useState('')
  const [confirmation, setConfirmation] = useState<{ title: string; text: string; action: () => Promise<void> } | null>(null)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [loadError, setLoadError] = useState('')

  /** Lädt die für das Konto sichtbaren Kurse und Einstellungen. */
  const loadCourses = useCallback(async () => {
    setLoadError('')
    try {
      const loaded = await api<Course[]>('/api/courses')
      setCourses(loaded)
    } catch (cause) {
      const message = cause instanceof Error ? cause.message : 'Die Kurse konnten nicht geladen werden.'
      if (/keine berechtigung|verboten|forbidden/i.test(message)) setCourses([])
      else setLoadError(message)
    }
  }, [])

  useEffect(() => {
    let active = true
    setLoading(true)
    Promise.all([
      loadCourses(),
      canWrite ? api<Leader[]>('/api/courses/available-leaders').catch(() => []) : Promise.resolve([] as Leader[]),
      api<LocationItem[]>('/api/locations').catch(() => [] as LocationItem[]),
      api<EmbedSettings>('/api/courses/embed-settings').catch(() => null),
    ]).then(([, leaderResult, locationResult, embedResult]) => {
      if (!active) return
      setLeaders(leaderResult)
      setLocations(locationResult)
      if (embedResult) { setEmbed(embedResult); setMemberPortalUrl(embedResult.memberPortalUrl ?? '') }
    }).finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [canWrite, loadCourses])

  /** Wechselt den Kursabschnitt und schreibt ihn in die Adresse. */
  function openSection(next: CoursesSection) {
    setSection(next); setError(''); setNotice('')
    const url = new URL(window.location.href)
    url.searchParams.set('bereich', 'kurse')
    url.searchParams.set('kursabschnitt', next)
    window.history.replaceState(null, '', url)
  }

  /** Öffnet die Anmeldungen eines Kurses. */
  async function openEnrollments(courseId: string) {
    setSelectedCourseId(courseId); setError('')
    try { setEnrollments(await api<Enrollment[]>(`/api/courses/${encodeURIComponent(courseId)}/enrollments`)) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Anmeldungen konnten nicht geladen werden.') }
  }

  /** Erstellt den JSON-Body aus dem Kursentwurf. */
  function buildCoursePayload(value: CourseDraft) {
    return {
      title: value.title, description: value.description, category: value.category || null,
      locationName: value.locationName.trim(), memberPrice: Number(value.memberPrice),
      externalPrice: Number(value.externalPrice), currency: value.currency,
      minParticipants: Number(value.minParticipants), maxParticipants: Number(value.maxParticipants),
      registrationDeadline: new Date(value.registrationDeadline).toISOString(),
      cancellationFee: Number(value.cancellationFee), requiresParticipationProof: value.requiresParticipationProof,
      isPublished: value.isPublished, isMembersOnly: value.isMembersOnly, leaderName: value.leaderName.trim(),
      sessions: value.sessions.map((session) => ({
        courseSessionId: session.courseSessionId ?? null, title: session.title || null,
        startsAt: new Date(session.startsAt).toISOString(), endsAt: new Date(session.endsAt).toISOString(),
      })),
      leaderAdministratorIds: value.leaderIds,
      formFields: value.formFields.map((field) => ({
        key: field.key || null, label: field.label, type: field.type, required: field.required,
      })),
    }
  }

  /** Speichert einen neuen oder geänderten Kurs. */
  async function saveCourse(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    if (parseRepeatCount(draft.repeatCount) === null) {
      setError('Die Anzahl der Terminwiederholungen muss eine ganze Zahl von 0 bis 100 sein.')
      return
    }
    setSaving(true); setError(''); setNotice('')
    try {
      const payload = buildCoursePayload(draft)
      const saved = draft.courseId
        ? await api<Course>(`/api/courses/${encodeURIComponent(draft.courseId)}`, { method: 'PATCH', body: JSON.stringify(payload) })
        : await api<Course>('/api/courses', { method: 'POST', body: JSON.stringify(payload) })
      setDraft(null)
      await loadCourses()
      setNotice(draft.courseId ? 'Der Kurs wurde gespeichert.' : 'Der Kurs wurde angelegt.')
      await openEnrollments(saved.courseId)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Kurs konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  /** Schaltet die Veröffentlichung eines Kurses um. */
  async function togglePublished(course: Course) {
    setError(''); setNotice('')
    try {
      await api<Course>(`/api/courses/${encodeURIComponent(course.courseId)}`, {
        method: 'PATCH', body: JSON.stringify({ isPublished: !course.isPublished }),
      })
      await loadCourses()
      if (selectedCourseId === course.courseId) await openEnrollments(course.courseId)
      setNotice(course.isPublished ? 'Der Kurs wurde zurückgezogen.' : 'Der Kurs wurde veröffentlicht.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Veröffentlichung konnte nicht geändert werden.') }
  }

  /** Speichert den Mitgliederbereich-Link für die Kursansicht. */
  async function saveEmbedSettings() {
    setSaving(true); setError(''); setNotice('')
    try {
      const saved = await api<EmbedSettings>('/api/courses/embed-settings', {
        method: 'PUT', body: JSON.stringify({ memberPortalUrl: memberPortalUrl || null }),
      })
      setEmbed(saved); setMemberPortalUrl(saved.memberPortalUrl ?? '')
      setNotice('Der Link zum Mitgliederbereich wurde gespeichert.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Einstellungen konnten nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  /** Storniert eine Anmeldung nach Bestätigung. */
  function askCancelEnrollment(enrollment: Enrollment) {
    if (!selectedCourseId) return
    setConfirmation({
      title: 'Anmeldung stornieren',
      text: `Die Anmeldung von ${enrollment.participantName} für „${enrollment.courseTitle}“ wird storniert. Der einheitliche Stornobetrag des Kurses wird berücksichtigt.`,
      action: async () => {
        await api<Enrollment>(`/api/courses/${encodeURIComponent(selectedCourseId)}/enrollments/${encodeURIComponent(enrollment.courseEnrollmentId)}/cancel`, { method: 'POST' })
        await openEnrollments(selectedCourseId)
        await loadCourses()
        setNotice('Die Anmeldung wurde storniert.')
      },
    })
  }

  /** Markiert die Kursgebühr einer Anmeldung manuell als bezahlt. */
  async function markPaid(enrollment: Enrollment) {
    if (!selectedCourseId) return
    setSaving(true); setError(''); setNotice('')
    try {
      await api<Enrollment>(`/api/courses/${encodeURIComponent(selectedCourseId)}/enrollments/${encodeURIComponent(enrollment.courseEnrollmentId)}/mark-paid`, { method: 'POST' })
      await openEnrollments(selectedCourseId)
      setNotice('Die Kursgebühr wurde als bezahlt erfasst.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Kursgebühr konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  /** Versendet eine E-Mail an alle bestätigten Teilnehmenden eines Kurses. */
  async function sendCourseEmail(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selectedCourseId) return
    setSaving(true); setError(''); setNotice('')
    try {
      const result = await api<{ recipientCount: number; sentCount: number; failedCount: number }>(
        `/api/courses/${encodeURIComponent(selectedCourseId)}/email`, {
          method: 'POST', body: JSON.stringify({ subject: emailSubject, body: emailBody }),
        })
      setEmailSubject(''); setEmailBody('')
      setNotice(`Nachricht versendet: ${result.sentCount} von ${result.recipientCount} erfolgreich, ${result.failedCount} fehlgeschlagen.`)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Nachricht konnte nicht versendet werden.') }
    finally { setSaving(false) }
  }

  /** Lädt die Teilnehmerdatenbank mit optionalem Suchbegriff. */
  const loadParticipants = useCallback(async (search: string) => {
    setError('')
    try {
      const query = search.trim() ? `?search=${encodeURIComponent(search.trim())}` : ''
      setParticipants(await api<Participant[]>(`/api/course-participants${query}`))
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Teilnehmende konnten nicht geladen werden.') }
  }, [])

  /** Lädt die Kursläufe und hält die Detailauswahl aktuell. */
  const loadRuns = useCallback(async (selectedId?: string | null) => {
    setError('')
    try {
      const list = await api<CoursePaymentRunSummary[]>('/api/course-payment-runs')
      setRuns(list)
      const id = selectedId ?? selectedRun?.coursePaymentRunId ?? list[0]?.coursePaymentRunId
      if (id) setSelectedRun(await api<CoursePaymentRun>(`/api/course-payment-runs/${encodeURIComponent(id)}`))
      else setSelectedRun(null)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Kursläufe konnten nicht geladen werden.') }
  }, [selectedRun?.coursePaymentRunId])

  useEffect(() => {
    if (section === 'participants' && canRead) void loadParticipants('')
    if (section === 'runs' && canViewRuns) void loadRuns(null)
    if (section === 'runs' && !canViewRuns) { setRuns([]); setSelectedRun(null) }
  }, [section, canRead, canViewRuns, loadParticipants, loadRuns])

  /** Öffnet einen Kurslauf mit allen Positionen. */
  async function openRun(runId: string) {
    setError('')
    try { setSelectedRun(await api<CoursePaymentRun>(`/api/course-payment-runs/${encodeURIComponent(runId)}`)) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Kurslauf konnte nicht geladen werden.') }
  }

  /** Legt einen neuen vorbereiteten Kurslauf an. */
  async function createRun(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSaving(true); setError(''); setNotice('')
    try {
      const created = await api<CoursePaymentRun>('/api/course-payment-runs', {
        method: 'POST', body: JSON.stringify({ plannedCollectionDate: newRunDate || null }),
      })
      setSelectedRun(created)
      await loadRuns(created.coursePaymentRunId)
      setNotice('Der Kurslauf wurde vorbereitet.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Kurslauf konnte nicht angelegt werden.') }
    finally { setSaving(false) }
  }

  /** Fordert zur Bestätigung der SEPA-Dateierzeugung auf. */
  function askExportRun(run: CoursePaymentRun) {
    setConfirmation({
      title: 'SEPA-Datei erzeugen',
      text: `Für den Kurslauf werden ${run.items.filter((item) => item.included).length} Kursgebühren in einer Lastschriftdatei zusammengefasst. Bitte bestätigen Sie die Erzeugung.`,
      action: async () => {
        await api<CoursePaymentRun>(`/api/course-payment-runs/${encodeURIComponent(run.coursePaymentRunId)}/export`, {
          method: 'POST', body: JSON.stringify({ confirmed: true }),
        })
        await loadRuns(run.coursePaymentRunId)
        setNotice('Die SEPA-Datei wurde erzeugt.')
      },
    })
  }

  /** Fordert zur Bestätigung des erfolgreichen Kurs-Einzugs auf. */
  function askConfirmCollection(run: CoursePaymentRun) {
    setConfirmation({
      title: 'Einzug bestätigen',
      text: 'Bitte bestätigen Sie, dass alle Beträge des Kurslaufs erfolgreich eingezogen wurden. Die Kursanmeldungen werden als bezahlt markiert.',
      action: async () => {
        await api<CoursePaymentRun>(`/api/course-payment-runs/${encodeURIComponent(run.coursePaymentRunId)}/confirm-collection`, {
          method: 'POST', body: JSON.stringify({ confirmed: true }),
        })
        await loadRuns(run.coursePaymentRunId)
        setNotice('Der Einzug wurde bestätigt.')
      },
    })
  }

  /** Erfasst eine Rückgabe für eine Kursgebühr. */
  async function returnEnrollment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selectedRun || !returnTarget) return
    setSaving(true); setError(''); setNotice('')
    try {
      await api<CoursePaymentRun>(
        `/api/course-payment-runs/${encodeURIComponent(selectedRun.coursePaymentRunId)}/enrollments/${encodeURIComponent(returnTarget)}/return`, {
          method: 'POST', body: JSON.stringify({ reason: returnReason }),
        })
      setReturnTarget(null); setReturnReason('')
      await loadRuns(selectedRun.coursePaymentRunId)
      setNotice('Die Rückgabe wurde erfasst.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Rückgabe konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  const categories = [...new Set(courses.map((course) => course.category).filter((value): value is string => !!value))].sort()
  const now = Date.now()
  const isCourseEnded = (course: Course) => course.sessions.length > 0 &&
    Math.max(...course.sessions.map((session) => new Date(session.endsAt).getTime())) <= now
  const visibleCourses = hideEndedCourses ? courses.filter((course) => !isCourseEnded(course)) : courses
  const endedCourseCount = courses.filter(isCourseEnded).length
  const embedBase = embed ? `${window.location.origin}/?kurse=${encodeURIComponent(embed.organizationId)}` : ''
  const embedUrl = embedBase
    ? embedFilterType === 'category' && embedFilterValue ? `${embedBase}&kategorie=${encodeURIComponent(embedFilterValue)}`
      : embedFilterType === 'course' && embedFilterValue ? `${embedBase}&kurs=${encodeURIComponent(embedFilterValue)}` : embedBase
    : ''
  const iframeCode = embedUrl ? `<iframe src="${embedUrl}" title="Kursprogramm" style="width:100%;min-height:600px;border:0"></iframe>` : ''
  const selectedCourse = courses.find((course) => course.courseId === selectedCourseId)
  const repeatCountValid = draft === null || parseRepeatCount(draft.repeatCount) !== null

  if (!loading && !canRead && !canWrite && courses.length === 0) {
    return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header>
      <div className="dt-content"><section className="dt-card"><p role="alert">Keine Berechtigung für den Bereich Kurse.</p></section></div></main></div>
  }

  return <div className="dt-app">
    <AppSidebar email={email} organizationName={organizationName} organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError} permissions={permissions} busy={busy} onLogout={onLogout}
      onNavigateMembers={() => window.location.assign('/?bereich=mitglieder')}
      onNavigateContacts={() => window.location.assign('/?bereich=adressen')}
      onNavigateCommunication={(value: CommunicationSection) => window.location.assign(`/?bereich=kommunikation&abschnitt=${value}`)}
      onNavigateEvents={() => window.location.assign('/?bereich=termine')}
      onNavigateMeetings={() => window.location.assign('/?bereich=sitzungen')}
      onNavigateContributions={() => window.location.assign('/?bereich=beitraege')}
      onNavigateContributionRuns={() => window.location.assign('/?bereich=sepa-laeufe')}
      onNavigateGroups={() => window.location.assign('/?bereich=gruppen')}
      onNavigateAdministration={(value: AdministrationSection) => window.location.assign(`/?bereich=administration&abschnitt=${value}`)}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Kurse</p><h1>{section === 'program' ? 'Kursprogramm' : section === 'participants' ? 'Teilnehmer' : section === 'runs' ? 'Kursläufe' : 'Email Logs'}<span className="dt-dot">.</span></h1></div>
        {section === 'program' && canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => { setDraft(emptyDraft()); setError(''); setNotice('') }}>Kurs anlegen</button>}
      </header>
      <div className="dt-content">
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {error && <p className="dt-error" role="alert">{error}</p>}
        {loadError && <p className="dt-error" role="alert">{loadError}</p>}
        {section !== 'program' && <nav className="member-app__subnav" aria-label="Kursbereiche">
          {(['program', 'participants', 'runs', 'emailLogs'] as CoursesSection[]).filter((item) =>
            item === 'program' || (canRead && (item !== 'runs' || canFinanceRead || canFinanceWrite))).map((item) => (
            <button key={item} type="button" className={`dt-btn ${section === item ? 'dt-btn--primary' : 'dt-btn--secondary'}`}
              aria-current={section === item ? 'page' : undefined} onClick={() => openSection(item)}>
              {item === 'program' ? 'Kursprogramm' : item === 'participants' ? 'Teilnehmer' : item === 'runs' ? 'Kursläufe' : 'Email Logs'}
            </button>
          ))}
        </nav>}

        {section === 'program' && <>
          {draft && canWrite && <section className="dt-card course-editor" aria-label="Kurs bearbeiten">
            <h2>{draft.courseId ? 'Kurs bearbeiten' : 'Kurs anlegen'}</h2>
            <form className="dt-form admin-form" onSubmit={(event) => void saveCourse(event)}>
              <label className="dt-field"><span className="dt-field__label">Titel *</span><input className="dt-input" required maxLength={200} value={draft.title} onChange={(event) => setDraft({ ...draft, title: event.target.value })} /></label>
              <div className="event-form-grid">
                <label className="dt-field"><span className="dt-field__label">Kategorie</span><input className="dt-input" maxLength={100} value={draft.category} onChange={(event) => setDraft({ ...draft, category: event.target.value })} /></label>
                <div className="dt-field">
                  <label className="dt-field__label" htmlFor="course-location">Ort</label>
                  <LocationInput id="course-location" value={draft.locationName} locations={locations} onChange={(value) => setDraft({ ...draft, locationName: value })} />
                  <span className="dt-field__note">Vorschläge aus der zentralen Ortsverwaltung; eigene Eingabe möglich.</span>
                </div>
                <label className="dt-field"><span className="dt-field__label">Mitgliederpreis *</span><input className="dt-input" type="number" min="0" step="0.01" required value={draft.memberPrice} onChange={(event) => setDraft({ ...draft, memberPrice: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Externenpreis *</span><input className="dt-input" type="number" min="0" step="0.01" required value={draft.externalPrice} onChange={(event) => setDraft({ ...draft, externalPrice: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Währung</span><input className="dt-input" maxLength={3} required value={draft.currency} onChange={(event) => setDraft({ ...draft, currency: event.target.value.toUpperCase() })} /></label>
                <label className="dt-field"><span className="dt-field__label">Mindestteilnehmerzahl</span><input className="dt-input" type="number" min="0" required value={draft.minParticipants} onChange={(event) => setDraft({ ...draft, minParticipants: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Höchstteilnehmerzahl *</span><input className="dt-input" type="number" min="1" required value={draft.maxParticipants} onChange={(event) => setDraft({ ...draft, maxParticipants: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Anmeldefrist *</span><input className="dt-input" type="datetime-local" required value={draft.registrationDeadline} onChange={(event) => setDraft({ ...draft, registrationDeadline: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Stornobetrag je Kurs</span><input className="dt-input" type="number" min="0" step="0.01" value={draft.cancellationFee} onChange={(event) => setDraft({ ...draft, cancellationFee: event.target.value })} /></label>
              </div>
              <label className="dt-field"><span className="dt-field__label">Beschreibung</span><textarea className="dt-input" rows={3} maxLength={5000} value={draft.description} onChange={(event) => setDraft({ ...draft, description: event.target.value })} /></label>
              <label className="dt-check"><input type="checkbox" checked={draft.requiresParticipationProof} onChange={(event) => setDraft({ ...draft, requiresParticipationProof: event.target.checked })} />Teilnahmenachweis erforderlich (Name nach Kursende aufbewahren)</label>
              <label className="dt-check"><input type="checkbox" checked={draft.isMembersOnly} onChange={(event) => setDraft({ ...draft, isMembersOnly: event.target.checked })} />Nur für Mitglieder buchbar</label>
              <label className="dt-check"><input type="checkbox" checked={draft.isPublished} onChange={(event) => setDraft({ ...draft, isPublished: event.target.checked })} />Kurs veröffentlichen</label>
              <div className="event-form-grid">
                <div className={`dt-field${repeatCountValid ? '' : ' is-error'}`}>
                  <label className="dt-field__label" htmlFor="course-repeat-count">Anzahl der Terminwiederholungen</label>
                  <input id="course-repeat-count" className={`dt-input${repeatCountValid ? '' : ' is-error'}`} type="number" min="0" max="100" step="1"
                    value={draft.repeatCount} aria-invalid={!repeatCountValid}
                    aria-describedby={!repeatCountValid ? 'course-repeat-count-error' : undefined}
                    onChange={(event) => {
                      const repeatCount = event.target.value
                      const parsed = parseRepeatCount(repeatCount)
                      setDraft({
                        ...draft, repeatCount,
                        sessions: parsed === null ? draft.sessions : repeatSessions(draft.sessions, parsed, draft.repeatInterval),
                      })
                    }} />
                  {!repeatCountValid && <span className="dt-field__error" id="course-repeat-count-error" role="alert">Die Anzahl der Terminwiederholungen muss eine ganze Zahl von 0 bis 100 sein.</span>}
                </div>
                <label className="dt-field"><span className="dt-field__label">Abstand</span><select className="dt-select" value={draft.repeatInterval} onChange={(event) => {
                  const repeatInterval = event.target.value as RepeatInterval
                  const parsed = parseRepeatCount(draft.repeatCount)
                  setDraft({
                    ...draft, repeatInterval,
                    sessions: parsed === null ? draft.sessions : repeatSessions(draft.sessions, parsed, repeatInterval),
                  })
                }}>{repeatIntervals.map((interval) => <option key={interval} value={interval}>{interval}</option>)}</select></label>
              </div>
              <fieldset className="dt-field admin-field-wide"><legend className="dt-field__label">Kurstermine *</legend>
                {draft.sessions.map((session, index) => <div className="course-session-row" key={session.courseSessionId ?? index}>
                  <label className="dt-field"><span className="dt-field__label">Termin {index + 1} Titel</span><input className="dt-input" maxLength={200} value={session.title} onChange={(event) => setDraft({ ...draft, sessions: draft.sessions.map((item, itemIndex) => itemIndex === index ? { ...item, title: event.target.value } : item) })} /></label>
                  <label className="dt-field"><span className="dt-field__label">Beginn</span><input className="dt-input" type="datetime-local" required value={session.startsAt} onChange={(event) => {
                    const next = applyStartTimeChange({ startsAtLocal: session.startsAt, endsAtLocal: session.endsAt, suggestedEndsAtLocal: session.suggestedEndsAt }, event.target.value)
                    setDraft({ ...draft, sessions: draft.sessions.map((item, itemIndex) => itemIndex === index ? { ...item, startsAt: next.startsAtLocal, endsAt: next.endsAtLocal, suggestedEndsAt: next.suggestedEndsAtLocal } : item) })
                  }} /></label>
                  <label className="dt-field"><span className="dt-field__label">Ende</span><input className="dt-input" type="datetime-local" required value={session.endsAt} onChange={(event) => {
                    const next = applyEndTimeChange({ startsAtLocal: session.startsAt, endsAtLocal: session.endsAt, suggestedEndsAtLocal: session.suggestedEndsAt }, event.target.value)
                    setDraft({ ...draft, sessions: draft.sessions.map((item, itemIndex) => itemIndex === index ? { ...item, endsAt: next.endsAtLocal, suggestedEndsAt: next.suggestedEndsAtLocal } : item) })
                  }} /></label>
                  {draft.sessions.length > 1 && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDraft({ ...draft, sessions: draft.sessions.filter((_, itemIndex) => itemIndex !== index) })}>Termin entfernen</button>}
                </div>)}
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { const startsAt = futureLocal(72); const endsAt = addHoursLocal(startsAt, 1); setDraft({ ...draft, sessions: [...draft.sessions, { title: '', startsAt, endsAt, suggestedEndsAt: endsAt }] }) }}>Termin hinzufügen</button>
              </fieldset>
              <label className="dt-field admin-field-wide"><span className="dt-field__label">Kursleitung</span><input className="dt-input" maxLength={200} placeholder="Frei wählbarer Name" value={draft.leaderName} onChange={(event) => setDraft({ ...draft, leaderName: event.target.value })} /></label>
              <fieldset className="dt-field admin-field-wide"><legend className="dt-field__label">Kursleitung aus der Datenbank</legend>
                <p className="dt-field__note">Nur aktive Konten mit Kurs-Leserecht werden angeboten.</p>
                {leaders.length === 0 ? <p className="dt-muted">Keine aktiven Administrationskonten mit Kurs-Leserecht verfügbar.</p> : leaders.map((leader) => <label className="dt-check" key={leader.administratorId}>
                  <input type="checkbox" checked={draft.leaderIds.includes(leader.administratorId)}
                    onChange={(event) => setDraft({ ...draft, leaderIds: event.target.checked ? [...draft.leaderIds, leader.administratorId] : draft.leaderIds.filter((id) => id !== leader.administratorId) })} />
                  {leader.name} ({leader.email})
                </label>)}
              </fieldset>
              <fieldset className="dt-field admin-field-wide"><legend className="dt-field__label">Zusatzfragen im Anmeldeformular</legend>
                {draft.formFields.map((field, index) => <div className="course-field-row" key={`field-${index}`}>
                  <label className="dt-field"><span className="dt-field__label">Bezeichnung</span><input className="dt-input" required maxLength={200} value={field.label} onChange={(event) => setDraft({ ...draft, formFields: draft.formFields.map((item, itemIndex) => itemIndex === index ? { ...item, label: event.target.value } : item) })} /></label>
                  <label className="dt-field"><span className="dt-field__label">Typ</span><select className="dt-select" value={field.type} onChange={(event) => setDraft({ ...draft, formFields: draft.formFields.map((item, itemIndex) => itemIndex === index ? { ...item, type: event.target.value } : item) })}>{fieldTypes.map((type) => <option key={type} value={type}>{type}</option>)}</select></label>
                  <label className="dt-check"><input type="checkbox" checked={field.required} onChange={(event) => setDraft({ ...draft, formFields: draft.formFields.map((item, itemIndex) => itemIndex === index ? { ...item, required: event.target.checked } : item) })} />Pflicht</label>
                  <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDraft({ ...draft, formFields: draft.formFields.filter((_, itemIndex) => itemIndex !== index) })}>Frage entfernen</button>
                </div>)}
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDraft({ ...draft, formFields: [...draft.formFields, { key: '', label: '', type: 'Text', required: false }] })}>Frage hinzufügen</button>
              </fieldset>
              <div className="admin-form-actions">
                <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{saving ? 'Speichern läuft' : draft.courseId ? 'Kurs speichern' : 'Kurs anlegen'}</button>
                <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => { setDraft(null); setError('') }}>Abbrechen</button>
              </div>
            </form>
          </section>}

          <section className="dt-tablecard" aria-label="Kursprogramm">
            <div className="dt-tablecard__head">
              <span>{visibleCourses.length} Kurse{hideEndedCourses && endedCourseCount > 0 ? ` · ${endedCourseCount} beendete ausgeblendet` : ''}</span>
              <label className="dt-check"><input type="checkbox" checked={hideEndedCourses} onChange={(event) => setHideEndedCourses(event.target.checked)} />Beendete Kurse ausblenden</label>
            </div>
            {loading ? <p role="status">Kurse werden geladen.</p> : visibleCourses.length === 0 ? <p className="dt-muted">{courses.length === 0 ? 'Keine Kurse vorhanden.' : 'Keine Kurse mit den aktuellen Filtern gefunden.'}</p> : <div className="dt-table-scroll"><table className="dt-table">
              <thead><tr><th>Titel</th><th>Kategorie</th><th>Termine</th><th>Mitgliederpreis</th><th>Externenpreis</th><th>Plätze</th><th>Status</th><th>Aktionen</th></tr></thead>
              <tbody>{visibleCourses.map((course) => <tr key={course.courseId}>
                <td className="dt-cell-strong">{course.title}{course.leaderNames.length > 0 && <span className="dt-muted"> · Leitung: {course.leaderNames.join(', ')}</span>}</td>
                <td>{course.category ?? '–'}</td>
                <td>{course.sessions.length} Termine<br /><span className="dt-muted">{displayDateTime(course.sessions[0]?.startsAt ?? null)}</span></td>
                <td>{money(course.memberPrice, course.currency)}</td>
                <td>{money(course.externalPrice, course.currency)}</td>
                <td>{course.confirmedCount} / {course.maxParticipants}{course.waitlistCount > 0 && <span className="dt-muted"> · {course.waitlistCount} Warteliste</span>}</td>
                <td><span className={`dt-badge ${course.isPublished ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{course.isPublished ? 'Veröffentlicht' : 'Entwurf'}</span>{course.isMembersOnly && <> <span className="dt-badge dt-badge--orange">Nur für Mitglieder</span></>}</td>
                <td className="member-table-actions">
                  <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void openEnrollments(course.courseId)}>Anmeldungen</button>
                  {canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setDraft(draftFromCourse(course)); setError(''); setNotice('') }}>Bearbeiten</button>}
                  {canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void togglePublished(course)}>{course.isPublished ? 'Zurückziehen' : 'Veröffentlichen'}</button>}
                </td>
              </tr>)}</tbody>
            </table></div>}
          </section>

          {selectedCourse && <section className="dt-card" aria-label={`Anmeldungen für ${selectedCourse.title}`}>
            <h2>Anmeldungen: {selectedCourse.title}</h2>
            <div className="profile-actions">
              <a className="dt-btn dt-btn--secondary" href={`/api/courses/${encodeURIComponent(selectedCourse.courseId)}/export`}>Teilnehmerliste exportieren</a>
              <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void openEnrollments(selectedCourse.courseId)}>Neu laden</button>
            </div>
            {enrollments.length === 0 ? <p className="dt-muted">Keine Anmeldungen vorhanden.</p> : <div className="dt-table-scroll"><table className="dt-table">
              <thead><tr><th>Teilnehmer</th><th>Kontakt</th><th>Zahler</th><th>Preis</th><th>Status</th><th>Zahlung</th><th>Angemeldet</th><th>Aktionen</th></tr></thead>
              <tbody>{enrollments.map((enrollment) => <tr key={enrollment.courseEnrollmentId}>
                <td className="dt-cell-strong">{enrollment.participantName}{enrollment.companyName && <span className="dt-muted"> · {enrollment.companyName}</span>}{enrollment.memberId && <span className="dt-muted"> · Mitglied</span>}{enrollment.waitlistPosition && <span className="dt-muted"> · Warteliste {enrollment.waitlistPosition}</span>}</td>
                <td>{enrollment.contactDeletedAt ? `Kontaktdaten gelöscht am ${displayDateTime(enrollment.contactDeletedAt)}` : <>{enrollment.email ?? '–'}<br /><span className="dt-muted">{enrollment.phone ?? ''} {enrollment.address ?? ''}</span></>}</td>
                <td>{enrollment.payerName ?? '–'}{enrollment.payerEmail && <><br /><span className="dt-muted">{enrollment.payerEmail}</span></>}{enrollment.payerInvoiceAddress && <><br /><span className="dt-muted">{enrollment.payerInvoiceAddress}</span></>}{enrollment.hasPayerMandate && <><br /><span className="dt-badge dt-badge--green">SEPA</span></>}</td>
                <td>{money(enrollment.amountDue, enrollment.currency)}{enrollment.status === 'Cancelled' && enrollment.cancellationFee > 0 && <span className="dt-muted"> (Storno)</span>}</td>
                <td><span className={`dt-badge ${enrollment.status === 'Confirmed' ? 'dt-badge--green' : enrollment.status === 'Offered' || enrollment.status === 'Waitlisted' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{statusLabels[enrollment.status] ?? enrollment.status}</span>{enrollment.offerExpiresAt && <><br /><span className="dt-muted">bis {displayDateTime(enrollment.offerExpiresAt)}</span></>}</td>
                <td><span className={`dt-badge ${enrollment.paymentStatus === 'Paid' ? 'dt-badge--green' : enrollment.paymentStatus === 'Open' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{statusLabels[enrollment.paymentStatus] ?? enrollment.paymentStatus}</span></td>
                <td>{displayDateTime(enrollment.createdAt)}</td>
                <td className="member-table-actions">
                  {canWrite && enrollment.status !== 'Cancelled' && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => askCancelEnrollment(enrollment)}>Stornieren</button>}
                  {canWrite && (enrollment.status === 'Confirmed' || (enrollment.status === 'Cancelled' && enrollment.cancellationFee > 0)) && enrollment.paymentStatus !== 'Paid' && <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => void markPaid(enrollment)}>Als bezahlt erfassen</button>}
                </td>
              </tr>)}</tbody>
            </table></div>}
            {Object.keys(enrollments[0]?.answers ?? {}).length > 0 && <p className="dt-muted">Zusatzantworten sind in der Teilnehmerliste und im CSV-Export enthalten.</p>}
            {canWrite && <form className="dt-form" onSubmit={(event) => void sendCourseEmail(event)}>
              <h3>E-Mail an alle Teilnehmenden</h3>
              <label className="dt-field"><span className="dt-field__label">Betreff</span><input className="dt-input" required maxLength={500} value={emailSubject} onChange={(event) => setEmailSubject(event.target.value)} /></label>
              <label className="dt-field"><span className="dt-field__label">Nachricht</span><textarea className="dt-input" rows={4} required maxLength={5000} value={emailBody} onChange={(event) => setEmailBody(event.target.value)} /></label>
              <div className="profile-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>E-Mail senden</button></div>
            </form>}
          </section>}

          {embed && <section className="dt-card course-embed" aria-label="Einbettung der Kursansicht">
            <h2>Einbettbare Kursansicht</h2>
            <p>Die öffentliche Kursansicht ist unter der normalen Dienstadresse erreichbar und kann als Link oder iframe in eine Vereinswebseite eingebettet werden. Es werden nur Kursdaten, Preise und freie Plätze angezeigt.</p>
            <form className="dt-form" onSubmit={(event) => { event.preventDefault(); void saveEmbedSettings() }}>
              <label className="dt-field"><span className="dt-field__label">Link zum Mitgliederbereich</span>
                <input className="dt-input" type="url" placeholder="https://verein.example/?mitgliederbereich=1" value={memberPortalUrl} disabled={!canWrite} onChange={(event) => setMemberPortalUrl(event.target.value)} />
              </label>
              {canWrite && <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="submit" disabled={saving}>Link speichern</button></div>}
            </form>
            <div className="event-form-grid">
              <label className="dt-field"><span className="dt-field__label">Filter der Einbettung</span><select className="dt-select" value={embedFilterType} onChange={(event) => { setEmbedFilterType(event.target.value as 'all' | 'category' | 'course'); setEmbedFilterValue('') }}>
                <option value="all">Alle Kurse</option><option value="category">Nur eine Kategorie</option><option value="course">Nur ein Einzelkurs</option>
              </select></label>
              {embedFilterType === 'category' && <label className="dt-field"><span className="dt-field__label">Kategorie</span><select className="dt-select" value={embedFilterValue} onChange={(event) => setEmbedFilterValue(event.target.value)}>
                <option value="">Kategorie wählen</option>{categories.map((category) => <option key={category} value={category}>{category}</option>)}
              </select></label>}
              {embedFilterType === 'course' && <label className="dt-field"><span className="dt-field__label">Kurs</span><select className="dt-select" value={embedFilterValue} onChange={(event) => setEmbedFilterValue(event.target.value)}>
                <option value="">Kurs wählen</option>{visibleCourses.map((course) => <option key={course.courseId} value={course.courseId}>{course.title}</option>)}
              </select></label>}
            </div>
            <label className="dt-field"><span className="dt-field__label">Direktlink</span><input className="dt-input" readOnly value={embedUrl} aria-label="Direktlink zur Kursansicht" /></label>
            <label className="dt-field"><span className="dt-field__label">iframe-Einbettungscode</span><textarea className="dt-input" readOnly rows={3} value={iframeCode} aria-label="iframe-Einbettungscode" /></label>
          </section>}
        </>}

        {section === 'participants' && canRead && <section className="dt-card" aria-label="Teilnehmerdatenbank">
          <h2>Teilnehmerdatenbank</h2>
          <form className="dt-form member-search" onSubmit={(event) => { event.preventDefault(); void loadParticipants(participantSearch) }}>
            <label className="dt-field"><span className="dt-field__label">Teilnehmende durchsuchen</span><input className="dt-input" value={participantSearch} onChange={(event) => setParticipantSearch(event.target.value)} /></label>
            <button className="dt-btn dt-btn--secondary" type="submit">Suchen</button>
          </form>
          {participants.length === 0 ? <p className="dt-muted">Keine Teilnehmenden gefunden.</p> : <ul className="member-portal-list">
            {participants.map((participant) => <li key={participant.participantId} className="member-portal-item">
              <strong>{participant.name}</strong>
              {participant.companyName && <span>{participant.companyName}</span>}
              {participant.contactDeletedAt ? <span>Kontaktdaten gelöscht am {displayDateTime(participant.contactDeletedAt)}</span>
                : <span>{[participant.email, participant.phone, participant.address].filter(Boolean).join(' · ') || 'Keine Kontaktdaten'}</span>}
              {participant.bookings.length > 0 && <ul>{participant.bookings.map((booking) => <li key={booking.courseEnrollmentId}>
                {booking.courseTitle} · {statusLabels[booking.status] ?? booking.status} · {money(booking.priceAtEnrollment, booking.currency)} · {statusLabels[booking.paymentStatus] ?? booking.paymentStatus} · {displayDateTime(booking.createdAt)}
              </li>)}</ul>}
            </li>)}
          </ul>}
        </section>}

        {section === 'runs' && canRead && !canViewRuns && <section className="dt-card" aria-label="Kursläufe">
          <p role="alert">Für die Anzeige der Kursläufe ist das Recht Finanzen lesen oder Finanzen bearbeiten erforderlich.</p>
        </section>}

        {section === 'runs' && canViewRuns && <>
          {canManageRuns && <section className="dt-card" aria-label="Kurslauf anlegen">
            <h2>Kurslauf vorbereiten</h2>
            <p>Ein Kurslauf bündelt die offenen Gebühren aller bestätigten Kursanmeldungen. Mitglieder verwenden ihre hinterlegte Bankverbindung und ihr SEPA-Mandat; Externe haben ihre SEPA-Verbindung bei der Buchung angegeben.</p>
            <form className="dt-form member-search" onSubmit={(event) => void createRun(event)}>
              <label className="dt-field"><span className="dt-field__label">Geplantes Einzugsdatum</span><input className="dt-input" type="date" required value={newRunDate} onChange={(event) => setNewRunDate(event.target.value)} /></label>
              <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Kurslauf anlegen</button>
            </form>
          </section>}
          <section className="dt-tablecard" aria-label="Kursläufe">
            <div className="dt-tablecard__head"><span>{runs.length} Kursläufe</span></div>
            {runs.length === 0 ? <p className="dt-muted">Keine Kursläufe vorhanden.</p> : <div className="dt-table-scroll"><table className="dt-table">
              <thead><tr><th>Einzugsdatum</th><th>Status</th><th>Positionen</th><th>Summe</th><th>Datei</th><th>Aktionen</th></tr></thead>
              <tbody>{runs.map((run) => <tr key={run.coursePaymentRunId}>
                <td>{run.plannedCollectionDate ? new Intl.DateTimeFormat('de-DE').format(new Date(`${run.plannedCollectionDate}T00:00:00`)) : '–'}</td>
                <td><span className={`dt-badge ${run.status === 'Collected' ? 'dt-badge--green' : run.status === 'Exported' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{statusLabels[run.status] ?? run.status}</span></td>
                <td>{run.includedCount} enthalten · {run.skippedCount} übersprungen</td>
                <td>{money(run.totalAmount)}</td>
                <td>{run.fileName ?? '–'}</td>
                <td><button className="dt-btn dt-btn--secondary" type="button" onClick={() => void openRun(run.coursePaymentRunId)}>Öffnen</button></td>
              </tr>)}</tbody>
            </table></div>}
          </section>
          {selectedRun && <section className="dt-card" aria-label="Kurslaufdetails">
            <h2>Kurslauf vom {displayDateTime(selectedRun.createdAt)}</h2>
            <p>Status: <strong>{statusLabels[selectedRun.status] ?? selectedRun.status}</strong> · Geplantes Einzugsdatum: {selectedRun.plannedCollectionDate ? new Intl.DateTimeFormat('de-DE').format(new Date(`${selectedRun.plannedCollectionDate}T00:00:00`)) : '–'}</p>
            {selectedRun.exportBlockers.length > 0 && selectedRun.status === 'Draft' && <div className="dt-error" role="alert">Vor dem Export zu klären: {selectedRun.exportBlockers.join(' ')}</div>}
            {!canFinanceWrite && <p className="dt-muted">Für das Anlegen, Erzeugen, Bestätigen, Zurückgeben oder Löschen von Kursläufen ist das Recht Finanzen bearbeiten erforderlich.</p>}
            <div className="profile-actions">
              {canManageRuns && selectedRun.status === 'Draft' && <button className="dt-btn dt-btn--primary" type="button" disabled={saving || selectedRun.exportBlockers.length > 0} onClick={() => askExportRun(selectedRun)}>SEPA-Datei erzeugen</button>}
              {canManageRuns && selectedRun.status === 'Exported' && <button className="dt-btn dt-btn--primary" type="button" disabled={saving} onClick={() => askConfirmCollection(selectedRun)}>Einzug bestätigen</button>}
              {selectedRun.paymentFile && canFinanceRead && <a className="dt-btn dt-btn--secondary" href={`/api/payment-files/${encodeURIComponent(selectedRun.paymentFile.paymentFileId)}/download`}>SEPA-Datei herunterladen</a>}
              {canManageRuns && selectedRun.status === 'Draft' && <button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => setConfirmation({
                title: 'Kurslauf löschen',
                text: 'Der vorbereitete Kurslauf wird gelöscht. Die offenen Kursgebühren bleiben erhalten.',
                action: async () => { await api<void>(`/api/course-payment-runs/${encodeURIComponent(selectedRun.coursePaymentRunId)}`, { method: 'DELETE' }); setSelectedRun(null); await loadRuns(null); setNotice('Der Kurslauf wurde gelöscht.') },
              })}>Kurslauf löschen</button>}
            </div>
            {selectedRun.paymentFile && <p className="dt-muted">Datei: {selectedRun.paymentFile.fileName} · {selectedRun.paymentFile.transactionCount} Transaktionen · {money(selectedRun.paymentFile.totalAmount)}</p>}
            <div className="dt-table-scroll"><table className="dt-table">
              <thead><tr><th>Kurs</th><th>Teilnehmer</th><th>Zahler</th><th>Betrag</th><th>Enthalten</th><th>Zahlungsstatus</th><th>Aktionen</th></tr></thead>
              <tbody>{selectedRun.items.map((item) => <tr key={item.courseEnrollmentId}>
                <td>{item.courseTitle}</td><td>{item.participantName}</td><td>{item.payerName}{item.mandateReference && <><br /><span className="dt-muted">Mandat {item.mandateReference}</span></>}</td>
                <td>{money(item.amount)}</td><td>{item.included ? 'Ja' : `Nein – ${item.skipReason ?? 'nicht einziehbar'}`}</td>
                <td>{statusLabels[item.paymentStatus] ?? item.paymentStatus}</td>
                <td>{canManageRuns && (item.paymentStatus === 'Included' || item.paymentStatus === 'Paid') && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setReturnTarget(item.courseEnrollmentId); setReturnReason('') }}>Rückgabe</button>}</td>
              </tr>)}</tbody>
            </table></div>
            {returnTarget && canManageRuns && <form className="dt-form" onSubmit={(event) => void returnEnrollment(event)}>
              <h3>Rückgabe erfassen</h3>
              <label className="dt-field"><span className="dt-field__label">Grund *</span><input className="dt-input" required maxLength={500} value={returnReason} onChange={(event) => setReturnReason(event.target.value)} /></label>
              <div className="profile-actions">
                <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Rückgabe speichern</button>
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setReturnTarget(null)}>Abbrechen</button>
              </div>
            </form>}
          </section>}
        </>}

        {section === 'emailLogs' && canRead && <EmailLogsPanel module="courses" canRead={canRead} />}
      </div>
    </main>

    {confirmation && <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) setConfirmation(null) }}>
      <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="course-confirm-title">
        <header className="dt-modal__head"><h2 id="course-confirm-title">{confirmation.title}<span className="dt-dot">.</span></h2>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" onClick={() => setConfirmation(null)}>×</button></header>
        <div className="dt-modal__body"><p>{confirmation.text}</p>
          {error && <p className="dt-error" role="alert">{error}</p>}
        </div>
        <footer className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setConfirmation(null)}>Abbrechen</button>
          <button className="dt-btn dt-btn--primary" type="button" disabled={saving} onClick={() => {
            const action = confirmation.action
            setSaving(true); setError('')
            action().then(() => setConfirmation(null))
              .catch((cause: unknown) => setError(cause instanceof Error ? cause.message : 'Die Aktion ist fehlgeschlagen.'))
              .finally(() => setSaving(false))
          }}>{saving ? 'Aktion läuft' : 'Bestätigen'}</button>
        </footer>
      </section>
    </div>}
  </div>
}
