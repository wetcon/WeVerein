import { useEffect, useEffectEvent, useRef, useState } from 'react'
import type { ChangeEvent, FormEvent } from 'react'
import { isValidIban, normalizeIban } from './iban'
import AppHeader from './AppHeader'
import BrandWordmark from './BrandWordmark'
import NavigationIcon from './NavigationIcon'
import { InstallAppButton } from './Pwa'
import MemberChat, { type Room } from './MemberChat'
import LoginOrganization from './LoginOrganization'
import PasswordReset from './PasswordReset'
import MemberForum from './MemberForum'
import MemberFiles from './MemberFiles'
import MemberNotifications, { NoticeBell, type NotificationSettings, syncPushDevice } from './MemberNotifications'
import { notifications } from './notificationApi'
import { exchangeRequest, portalDatePart, portalDateTime, portalError } from './memberPortalFormat'
import { MEMBER_APP_HELP_URL } from './help'
import { MemberInitials, MemberRow, MemberSheet } from './MemberPortalUi'
import { MemberMembershipCard, MemberMembershipCardCheck } from './MembershipCard'
import { type PortalTab, type PortalView, useMemberRoute } from './memberRoute'
import { requestTypeLabels } from './memberRequestLabels'
import PollResults, { type PollResult } from './PollResults'
import EventsCalendar from './EventsCalendar'
import CalendarSubscriptions from './CalendarSubscriptions'
import { calendarPeriod, overlaps, startOfZonedDay, zonedInput } from './eventCalendarTime'
import type { CalendarView } from './eventCalendarTime'

type Access = { email: string; status: 'InvitationRequired' | 'Invited' | 'Active' | 'Blocked' }
type Dependent = { name: string }
type ContributionOverview = { payerName: string | null; legacyExternalPayer: boolean; timeZone?: string; organizationName?: string; dependents: Dependent[]; contributions: { name: string; validFrom: string; validUntil: string | null }[] }
type PortalEvent = {
  cancelledAt?: string
  cancellationReason?: string
  eventId: string
  title: string
  description: string | null
  startsAt: string
  endsAt: string
  locationName: string | null
  locationAddress: string | null
  capacity: number | null
  confirmedCount: number
  declinedCount: number
  visibility: string
  myStatus: string | null
  source: string
}
type PortalMeeting = {
  meetingId: string
  title: string
  startsAt: string
  endsAt: string
  locationName: string | null
  agenda: string[]
  agendaItems?: { agendaItemId: string; title: string; sortOrder: number; minutes: string | null }[]
  minutes: string | null
  publishedAt: string | null
  videoMeetingUrl?: string | null
  resolutions: { resolutionId: string; agendaItemId?: string | null; text: string; result: string; decidedAt: string }[]
  attachments: { meetingAttachmentId: string; fileName: string; sizeBytes: number }[]
}
type PortalProfile = {
  memberId: string
  memberType: string
  memberNumber?: number | null
  firstName: string | null
  lastName: string | null
  companyName: string | null
  birthDate: string | null
  address: { street: string | null; city: string | null; postalCode: string | null } | null
  phone: string | null
  mobile: string | null
  editableFields: string[]
  notificationSettings: Record<string, boolean>
  honors?: { honorId: string; name: string; description: string | null; awardedAt: string | null }[]
}
type PortalProfileForm = {
  firstName: string
  lastName: string
  companyName: string
  birthDate: string
  phone: string
  mobile: string
  street: string
  city: string
  postalCode: string
}
type PortalRequestAttachment = { memberRequestAttachmentId: string; fileName: string; mimeType: string; sizeBytes: number }
type PortalRequest = {
  memberRequestId: string
  memberId: string
  memberName: string
  requestType: string
  payload: Record<string, string | null>
  submittedAt: string
  status: string
  reviewedBy: string | null
  reviewedByName: string | null
  reviewedAt: string | null
  decisionNote: string | null
  amount?: number | null
  attachments?: PortalRequestAttachment[]
}
type BankAccount = { memberBankAccountId: string; iban: string | null; accountHolder: string | null; bic: string | null; bankName: string | null }
type Mandate = { directDebitMandateId: string; memberBankAccountId: string | null; mandateReference: string; grantedAt: string | null; validFrom: string | null; status: string; hasAuthorizationEvidence: boolean; requiresReview: boolean }
type PaymentDetails = { accounts: BankAccount[]; mandates: Mandate[] }
type MemberPollOption = { pollOptionId: string; text: string; sortOrder: number }
type MemberPoll = {
  pollId: string; title: string; description: string | null; selectionMode: string; status: string
  opensAt: string; closesAt: string; isAnonymous: boolean; options: MemberPollOption[]
  myOptionIds: string[]; hasVoted: boolean; results: PollResult[] | null; totalVotes: number
}
type PaymentHistory = {
  claims: { contributionClaimId: string; groupName: string | null; contributionYear: number; contributionGroupName: string; amount: number; currency: string; status: string; paidAt: string | null; returnedAt: string | null; failureReason: string | null }[]
  payments: { contributionClaimEventId: string; contributionClaimId: string; kind: string; groupName: string | null; contributionYear: number; contributionGroupName: string; amount: number; currency: string; occurredAt: string; reason: string | null; source?: string }[]
}
type MemberCourseSession = { courseSessionId: string; title: string | null; startsAt: string; endsAt: string }
type MemberCourseField = { key: string; label: string; type: string; required: boolean }
type MemberCourse = {
  courseId: string; title: string; description: string | null; category: string | null; locationName: string | null
  memberPrice: number; externalPrice: number; currency: string; registrationDeadline: string
  minParticipants: number; maxParticipants: number; availableSpots: number; isRegistrationOpen: boolean
  sessions: MemberCourseSession[]; formFields: MemberCourseField[]
}
type MemberCourseEnrollment = {
  courseEnrollmentId: string; courseId: string; courseTitle: string; category: string | null; locationName: string | null
  status: string; priceAtEnrollment: number; cancellationFee: number; amountDue: number; currency: string
  paymentStatus: string; paidAt: string | null; offerExpiresAt: string | null; createdAt: string
  confirmedAt: string | null; cancelledAt: string | null; sessions: MemberCourseSession[]
  answers: Record<string, string | null>
  participantName?: string | null; targetMemberId?: string | null; isPayerGroupMember?: boolean
}
type PayerGroupMember = { memberId: string; displayName: string; memberNumber: string | null }

type LoadState<T> = { status: 'loading' | 'error' } | { status: 'ready'; data: T }

const portalTabs = [
  { id: 'start', label: 'Start', icon: 'home' },
  { id: 'events', label: 'Termine', icon: 'calendar' },
  { id: 'contributions', label: 'Beiträge', icon: 'wallet' },
  { id: 'community', label: 'Austausch', icon: 'chat' },
  { id: 'profile', label: 'Profil', icon: 'administrators' },
] as const

const communitySections = [
  { id: 'chat', label: 'Chat', icon: 'chat' },
  { id: 'forum', label: 'Forum', icon: 'forum' },
  { id: 'polls', label: 'Abstimmungen', icon: 'poll' },
  { id: 'files', label: 'Dateien', icon: 'files' },
] as const

const viewTitles: Partial<Record<PortalView, string>> = {
  contact: 'Kontaktdaten',
  membershipCard: 'Mitgliedsausweis',
  membershipCardCheck: 'Prüfansicht',
  requests: 'Anträge',
  request: 'Anträge',
  notifications: 'Benachrichtigungen',
}

const requestTypeHints = [
  { type: 'DataChange', hint: 'Telefon oder Mobilnummer ändern' },
  { type: 'ExpenseReimbursement', hint: 'Ausgaben erstatten lassen' },
  { type: 'Cancellation', hint: 'Mitgliedschaft beenden' },
]

/** Lädt das Vereinslogo einmal je Mitgliedersitzung und gibt die Bild-URL danach frei. */
function useMemberLogo(organizationName: string) {
  const [logo, setLogo] = useState<string | null>(null)
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    if (!organizationName) return
    const controller = new AbortController()
    let objectUrl: string | null = null
    fetch('/api/member-access/organization-logo', { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (response.status === 204) return
        if (!response.ok) throw new Error()
        const image = await response.blob()
        if (controller.signal.aborted) return
        objectUrl = URL.createObjectURL(image)
        setLogo(objectUrl)
      })
      .catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => {
      controller.abort()
      if (objectUrl) URL.revokeObjectURL(objectUrl)
      setLogo(null)
      setFailed(false)
    }
  }, [organizationName])

  return { logo, failed, onError: () => setFailed(true) }
}

/** Zeigt dieselben Zahlungsdetails als Tabelle und auf schmalen Bildschirmen als aufklappbare Liste. */
function PortalPaymentEntries({ label, columns, rows }: { label: string; columns: string[]; rows: { id: string; title: string; summary: string; cells: string[] }[] }) {
  return <>
    <div className="dt-table-scroll member-payment-table" tabIndex={0} role="region" aria-label={label}>
      <table className="dt-table">
        <thead><tr>{columns.map((column) => <th key={column} scope="col">{column}</th>)}</tr></thead>
        <tbody>{rows.map((row) => <tr key={row.id}>{row.cells.map((cell, index) => <td key={columns[index]}>{cell}</td>)}</tr>)}</tbody>
      </table>
    </div>
    <ul className="member-portal-list member-payment-list">{rows.map((row) => <li key={row.id}>
      <details className="member-portal-item">
        <summary><strong>{row.title}</strong><span>{row.summary}</span></summary>
        <dl>{row.cells.map((cell, index) => <div key={columns[index]}><dt>{columns[index]}</dt><dd>{cell}</dd></div>)}</dl>
      </details>
    </li>)}</ul>
  </>
}

const portalFieldLabels: Record<string, string> = {
  firstName: 'Vorname',
  lastName: 'Nachname',
  companyName: 'Firma',
  birthDate: 'Geburtsdatum',
  phone: 'Telefon',
  mobile: 'Mobil',
  address: 'Adresse',
}
const requestStatusLabels: Record<string, string> = {
  Open: 'Offen',
  Approved: 'Genehmigt',
  Rejected: 'Abgelehnt',
}

/** Formatiert einen Geldbetrag im Währungsformat. */
function portalMoney(value: number, currency: string) {
  try { return new Intl.NumberFormat('de-DE', { style: 'currency', currency }).format(value) }
  catch { return `${value.toLocaleString('de-DE')} ${currency}` }
}

/** Liest den Betrag eines Antrags aus der Antwort oder den gespeicherten Antragsdaten. */
function readRequestAmount(request: PortalRequest) {
  if (typeof request.amount === 'number') return request.amount
  const raw = request.payload.amount
  if (!raw) return null
  const parsed = Number(raw.replace(',', '.'))
  return Number.isFinite(parsed) ? parsed : null
}

/** Formatiert die Größe eines Belegs in KiB oder MiB. */
function attachmentSize(sizeBytes: number) {
  return sizeBytes >= 1024 * 1024
    ? `${(sizeBytes / (1024 * 1024)).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MiB`
    : `${Math.max(1, Math.ceil(sizeBytes / 1024))} KiB`
}

/** Liefert die deutsche Statusbezeichnung einer Beitragsforderung. */
function claimStatusLabel(status: string) {
  return status === 'Open' ? 'Offen' : status === 'Included' ? 'In Datei aufgenommen' : status === 'Paid' ? 'Bezahlt' : status === 'Failed' ? 'Storniert' : status
}

/** Liefert die deutsche Bezeichnung einer eigenen Teilnahmeantwort. */
function portalParticipationLabel(value: string | null) {
  return value === 'Confirmed' ? 'Bestätigt' : value === 'Declined' ? 'Abgesagt' : 'Noch nicht geantwortet'
}

/** Liefert die deutsche Statusbezeichnung einer Kursbuchung oder Kursgebühr. */
function portalCourseStatusLabel(status: string) {
  return status === 'Confirmed' ? 'Bestätigt' : status === 'Waitlisted' ? 'Warteliste'
    : status === 'Offered' ? 'Platz zu bestätigen' : status === 'Cancelled' ? 'Storniert'
      : status === 'Paid' ? 'Bezahlt' : status === 'Open' ? 'Offen' : status
}

/** Ermittelt den nächsten noch nicht beendeten Termin einer Kursreihe. */
function nextCourseSession(sessions: MemberCourseSession[], now: number) {
  return sessions.find((session) => Date.parse(session.endsAt) > now) ?? sessions[sessions.length - 1]
}

/** Prüft, ob der Browser Kalenderdateien über das System-Teilen-Menü teilen kann. */
function supportsCalendarSharing() {
  if (typeof navigator === 'undefined' || typeof navigator.share !== 'function' || typeof navigator.canShare !== 'function') return false
  try {
    return navigator.canShare({ files: [new File([''], 'termin.ics', { type: 'text/calendar' })] })
  } catch {
    return false
  }
}

/** Lädt die iCalendar-Datei eines Termins samt Dateinamen aus der Antwort. */
async function fetchCalendarFile(eventId: string) {
  const response = await fetch(`/api/member-access/events/${encodeURIComponent(eventId)}/calendar.ics`, { cache: 'no-store' })
  if (!response.ok) throw new Error(await portalError(response, 'Die Kalenderdatei konnte nicht geladen werden.'))
  const disposition = response.headers.get('content-disposition') ?? ''
  const encoded = disposition.match(/filename\*=UTF-8''([^;]+)/i)?.[1]
  const plain = disposition.match(/filename="?([^";]+)"?/i)?.[1]
  let fileName = 'termin.ics'
  try {
    if (encoded) fileName = decodeURIComponent(encoded)
    else if (plain) fileName = plain
  } catch { fileName = plain ?? 'termin.ics' }
  return { blob: await response.blob(), fileName }
}

/** Formatiert einen Beitrags- oder Mandatszeitraum ohne Verschiebung des Kalendertags. */
function contributionDate(value: string) {
  return new Intl.DateTimeFormat('de-DE').format(new Date(`${value}T00:00:00`))
}

/** Erstellt den bearbeitbaren Formularzustand aus dem eigenen Mitgliederprofil. */
function profileFormFrom(profile: PortalProfile): PortalProfileForm {
  return {
    firstName: profile.firstName ?? '',
    lastName: profile.lastName ?? '',
    companyName: profile.companyName ?? '',
    birthDate: profile.birthDate ?? '',
    phone: profile.phone ?? '',
    mobile: profile.mobile ?? '',
    street: profile.address?.street ?? '',
    city: profile.address?.city ?? '',
    postalCode: profile.address?.postalCode ?? '',
  }
}

/** Verwaltet Einladung, Sperre und Portal-Freigaben des persönlichen Zugangs eines Mitgliederprofils. */
export function MemberAccessManagement({ memberId, canWrite, requestId }: { memberId: string; canWrite: boolean; requestId?: string | null }) {
  const [access, setAccess] = useState<Access | null>(null)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [version, setVersion] = useState(0)
  const [confirmBlock, setConfirmBlock] = useState(false)
  const [confirmResend, setConfirmResend] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    fetch(`/api/member-access/members/${encodeURIComponent(memberId)}`, { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (response.status === 404) return null
        if (!response.ok) throw new Error('Der Mitgliederzugang konnte nicht geladen werden.')
        return await response.json() as Access
      }).then(setAccess)
      .catch((cause: unknown) => { if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Der Mitgliederzugang konnte nicht geladen werden.') })
    return () => controller.abort()
  }, [memberId, version])

  /** Sendet eine Einladung erneut, versendet einen neuen Link oder sperrt einen Zugang. */
  async function change(action: 'invite' | 'resend' | 'block' | 'unblock') {
    setBusy(true); setError(''); setMessage('')
    try {
      const path = action === 'resend' ? 'resend-invitation' : action
      const response = await fetch(`/api/member-access/members/${encodeURIComponent(memberId)}/${path}`, { method: 'POST' })
      if (!response.ok) {
        const content = response.headers.get('content-type')?.includes('json') ? await response.json() as { title?: string; errors?: Record<string, string[]> } : null
        throw new Error(Object.values(content?.errors ?? {}).flat().join(' ') || content?.title || `Die Aktion ist fehlgeschlagen (${response.status}).`)
      }
      setMessage(action === 'invite' ? 'Die Einladung wurde versendet.'
        : action === 'resend' ? 'Ein neuer Zugangslink wurde versendet. Der bisherige Login ist gesperrt.'
        : action === 'block' ? 'Der Zugang wurde gesperrt.' : 'Die Sperre wurde aufgehoben.')
      setConfirmBlock(false); setConfirmResend(false)
      setVersion((current) => current + 1)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Aktion ist fehlgeschlagen.') }
    finally { setBusy(false) }
  }

  return <>
    <section className="profile-section">
      <h3>Mitgliederzugang</h3>
      <p className="profile-section__text">{access ? `${access.email} · ${access.status === 'Active' ? 'Aktiv' : access.status === 'Blocked' ? 'Gesperrt' : access.status === 'Invited' ? 'Eingeladen' : 'Einladung erforderlich'}` : 'Kein Zugang eingerichtet.'}</p>
      <div className="profile-actions">
        {canWrite && (!access || access.status === 'Invited' || access.status === 'InvitationRequired') && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void change('invite')}>Einladung versenden</button>}
        {canWrite && access && access.status !== 'InvitationRequired' && access.status !== 'Blocked' && (confirmResend ? <div className="profile-confirm">
          <p>Ein neuer Zugangslink wird an die hinterlegte Adresse versendet. Der bisherige Login und alle bestehenden Sitzungen werden sofort gesperrt.</p>
          <div className="profile-actions">
            <button className="dt-btn dt-btn--danger" type="button" disabled={busy} onClick={() => void change('resend')}>Neuen Link senden</button>
            <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setConfirmResend(false)}>Abbrechen</button>
          </div>
        </div> : <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setConfirmResend(true)}>Link neu versenden</button>)}
        {canWrite && access && access.status !== 'Blocked' && (confirmBlock ? <div className="profile-confirm">
          <p>Der Zugang und bestehende Mitgliedersitzungen werden gesperrt.</p>
          <div className="profile-actions">
            <button className="dt-btn dt-btn--danger" type="button" disabled={busy} onClick={() => void change('block')}>Sperrung bestätigen</button>
            <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setConfirmBlock(false)}>Abbrechen</button>
          </div>
        </div> : <button className="dt-btn dt-btn--danger" type="button" disabled={busy} onClick={() => setConfirmBlock(true)}>Zugang sperren</button>)}
        {canWrite && access?.status === 'Blocked' && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void change('unblock')}>Sperre aufheben</button>}
      </div>
      {message && <p role="status">{message}</p>}
      {error && <p role="alert" className="dt-error">{error}</p>}
    </section>
    <MemberPortalAdministration memberId={memberId} canWrite={canWrite} requestId={requestId} />
  </>
}

/** Verwaltet die freigegebenen Profilfelder und Anträge eines Mitglieds in der Administration. */
function MemberPortalAdministration({ memberId, canWrite, requestId }: { memberId: string; canWrite: boolean; requestId?: string | null }) {
  const [visibleFields, setVisibleFields] = useState<string[]>([])
  const [requests, setRequests] = useState<PortalRequest[]>([])
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [refresh, setRefresh] = useState(0)
  const requestTarget = useRef<HTMLLIElement>(null)
  const hasTarget = !!requestId && requests.some((request) => request.memberRequestId === requestId)

  useEffect(() => {
    if (hasTarget) requestTarget.current?.focus()
  }, [hasTarget, requestId])

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([
      fetch(`/api/member-access/members/${encodeURIComponent(memberId)}/portal-preferences`, { cache: 'no-store', signal: controller.signal }),
      fetch(`/api/member-requests?memberId=${encodeURIComponent(memberId)}`, { cache: 'no-store', signal: controller.signal }),
    ]).then(async ([preferenceResponse, requestResponse]) => {
      if (!preferenceResponse.ok || !requestResponse.ok) throw new Error('Die Mitgliederportal-Einstellungen konnten nicht geladen werden.')
      const preference = await preferenceResponse.json() as { visibleProfileFields: string[] }
      setVisibleFields(preference.visibleProfileFields)
      setRequests(await requestResponse.json() as PortalRequest[])
    }).catch((cause: unknown) => { if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Die Mitgliederportal-Einstellungen konnten nicht geladen werden.') })
    return () => controller.abort()
  }, [memberId, refresh])

  /** Speichert die für das Mitglied freigegebenen Profilfelder. */
  async function saveVisibleFields() {
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/member-access/members/${encodeURIComponent(memberId)}/portal-preferences`, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ visibleProfileFields: visibleFields }),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Die Portal-Freigaben konnten nicht gespeichert werden.'))
      setMessage('Die Portal-Freigaben wurden gespeichert.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Portal-Freigaben konnten nicht gespeichert werden.') }
    finally { setBusy(false) }
  }

  /** Entscheidet über einen Mitgliedsantrag und lädt die Liste neu. */
  async function decide(request: PortalRequest, decision: 'Approved' | 'Rejected') {
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/member-requests/${encodeURIComponent(request.memberRequestId)}/decision`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ decision }),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Der Antrag konnte nicht entschieden werden.'))
      setMessage(decision === 'Approved' ? 'Der Antrag wurde genehmigt.' : 'Der Antrag wurde abgelehnt.')
      setRefresh((value) => value + 1)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Antrag konnte nicht entschieden werden.') }
    finally { setBusy(false) }
  }

  return <section className="profile-section">
    <h3>Mitgliederportal</h3>
    <fieldset className="dt-field">
      <legend className="dt-field__label">Freigegebene Profilfelder</legend>
      <div className="admin-checklist">
        {Object.entries(portalFieldLabels).map(([field, label]) => <label className="dt-check" key={field}>
          <input type="checkbox" checked={visibleFields.includes(field)} disabled={!canWrite || busy} onChange={(event) => setVisibleFields((current) => event.target.checked ? [...current, field] : current.filter((item) => item !== field))} />{label}
        </label>)}
      </div>
    </fieldset>
    {canWrite && <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void saveVisibleFields()}>Portal-Freigaben speichern</button></div>}
    <h3>Anträge</h3>
    {requests.length === 0 ? <p className="profile-section__text">Keine Anträge vorhanden.</p> : <ul className="member-portal-list">
      {requests.map((request) => {
        const requestValue = readRequestAmount(request)
        return <li key={request.memberRequestId} className="member-portal-item"
          ref={request.memberRequestId === requestId ? requestTarget : undefined}
          tabIndex={request.memberRequestId === requestId ? -1 : undefined}>
          <strong>{requestTypeLabels[request.requestType] ?? request.requestType} · {requestStatusLabels[request.status] ?? request.status}</strong>
          <span>{portalDateTime(request.submittedAt)}</span>
          {request.payload.note && <span>{request.payload.note}</span>}
          {requestValue !== null && <span>Betrag: {portalMoney(requestValue, 'EUR')}</span>}
          {(request.attachments?.length ?? 0) > 0 && <ul aria-label="Belege">
            {request.attachments!.map((attachment) => <li key={attachment.memberRequestAttachmentId}>
              <a href={`/api/member-requests/${encodeURIComponent(request.memberRequestId)}/attachments/${encodeURIComponent(attachment.memberRequestAttachmentId)}`}
                download={attachment.fileName}>{attachment.fileName}</a> · {attachmentSize(attachment.sizeBytes)}
            </li>)}
          </ul>}
          {request.decisionNote && <span>Entscheidung: {request.decisionNote}</span>}
          {request.status === 'Open' && canWrite && <div className="profile-actions">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void decide(request, 'Approved')}>Genehmigen</button>
            <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void decide(request, 'Rejected')}>Ablehnen</button>
          </div>}
        </li>
      })}
    </ul>}
    {message && <p role="status">{message}</p>}
    {error && <p role="alert" className="dt-error">{error}</p>}
  </section>
}

/** Listet Mitgliederzugänge mit einem Filter für den Verifikations- und Sperrstatus. */
export function MemberAccessOverview({ onOpenMember }: { onOpenMember: (memberId: string) => void }) {
  const [open, setOpen] = useState(false)
  const [status, setStatus] = useState('')
  const [accounts, setAccounts] = useState<(Access & { memberId: string })[]>([])
  const [error, setError] = useState('')
  useEffect(() => {
    if (!open) return
    const controller = new AbortController()
    fetch(`/api/member-access/members?status=${encodeURIComponent(status)}`, { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error('Die Zugänge konnten nicht geladen werden.')
        return await response.json() as (Access & { memberId: string })[]
      }).then(setAccounts)
      .catch(() => { if (!controller.signal.aborted) setError('Die Zugänge konnten nicht geladen werden.') })
    return () => controller.abort()
  }, [open, status])
  return <details className="member-access-overview" onToggle={(event) => { if (event.target === event.currentTarget) setOpen(event.currentTarget.open) }}>
    <summary>Mitgliederzugänge anzeigen</summary>
    <div className="member-access-overview__body">
      <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-select" value={status} onChange={(event) => setStatus(event.target.value)}>
        <option value="">Alle</option><option value="InvitationRequired">Einladung erforderlich</option><option value="Invited">Eingeladen</option><option value="Active">Aktiv</option><option value="Blocked">Gesperrt</option>
      </select></label>
      {error && <p className="dt-error" role="alert">{error}</p>}
      {open && <ul className="member-access-overview__list">{accounts.map((account) => <li key={account.memberId}><span>{account.email} · {account.status === 'Active' ? 'Aktiv' : account.status === 'Blocked' ? 'Gesperrt' : account.status === 'Invited' ? 'Eingeladen' : 'Einladung erforderlich'}</span><button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenMember(account.memberId)}>Profil öffnen</button></li>)}</ul>}
    </div>
  </details>
}

/** Aktiviert Mitgliederzugänge und zeigt nach persönlicher Anmeldung die eigenen Daten, Anträge, Termine und Mandate. */
export function MemberPortal({ token, resetToken = null, resetRequested = false }: {
  token: string | null; resetToken?: string | null; resetRequested?: boolean
}) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [overview, setOverview] = useState<ContributionOverview | null>(null)
  const [eventList, setEventList] = useState<LoadState<PortalEvent[]>>({ status: 'loading' })
  const [canShareCalendar] = useState(supportsCalendarSharing)
  const [meetings, setMeetings] = useState<PortalMeeting[]>([])
  const [profile, setProfile] = useState<PortalProfile | null>(null)
  const [cardStatus, setCardStatus] = useState<{ status: 'loading' | 'ready' | 'error'; active: boolean }>({ status: 'loading', active: false })
  const [profileForm, setProfileForm] = useState<PortalProfileForm | null>(null)
  const [requests, setRequests] = useState<PortalRequest[]>([])
  const [paymentDetails, setPaymentDetails] = useState<PaymentDetails>({ accounts: [], mandates: [] })
  const [polls, setPolls] = useState<MemberPoll[]>([])
  const [pollSelections, setPollSelections] = useState<Record<string, string[]>>({})
  const [paymentHistory, setPaymentHistory] = useState<LoadState<PaymentHistory>>({ status: 'loading' })
  const [memberCourses, setMemberCourses] = useState<LoadState<MemberCourse[]>>({ status: 'loading' })
  const [myCourses, setMyCourses] = useState<LoadState<MemberCourseEnrollment[]>>({ status: 'loading' })
  const [eventsTab, setEventsTab] = useState<'overview' | 'courses'>('overview')
  const [calendarView, setCalendarView] = useState<CalendarView>('list')
  const [calendarDay, setCalendarDay] = useState<string | null>(null)
  const [calendarSearch, setCalendarSearch] = useState('')
  const [calendarSearchOpen, setCalendarSearchOpen] = useState(false)
  const calendarSearchInput = useRef<HTMLInputElement | null>(null)
  const [calendarVisibility, setCalendarVisibility] = useState('')
  const [bookingCourse, setBookingCourse] = useState<MemberCourse | null>(null)
  const [bookingAnswers, setBookingAnswers] = useState<Record<string, string>>({})
  const [payerGroup, setPayerGroup] = useState<PayerGroupMember[]>([])
  const [bookingTargets, setBookingTargets] = useState<string[]>([])
  const [cancelCourseTarget, setCancelCourseTarget] = useState<MemberCourseEnrollment | null>(null)
  const [detailsStatus, setDetailsStatus] = useState<'loading' | 'ready' | 'error'>('loading')
  const [emailNotifications, setEmailNotifications] = useState(true)
  const [requestType, setRequestType] = useState('DataChange')
  const [requestNote, setRequestNote] = useState('')
  const [requestAmount, setRequestAmount] = useState('')
  const [requestFiles, setRequestFiles] = useState<File[]>([])
  const [requestPhone, setRequestPhone] = useState('')
  const [requestMobile, setRequestMobile] = useState('')
  const [iban, setIban] = useState('')
  const [accountHolder, setAccountHolder] = useState('')
  const [bic, setBic] = useState('')
  const [bankName, setBankName] = useState('')
  const [selectedAccountId, setSelectedAccountId] = useState('')
  const [requestStep, setRequestStep] = useState<'type' | 'details'>('type')
  const [rooms, setRooms] = useState<Room[] | null>(null)
  const { route, navigate, goBack, closeView, resetRoute } = useMemberRoute()
  const { tab: activeTab, section: communitySection = 'chat', view } = route
  const pageTitle = useRef<HTMLHeadingElement>(null)
  const shell = useRef<HTMLDivElement>(null)
  const header = useRef<HTMLElement>(null)
  const previousPage = useRef('')
  const sessionLoad = useRef<AbortController | null>(null)
  const paymentLoad = useRef<AbortController | null>(null)
  const eventLoad = useRef<AbortController | null>(null)

  useEffect(() => {
    if (calendarSearchOpen) calendarSearchInput.current?.focus()
  }, [calendarSearchOpen])
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [loggingOut, setLoggingOut] = useState(false)
  const [now, setNow] = useState(Date.now)

  /** Lädt die Zahlungshistorie unabhängig von anderen Bereichen und ersetzt ältere Abrufe. */
  async function loadPaymentHistory(showLoading = true) {
    paymentLoad.current?.abort()
    const controller = new AbortController()
    paymentLoad.current = controller
    const { signal } = controller
    if (showLoading) setPaymentHistory({ status: 'loading' })
    try {
      const response = await fetch('/api/member-access/payment-history', { cache: 'no-store', signal })
      if (signal.aborted) return
      if (response.status === 401) { resetPortal(); return }
      if (!response.ok) throw new Error()
      const history = await response.json() as PaymentHistory
      if (!signal.aborted) setPaymentHistory({ status: 'ready', data: history })
    } catch {
      if (!signal.aborted) setPaymentHistory({ status: 'error' })
    }
  }

  /** Lädt die freigegebenen Termine unabhängig von anderen Bereichen und ersetzt ältere Abrufe. */
  async function loadEvents() {
    eventLoad.current?.abort()
    const controller = new AbortController()
    eventLoad.current = controller
    const { signal } = controller
    try {
      const response = await fetch('/api/member-access/events', { cache: 'no-store', signal })
      if (signal.aborted) return
      if (response.status === 401) { resetPortal(); return }
      if (!response.ok) throw new Error()
      const result = await response.json() as PortalEvent[]
      if (!signal.aborted) setEventList({ status: 'ready', data: result })
    } catch {
      if (!signal.aborted) setEventList({ status: 'error' })
    }
  }

  /** Lädt verfügbare Kurse und eigene Kursbuchungen unabhängig von Terminen und Beiträgen. */
  async function loadMemberCourses(signal: AbortSignal) {
    try {
      const [availableResponse, myResponse] = await Promise.all([
        fetch('/api/member-access/courses', { cache: 'no-store', signal }),
        fetch('/api/member-access/courses/my', { cache: 'no-store', signal }),
      ])
      if (signal.aborted) return
      if (availableResponse.status === 401 || myResponse.status === 401) { resetPortal(); return }
      if (!availableResponse.ok || !myResponse.ok) throw new Error()
      const [available, mine] = await Promise.all([
        availableResponse.json() as Promise<MemberCourse[]>,
        myResponse.json() as Promise<MemberCourseEnrollment[]>,
      ])
      if (!signal.aborted) {
        setMemberCourses({ status: 'ready', data: available })
        setMyCourses({ status: 'ready', data: mine })
      }
    } catch {
      if (!signal.aborted) {
        setMemberCourses({ status: 'error' })
        setMyCourses({ status: 'error' })
      }
    }
  }

  /** Aktualisiert Kurse und Buchungen nach einer Anmeldung, Stornierung oder Platzbestätigung. */
  async function refreshMemberCourses() {
    const controller = new AbortController()
    await loadMemberCourses(controller.signal)
  }

  /** Öffnet nach erfolgreicher Sitzungsprüfung das Portal und lädt seine Bereiche. */
  async function load(signal: AbortSignal) {
    const overviewResponse = await fetch('/api/member-access/contribution-overview', { cache: 'no-store', signal })
    if (signal.aborted) return
    if (overviewResponse.status === 401) { resetPortal(); return }
    if (!overviewResponse.ok) throw new Error('Die Mitgliederdaten konnten nicht geladen werden.')
    const nextOverview = await overviewResponse.json() as ContributionOverview
    if (signal.aborted) return
    setNow(Date.now())
    setOverview(nextOverview)
    void loadEvents()
    void loadMemberCourses(signal)
    void loadPaymentHistory()
    try {
      const responses = await Promise.all([
        fetch('/api/member-access/meetings', { cache: 'no-store', signal }),
        fetch('/api/member-access/profile', { cache: 'no-store', signal }),
        fetch('/api/member-access/requests', { cache: 'no-store', signal }),
        fetch('/api/member-access/payment-details', { cache: 'no-store', signal }),
        fetch('/api/member-access/polls', { cache: 'no-store', signal }),
        fetch('/api/member-access/membership-card', { cache: 'no-store', signal }),
      ])
      if (signal.aborted) return
      if (responses.some((response) => response.status === 401)) { resetPortal(); return }
      if (responses.some((response) => !response.ok)) throw new Error()
      const [meetingResult, profileResult, requestResult, paymentResult,
        pollResult, cardResult] = await Promise.all(responses.map((response) => response.json()))
      if (signal.aborted) return
      setCardStatus({ status: 'ready', active: Boolean(cardResult.active) })
      setMeetings(meetingResult)
      setProfile(profileResult)
      setProfileForm(profileFormFrom(profileResult))
      setEmailNotifications(profileResult.notificationSettings?.email ?? true)
      setRequests(requestResult)
      setPaymentDetails(paymentResult)
      setSelectedAccountId(paymentResult.accounts[0]?.memberBankAccountId ?? '')
      setPolls(pollResult)
      setDetailsStatus('ready')
    } catch {
      if (!signal.aborted) setDetailsStatus('error')
    }
  }

  /** Leert alle angezeigten Mitgliederdaten nach Abmeldung oder abgelaufener Sitzung. */
  function resetPortal() {
    sessionLoad.current?.abort(); paymentLoad.current?.abort(); eventLoad.current?.abort()
    resetRoute(); setRooms(null); setMessage('')
    setOverview(null); setEventList({ status: 'loading' }); setDetailsStatus('loading'); setMeetings([]); setProfile(null); setProfileForm(null)
    setCardStatus({ status: 'loading', active: false })
    setRequests([]); setPaymentDetails({ accounts: [], mandates: [] }); setSelectedAccountId('')
    setPolls([]); setPollSelections({}); setPaymentHistory({ status: 'loading' })
    setMemberCourses({ status: 'loading' }); setMyCourses({ status: 'loading' }); setEventsTab('overview')
    setCalendarView('list'); setCalendarDay(null); setCalendarSearch(''); setCalendarSearchOpen(false); setCalendarVisibility('')
    setBookingCourse(null); setBookingAnswers({}); setBookingTargets([]); setPayerGroup([]); setCancelCourseTarget(null)
  }

  const passwordResetView = resetToken !== null || resetRequested

  useEffect(() => {
    if (token || passwordResetView) return
    const controller = new AbortController()
    sessionLoad.current = controller
    load(controller.signal)
      .catch(() => { if (!controller.signal.aborted) setError('Die Mitgliederdaten konnten nicht geladen werden.') })
    return () => { sessionLoad.current?.abort(); paymentLoad.current?.abort(); eventLoad.current?.abort() }
  }, [token, passwordResetView])

  const hasOverview = overview !== null

  /** Öffnet eine serverseitig geprüfte Referenz mit dem aktuellen Terminstand und hält die Terminliste sichtbar. */
  async function openNotice(id: string, replace = false, signal?: AbortSignal) {
    try {
      const target = await notifications<{ eventId: string }>(`/${encodeURIComponent(id)}/open`, 'POST')
      if (signal?.aborted) return
      setEventsTab('overview')
      navigate({ tab: 'events', view: 'event', id: target.eventId }, replace)
      void loadEvents()
    } catch (cause) {
      if (signal?.aborted) return
      if (cause instanceof Error && cause.message === '401') {
        window.location.hash = `hinweis=${encodeURIComponent(id)}`
        resetPortal()
      } else setError('Dieser Inhalt ist nicht verfügbar.')
    }
  }

  /** Verarbeitet den Startlink erst nach erfolgreicher Anmeldung. */
  const followPush = useEffectEvent((id: string, signal: AbortSignal) => openNotice(id, true, signal))
  useEffect(() => {
    const id = new URLSearchParams(window.location.hash.slice(1)).get('hinweis')
    if (!hasOverview || !id) return
    const controller = new AbortController()
    const timer = window.setTimeout(() => void followPush(id, controller.signal), 0)
    return () => { window.clearTimeout(timer); controller.abort() }
  }, [hasOverview])

  useEffect(() => {
    const element = header.current
    const container = shell.current
    if (!element || !container) return
    /** Hält den Abstand für fokussierte Inhalte auch bei umgebrochener Kopfleiste aktuell. */
    const updateHeaderHeight = () => container.style.setProperty('--member-header-height', `${element.offsetHeight}px`)
    const observer = new ResizeObserver(updateHeaderHeight)
    updateHeaderHeight()
    observer.observe(element)
    return () => observer.disconnect()
  }, [hasOverview])

  const page = [activeTab, view === 'request' ? 'requests' : view === 'poll' ? '' : view, view === 'event' ? route.id : ''].join('/')

  useEffect(() => {
    if (!hasOverview) { previousPage.current = ''; return }
    const previous = previousPage.current
    previousPage.current = page
    if (!previous || previous === page) return
    setError(''); setMessage('')
    window.scrollTo(0, 0)
    const scroller = shell.current?.querySelector<HTMLElement>('.member-app')
    if (scroller) scroller.scrollTop = 0
    if (view !== 'room' && view !== 'thread') pageTitle.current?.focus({ preventScroll: true })
  }, [hasOverview, page, view])

  useEffect(() => {
    if (!message) return
    const timer = window.setTimeout(() => setMessage(''), 6000)
    return () => window.clearTimeout(timer)
  }, [message])

  const sheetView = view === 'poll' || view === 'request'

  useEffect(() => {
    if (!sheetView) return
    return () => {
      window.requestAnimationFrame(() => {
        if (document.activeElement === document.body) pageTitle.current?.focus({ preventScroll: true })
      })
    }
  }, [sheetView])

  const chatVisible = activeTab === 'community' && communitySection === 'chat'

  useEffect(() => {
    if (!hasOverview || chatVisible) return
    const controller = new AbortController()
    /** Aktualisiert die Zähler im Hintergrund, während der Chat selbst nicht geöffnet ist. */
    const refresh = () => {
      if (document.visibilityState === 'hidden') return
      exchangeRequest<Room[]>('chat-rooms', '', { signal: controller.signal }).then((result) => {
        if (!controller.signal.aborted) setRooms(result)
      }).catch(() => {})
    }
    refresh()
    const timer = window.setInterval(refresh, 30_000)
    document.addEventListener('visibilitychange', refresh)
    return () => {
      controller.abort()
      window.clearInterval(timer)
      document.removeEventListener('visibilitychange', refresh)
    }
  }, [hasOverview, chatVisible])

  useEffect(() => {
    if (!hasOverview) return
    const timer = window.setInterval(() => setNow(Date.now()), 15_000)
    return () => window.clearInterval(timer)
  }, [hasOverview])

  useEffect(() => {
    if (!hasOverview) return
    let controller: AbortController | null = null
    let running = false
    let lastRefresh = 0
    /** Gleicht das Browserabonnement mit dem Server ab, wenn die App in den Vordergrund kommt; die Mitgliedersitzung und die Gerätefreigabe müssen dafür bereits bestehen. */
    const syncDevice = async () => {
      if (running || document.visibilityState === 'hidden') return
      running = true
      try {
        const settings = await notifications<NotificationSettings>('/preferences')
        await syncPushDevice(settings, 'Mein Gerät')
      } catch {
        // Ohne Sitzung oder bei Netzwerkfehlern wird der Abgleich beim nächsten Wechsel erneut versucht.
      } finally { running = false }
    }
    /** Aktualisiert beim Zurückkehren Termine, Beitragsdaten und das Pushabonnement, ohne Formulare zurückzusetzen oder bei Fokussierung doppelt zu laden. */
    const refreshOverview = () => {
      if (document.visibilityState === 'hidden') return
      const now = Date.now()
      if (now - lastRefresh < 2000) return
      lastRefresh = now
      void loadEvents()
      void syncDevice()
      controller?.abort()
      controller = new AbortController()
      const active = controller
      fetch('/api/member-access/contribution-overview', { cache: 'no-store', signal: active.signal })
        .then((response) => {
          if (response.status === 401 && !active.signal.aborted) resetPortal()
          return response.ok ? response.json() as Promise<ContributionOverview> : null
        })
        .then((result) => {
          if (result && !active.signal.aborted && !sessionLoad.current?.signal.aborted) {
            setOverview(result)
            void loadPaymentHistory(false)
          }
        })
        .catch(() => {})
    }
    document.addEventListener('visibilitychange', refreshOverview)
    window.addEventListener('focus', refreshOverview)
    window.addEventListener('online', refreshOverview)
    const syncTimer = window.setInterval(refreshOverview, 60_000)
    return () => {
      controller?.abort()
      window.clearInterval(syncTimer)
      document.removeEventListener('visibilitychange', refreshOverview)
      window.removeEventListener('focus', refreshOverview)
      window.removeEventListener('online', refreshOverview)
    }
  }, [hasOverview])

  /** Speichert die Teilnahme oder Absage zu einem sichtbaren Termin. */
  async function respondToEvent(eventId: string, status: 'Confirmed' | 'Declined') {
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/member-access/events/${encodeURIComponent(eventId)}/participation`, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ status }),
      })
      if (!response.ok) {
        const problem = response.headers.get('content-type')?.includes('json') ? await response.json() as { title?: string; errors?: Record<string, string[]> } : null
        throw new Error(Object.values(problem?.errors ?? {}).flat()[0] ?? problem?.title ?? `Die Antwort konnte nicht gespeichert werden (${response.status}).`)
      }
      const updated = await response.json() as PortalEvent
      setEventList((current) => current.status !== 'ready' ? current : { status: 'ready', data: current.data.map((item) => item.eventId === updated.eventId
        ? { ...item, myStatus: updated.myStatus, confirmedCount: updated.confirmedCount, declinedCount: updated.declinedCount }
        : item) })
      setMessage(status === 'Confirmed' ? 'Die Teilnahme wurde bestätigt.' : 'Die Absage wurde gespeichert.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Antwort konnte nicht gespeichert werden.')
    } finally { setBusy(false) }
  }

  /** Startet den Browser-Download einer geladenen Kalenderdatei. */
  function downloadCalendarFile(blob: Blob, fileName: string) {
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = fileName
    document.body.appendChild(link)
    link.click()
    link.remove()
    window.setTimeout(() => URL.revokeObjectURL(url), 0)
  }

  /** Lädt die Kalenderdatei eines Termins herunter oder öffnet sie im Kalenderprogramm. */
  async function transferEventToCalendar(eventId: string) {
    setError(''); setMessage('')
    try {
      const { blob, fileName } = await fetchCalendarFile(eventId)
      downloadCalendarFile(blob, fileName)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Kalenderdatei konnte nicht geladen werden.')
    }
  }

  /** Übergibt die Kalenderdatei eines Termins an das System-Teilen-Menü oder lädt sie als Rückfallweg herunter. */
  async function shareEventToCalendar(eventId: string, title: string) {
    setError(''); setMessage('')
    try {
      const { blob, fileName } = await fetchCalendarFile(eventId)
      const file = new File([blob], fileName, { type: 'text/calendar' })
      if (typeof navigator.share !== 'function' || !navigator.canShare?.({ files: [file] })) {
        downloadCalendarFile(blob, fileName)
        return
      }
      await navigator.share({ files: [file], title })
    } catch (cause) {
      if (cause instanceof Error && cause.name === 'AbortError') return
      setError(cause instanceof Error ? cause.message : 'Der Termin konnte nicht geteilt werden.')
    }
  }

  /** Speichert die freigegebenen eigenen Profilfelder. */
  async function saveProfile(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!profile || !profileForm) return
    const editable = profile.editableFields
    const payload: Record<string, unknown> = {}
    if (editable.includes('firstName')) payload.firstName = profileForm.firstName
    if (editable.includes('lastName')) payload.lastName = profileForm.lastName
    if (editable.includes('companyName')) payload.companyName = profileForm.companyName
    if (editable.includes('birthDate') && profileForm.birthDate) payload.birthDate = profileForm.birthDate
    if (editable.includes('phone')) payload.phone = profileForm.phone
    if (editable.includes('mobile')) payload.mobile = profileForm.mobile
    if (editable.includes('address')) payload.address = {
      street: profileForm.street, city: profileForm.city, postalCode: profileForm.postalCode,
    }
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch('/api/member-access/profile', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Die eigenen Daten konnten nicht gespeichert werden.'))
      const updated = await response.json() as PortalProfile
      setProfile(updated); setProfileForm(profileFormFrom(updated))
      setMessage('Die eigenen Daten wurden gespeichert.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die eigenen Daten konnten nicht gespeichert werden.') }
    finally { setBusy(false) }
  }

  /** Speichert die Benachrichtigungseinstellungen des Mitglieds. */
  async function savePreferences() {
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch('/api/member-access/preferences', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ notificationSettings: { email: emailNotifications } }),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Die Einstellungen konnten nicht gespeichert werden.'))
      setMessage('Die Einstellungen wurden gespeichert.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Einstellungen konnten nicht gespeichert werden.') }
    finally { setBusy(false) }
  }

  /** Übernimmt vor der Einreichung ausgewählte Belegdateien und prüft Anzahl, Typ und Größe. */
  function selectRequestFiles(event: ChangeEvent<HTMLInputElement>) {
    const picked = Array.from(event.target.files ?? [])
    event.target.value = ''
    if (picked.length === 0) return
    const maxSize = 10 * 1024 * 1024
    for (const file of picked) {
      if (!/\.(pdf|jpe?g)$/i.test(file.name) && file.type !== 'application/pdf' && file.type !== 'image/jpeg') {
        setError('Es sind ausschließlich PDF- und JPG/JPEG-Dateien zulässig.')
        return
      }
      if (file.size > maxSize) { setError(`${file.name} ist größer als 10 MiB.`); return }
    }
    if (requestFiles.length + picked.length > 5) {
      setError('Sie können höchstens fünf Belege auswählen.')
      return
    }
    setError('')
    setRequestFiles((current) => [...current, ...picked])
  }

  /** Reicht einen neuen Selbstbedienungsantrag ein; Auslagenersatz wird als Mehrteil-Anfrage mit Belegen gesendet. */
  async function createRequest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setError(''); setMessage('')
    try {
      let response: Response
      if (requestType === 'ExpenseReimbursement') {
        if (!requestNote.trim()) { setError('Bitte begründen Sie den Auslagenersatz.'); setBusy(false); return }
        const amount = requestAmount.trim()
        if (!/^\d{1,6}([.,]\d{1,2})?$/.test(amount) || Number(amount.replace(',', '.')) <= 0) {
          setError('Bitte geben Sie einen Betrag größer als 0 und höchstens 999.999,99 Euro mit höchstens zwei Nachkommastellen an.')
          setBusy(false); return
        }
        if (requestFiles.length === 0) { setError('Bitte fügen Sie mindestens einen Beleg hinzu.'); setBusy(false); return }
        const form = new FormData()
        form.append('requestType', requestType)
        form.append('note', requestNote.trim())
        form.append('amount', amount)
        for (const file of requestFiles) form.append('attachments', file, file.name)
        response = await fetch('/api/member-access/requests', { method: 'POST', body: form })
      } else {
        const payload: Record<string, string> = {}
        if (requestType === 'DataChange') {
          if (requestPhone.trim()) payload.phone = requestPhone.trim()
          if (requestMobile.trim()) payload.mobile = requestMobile.trim()
          if (requestNote.trim()) payload.note = requestNote.trim()
          if (Object.keys(payload).length === 0) { setError('Bitte geben Sie die gewünschte Änderung an.'); setBusy(false); return }
        } else if (requestNote.trim()) payload.note = requestNote.trim()
        response = await fetch('/api/member-access/requests', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ requestType, payload }),
        })
      }
      if (!response.ok) throw new Error(await portalError(response, 'Der Antrag konnte nicht eingereicht werden.'))
      const created = await response.json() as PortalRequest
      setRequests((current) => [created, ...current])
      setRequestNote(''); setRequestAmount(''); setRequestFiles([]); setRequestPhone(''); setRequestMobile('')
      setMessage('Der Antrag wurde eingereicht.')
      closeView('request')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Antrag konnte nicht eingereicht werden.') }
    finally { setBusy(false) }
  }

  /** Öffnet das Anmeldeblatt für einen Kurs der Mitglieder-App und lädt die Personen der Zahlergemeinschaft. */
  async function openBooking(course: MemberCourse) {
    setBookingCourse(course); setBookingAnswers({}); setBookingTargets([]); setError(''); setMessage('')
    try {
      const response = await fetch('/api/member-access/courses/payer-group', { cache: 'no-store' })
      if (!response.ok) { setPayerGroup([]); return }
      const members = await response.json() as PayerGroupMember[]
      setPayerGroup(members)
    } catch { setPayerGroup([]) }
  }

  /** Liefert die für den aktuellen Kurs noch buchbaren Personen der Zahlergemeinschaft (ohne das Mitglied selbst und ohne bereits aktiv Angemeldete). */
  function bookablePayerGroupFor(courseId: string) {
    const activeIds = new Set(
      (myCourses.status === 'ready' ? myCourses.data : [])
        .filter((item) => item.courseId === courseId && item.status !== 'Cancelled')
        .map((item) => item.targetMemberId ?? ''))
    if (profile?.memberId) activeIds.add(profile.memberId)
    return payerGroup.filter((person) => !activeIds.has(person.memberId))
  }

  /** Schaltet eine Person der Zahlergemeinschaft für die Mitbuchung um. */
  function toggleBookingTarget(memberId: string) {
    setBookingTargets((current) => current.includes(memberId)
      ? current.filter((item) => item !== memberId) : [...current, memberId])
  }

  /** Bucht einen Kurs als Mitglied für sich selbst und/oder ausgewählte Personen der Zahlergemeinschaft. */
  async function submitBooking(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!bookingCourse) return
    setBusy(true); setError(''); setMessage('')
    try {
      // Das Mitglied ist bereits für den Kurs angemeldet: dann nur die ausgewählten Personen mitbuchen.
      const alreadyEnrolled = enrollmentByCourse.has(bookingCourse.courseId)
      const selected = [...new Set(bookingTargets)].filter((memberId) => bookablePayerGroupFor(bookingCourse.courseId).some((person) => person.memberId === memberId))
      const targets: (string | null)[] = alreadyEnrolled ? selected : [null, ...selected]
      if (alreadyEnrolled && targets.length === 0) {
        setError('Wählen Sie mindestens eine Person der Zahlergemeinschaft aus, die Sie mitbuchen möchten.')
        return
      }
      const failures: string[] = []
      let confirmedCount = 0
      for (const target of targets) {
        const response = await fetch(`/api/member-access/courses/${encodeURIComponent(bookingCourse.courseId)}/enrollments`, {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ courseId: bookingCourse.courseId, answers: bookingAnswers, targetMemberId: target }),
        })
        if (!response.ok) {
          const name = target === null ? 'Sie' : payerGroup.find((person) => person.memberId === target)?.displayName ?? 'Die gewählte Person'
          failures.push(`${name}: ${await portalError(response, 'Die Kursanmeldung konnte nicht gespeichert werden.')}`)
          continue
        }
        const created = await response.json() as MemberCourseEnrollment
        if (created.status === 'Confirmed') confirmedCount += 1
      }
      await Promise.all([refreshMemberCourses(), loadEvents()])
      if (failures.length > 0) {
        setError(failures.join(' '))
        if (failures.length < targets.length) setMessage('Teilweise gespeichert.')
        return
      }
      setBookingCourse(null); setBookingAnswers({}); setBookingTargets([])
      setMessage(confirmedCount === targets.length
        ? 'Die Kursanmeldung wurde bestätigt.'
        : confirmedCount === 0
          ? 'Die Anmeldung wurde auf die Warteliste aufgenommen.'
          : 'Die Kursanmeldung wurde gespeichert; ein Teil der Plätze ist auf der Warteliste.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Kursanmeldung konnte nicht gespeichert werden.') }
    finally { setBusy(false) }
  }

  /** Bestätigt einen nachgerückten Kursplatz innerhalb der 24-Stunden-Frist. */
  async function confirmOfferedCourse(enrollmentId: string) {
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/member-access/courses/enrollments/${encodeURIComponent(enrollmentId)}/confirm`, { method: 'POST' })
      if (!response.ok) throw new Error(await portalError(response, 'Der Platz konnte nicht bestätigt werden.'))
      setMessage('Der Platz wurde bestätigt.')
      setCancelCourseTarget(null)
      await Promise.all([refreshMemberCourses(), loadEvents()])
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Platz konnte nicht bestätigt werden.') }
    finally { setBusy(false) }
  }

  /** Storniert eine eigene Kursbuchung nach Bestätigung im Blatt. */
  async function cancelMemberCourse() {
    if (!cancelCourseTarget) return
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/member-access/courses/enrollments/${encodeURIComponent(cancelCourseTarget.courseEnrollmentId)}/cancel`, { method: 'POST' })
      if (!response.ok) throw new Error(await portalError(response, 'Die Buchung konnte nicht storniert werden.'))
      setCancelCourseTarget(null)
      setMessage('Die Kursbuchung wurde storniert.')
      await Promise.all([refreshMemberCourses(), loadEvents()])
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Buchung konnte nicht storniert werden.') }
    finally { setBusy(false) }
  }

  /** Speichert die eigene Bankverbindung nach IBAN-Prüfung. */
  async function saveBankAccount(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!isValidIban(iban)) { setError('Die IBAN ist ungültig.'); return }
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch('/api/member-access/bank-account', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ iban: normalizeIban(iban), accountHolder, bic: bic || null, bankName: bankName || null }),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Die Bankverbindung konnte nicht gespeichert werden.'))
      const saved = await response.json() as BankAccount
      setPaymentDetails((current) => ({
        accounts: current.accounts.some((item) => item.memberBankAccountId === saved.memberBankAccountId)
          ? current.accounts.map((item) => item.memberBankAccountId === saved.memberBankAccountId ? saved : item)
          : [...current.accounts, saved],
        mandates: current.mandates,
      }))
      setSelectedAccountId(saved.memberBankAccountId)
      setMessage('Die Bankverbindung wurde gespeichert.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Bankverbindung konnte nicht gespeichert werden.') }
    finally { setBusy(false) }
  }

  /** Erteilt ein SEPA-Mandat für die ausgewählte eigene Bankverbindung. */
  async function createMandate() {
    if (!selectedAccountId) { setError('Bitte hinterlegen Sie zuerst eine Bankverbindung.'); return }
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch('/api/member-access/mandates', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ memberBankAccountId: selectedAccountId }),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Das SEPA-Mandat konnte nicht erteilt werden.'))
      const created = await response.json() as Mandate
      setPaymentDetails((current) => ({ ...current, mandates: [created, ...current.mandates] }))
      setMessage('Das SEPA-Mandat wurde erteilt.')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Das SEPA-Mandat konnte nicht erteilt werden.') }
    finally { setBusy(false) }
  }

  /** Wechselt die Auswahl einer Abstimmungsoption gemäß Einzel- oder Mehrfachauswahl. */
  function togglePollOption(poll: MemberPoll, optionId: string) {
    setPollSelections((current) => {
      const selected = current[poll.pollId] ?? []
      const next = poll.selectionMode === 'Single'
        ? [optionId]
        : selected.includes(optionId) ? selected.filter((id) => id !== optionId) : [...selected, optionId]
      return { ...current, [poll.pollId]: next }
    })
  }

  /** Speichert die Stimmabgabe des Mitglieds. */
  async function votePoll(pollId: string) {
    const optionIds = pollSelections[pollId] ?? []
    if (optionIds.length === 0) { setError('Bitte wählen Sie mindestens eine Option.'); return }
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/member-access/polls/${encodeURIComponent(pollId)}/votes`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ optionIds }),
      })
      if (!response.ok) throw new Error(await portalError(response, 'Die Stimme konnte nicht gespeichert werden.'))
      const updated = await response.json() as MemberPoll
      setPolls((current) => current.map((item) => item.pollId === updated.pollId ? updated : item))
      setMessage('Die Stimme wurde gespeichert.')
      closeView('poll')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Stimme konnte nicht gespeichert werden.') }
    finally { setBusy(false) }
  }

  /** Meldet das Mitglied an oder aktiviert einen eingeladenen Zugang. */
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setError(''); setMessage('')
    if (token && password !== confirmation) { setError('Die Passwörter stimmen nicht überein.'); return }
    setBusy(true)
    try {
      const response = await fetch(`/api/member-access/${token ? 'accept' : 'login'}`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(token ? { token, password } : { email, password }),
      })
      if (!response.ok) {
        if (response.status === 401) throw new Error('Anmeldung fehlgeschlagen. Prüfen Sie Ihre Zugangsdaten.')
        if (response.status === 404) throw new Error('Die Einladung ist ungültig oder abgelaufen.')
        const problem = response.headers.get('content-type')?.includes('json') ? await response.json() as { title?: string; errors?: Record<string, string[]> } : null
        throw new Error(Object.values(problem?.errors ?? {}).flat().join(' ') || problem?.title || `Die Anfrage ist fehlgeschlagen (${response.status}).`)
      }
      setPassword(''); setConfirmation('')
      if (token) window.location.assign('/?mitgliederbereich=1')
      else {
        sessionLoad.current?.abort()
        const controller = new AbortController()
        sessionLoad.current = controller
        await load(controller.signal)
      }
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Anfrage ist fehlgeschlagen.') }
    finally { setBusy(false) }
  }

  /** Beendet die persönliche Sitzung und entfernt die angezeigten Mitgliederdaten. */
  async function logout() {
    setLoggingOut(true)
    setError('')
    try {
      const response = await fetch('/api/member-access/logout', { method: 'POST' })
      if (!response.ok && response.status !== 401) throw new Error()
      resetPortal()
      window.requestAnimationFrame(() => pageTitle.current?.focus())
    } catch {
      setError('Die Abmeldung ist fehlgeschlagen. Bitte versuchen Sie es erneut.')
    } finally {
      setLoggingOut(false)
    }
  }

  /** Rendert einen Termin oder Kurstermin mit Teilnahmeaktionen für die Mitgliederansicht. */
  function renderEventCard(item: PortalEvent, detailed = false) {
    const isCourseSession = item.source === 'Course'
    return <li key={item.eventId} className="member-portal-item">
      {detailed ? <strong>{item.title}</strong> : <strong><button className="event-calendar__title" type="button" onClick={() => navigate({ tab: 'events', view: 'event', id: item.eventId })}>{item.title}</button></strong>}
      <span>{portalDateTime(item.startsAt, overview?.timeZone)} bis {portalDateTime(item.endsAt, overview?.timeZone)}</span>
      {item.locationName && <span>Ort: {item.locationName}</span>}
      {detailed && item.locationAddress && <span>Adresse: {item.locationAddress}</span>}
      {detailed && item.description && <p className="dt-pre-line">{item.description}</p>}
      {item.cancelledAt ? <strong>Abgesagt{item.cancellationReason && `: ${item.cancellationReason}`}</strong> : isCourseSession
        ? <span>Kursbuchung · Bestätigt</span>
        : <><span>Ihr Status: {portalParticipationLabel(item.myStatus)} · {item.confirmedCount} bestätigt</span>{renderParticipation(item)}</>}
      {!item.cancelledAt && <div className="member-calendar-actions">
        <button className="dt-iconbtn" type="button" aria-label="In Kalender übertragen" title="In Kalender übertragen" onClick={() => void transferEventToCalendar(item.eventId)}>
          <NavigationIcon name="calendar" />
        </button>
        {canShareCalendar && <button className="dt-iconbtn" type="button" aria-label="Teilen" title="Teilen" onClick={() => void shareEventToCalendar(item.eventId, item.title)}>
          <NavigationIcon name="share" />
        </button>}
      </div>}
    </li>
  }

  /** Bietet Zusage und Absage an und kennzeichnet die gespeicherte Antwort. */
  function renderParticipation(item: PortalEvent) {
    const declined = item.myStatus === 'Declined'
    return <div className="member-participation">
      <button className={`dt-btn dt-btn--${declined ? 'secondary' : 'primary'}`} type="button" disabled={busy} aria-pressed={item.myStatus === 'Confirmed'}
        onClick={() => void respondToEvent(item.eventId, 'Confirmed')}><NavigationIcon name="check" />Zusagen</button>
      <button className={`dt-btn dt-btn--${declined ? 'primary' : 'secondary'}`} type="button" disabled={busy} aria-pressed={declined}
        onClick={() => void respondToEvent(item.eventId, 'Declined')}><NavigationIcon name="close" />Absagen</button>
    </div>
  }

  /** Wechselt den Hauptbereich über die Navigation. */
  function openTab(tab: PortalTab) {
    navigate({ tab })
  }

  /** Öffnet den Antragsdialog beim ersten Schritt. */
  function openRequest() {
    setRequestStep('type'); setError('')
    navigate({ tab: 'profile', view: 'request' })
  }

  /** Öffnet die Stimmabgabe über der aktuellen Ansicht. */
  function openPoll(pollId: string) {
    setError('')
    navigate({ tab: activeTab, section: route.section, view: 'poll', id: pollId })
  }

  const events = eventList.status === 'ready' ? eventList.data : []
  const eventSelection = view === 'event' ? route.id : undefined
  const linkedEvent = events.find((item) => item.eventId === eventSelection)
  const nextEvent = events.filter((item) => !item.cancelledAt && Date.parse(item.endsAt) > now)
    .sort((left, right) => Date.parse(left.startsAt) - Date.parse(right.startsAt))[0]
  const nextPoll = polls.filter((poll) => poll.status === 'Open' && !poll.hasVoted && Date.parse(poll.closesAt) > now)
    .sort((left, right) => Date.parse(left.closesAt) - Date.parse(right.closesAt))[0]
  const history = paymentHistory.status === 'ready' ? paymentHistory.data : null
  const openClaims = history?.claims.filter((claim) => claim.status === 'Open') ?? []
  const openByCurrency = new Map<string, number>()
  for (const claim of openClaims) openByCurrency.set(claim.currency, (openByCurrency.get(claim.currency) ?? 0) + claim.amount)
  const lastPayment = history?.payments.find((payment) => payment.source !== 'Course')
  const name = profile?.companyName || [profile?.firstName, profile?.lastName].filter(Boolean).join(' ')
  const timeZone = overview?.timeZone
  const calendarZone = timeZone || 'UTC'
  const today = zonedInput(now, calendarZone).slice(0, 10)
  const selectedCalendarDay = calendarDay ?? today
  const searchTerm = calendarSearch.trim().toLocaleLowerCase('de-DE')
  const filteredEvents = events.filter(item => (!calendarVisibility || item.visibility === calendarVisibility) &&
    (!searchTerm || [item.title, item.description, item.locationName].some(value => value?.toLocaleLowerCase('de-DE').includes(searchTerm))))
  const listPeriod = calendarPeriod(selectedCalendarDay, 'list')
  const listStart = startOfZonedDay(listPeriod.start, calendarZone)
  const listEnd = startOfZonedDay(listPeriod.end, calendarZone)
  const listEvents = filteredEvents.filter(item => overlaps(item.startsAt, item.endsAt, listStart, listEnd))
  const organizationName = overview?.organizationName ?? 'Mein Verein'
  const { logo, failed: logoFailed, onError: onLogoError } = useMemberLogo(overview?.organizationName ?? '')
  const title = (view === 'folder' ? route.title : view && viewTitles[view]) ?? (activeTab === 'start' ? organizationName : portalTabs.find((tab) => tab.id === activeTab)?.label)
  const unreadRooms = (rooms ?? []).filter((room) => room.joined && room.unreadCount > 0)
  const unread = unreadRooms.reduce((sum, room) => sum + room.unreadCount, 0)
  const openRequests = requests.filter((request) => request.status === 'Open').length
  const sheetPoll = view === 'poll' ? polls.find((poll) => poll.pollId === route.id && poll.status === 'Open' && !poll.hasVoted) : undefined
  const sheetOpen = !!sheetPoll || view === 'request' || !!bookingCourse || !!cancelCourseTarget || view === 'membershipCardCheck'
  const availableCourses = memberCourses.status === 'ready' ? memberCourses.data : []
  const ownCourses = myCourses.status === 'ready' ? myCourses.data : []
  const activeOwnCourses = ownCourses.filter((item) => item.status !== 'Cancelled')
  const hasPublishedCourses = availableCourses.length > 0 || activeOwnCourses.length > 0
  const availablePreview = availableCourses.filter((course) => course.isRegistrationOpen && course.availableSpots > 0).slice(0, 3)
  const enrollmentByCourse = new Map(activeOwnCourses.filter((item) => !item.isPayerGroupMember).map((item) => [item.courseId, item]))
  const activeGroupCourses = activeOwnCourses.filter((item) => item.isPayerGroupMember)
  const roomOpen = view === 'room' && !!rooms?.some((room) => room.chatRoomId === route.id && room.joined)
  const canGoBack = view === 'event' || view === 'folder' || (!!view && !!viewTitles[view])
  const paid = !!history?.claims.length && history.claims.every((claim) => claim.status === 'Paid')
  const paymentSummary = openClaims.length
    ? [...Array.from(openByCurrency, ([currency, amount]) => portalMoney(amount, currency)),
      ...(openClaims.length === 1 ? [`${openClaims[0].contributionGroupName} · ${openClaims[0].contributionYear}`] : [])].join(' · ')
    : lastPayment
      ? `${lastPayment.kind === 'Return' ? 'Stornierung' : 'Abbuchung'} · ${portalMoney(lastPayment.kind === 'Return' ? -lastPayment.amount : lastPayment.amount, lastPayment.currency)} · ${portalDateTime(lastPayment.occurredAt, timeZone)}`
      : history?.claims.length ? 'Keine offenen Forderungen' : 'Keine Beitragsforderungen oder Zahlungen erfasst'

  /** Formatiert den eigenen Zahlungsstatus für die Startseite und die Detailansicht. */
  function renderPaymentStatus() {
    if (paymentHistory.status === 'loading') return <p role="status">Beiträge werden geladen.</p>
    if (paymentHistory.status === 'error') return <>
      <p role="alert">Beiträge konnten nicht geladen werden.</p>
      <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void loadPaymentHistory()}><NavigationIcon name="refresh" />Erneut laden</button>
    </>
    return null
  }

  return <div className={`member-shell${overview ? ' member-shell--app' : ''}${roomOpen ? ' member-shell--room' : ''}`} ref={shell}>
    {overview ? <header className="member-top" ref={header} aria-label="Kopf der Mitglieder-App">
      <div className="member-top__inner">
        {canGoBack ? <button className="member-top__action" type="button" aria-label="Zurück" onClick={goBack}><NavigationIcon name="back" /></button>
          : activeTab === 'start' && logo && !logoFailed && <img className="member-top__logo" src={logo} alt={organizationName} onError={onLogoError} />}
        <div className="member-top__title">
          <h1 ref={pageTitle} tabIndex={-1}>{title}</h1>
          {activeTab === 'start' && name && <p>Guten Tag, {name}</p>}
          {activeTab === 'start' && logoFailed && <p>Das Vereinslogo konnte nicht geladen werden.</p>}
        </div>
        <p className="member-top__product"><img src="/favicon.png" alt="WeVerein-App-Icon" /><BrandWordmark onDark /></p>
        {activeTab === 'start' && <NoticeBell open={() => navigate({ tab: 'profile', view: 'notifications' })} />}
        <a className="member-top__action" href={MEMBER_APP_HELP_URL} target="_blank" rel="noopener noreferrer" aria-label="Hilfe" title="Hilfe"><NavigationIcon name="help" /></a>
        {activeTab === 'start' && name && <button className="member-top__action" type="button" aria-label="Eigenes Profil öffnen" onClick={() => openTab('profile')}><MemberInitials name={name} /></button>}
        {(view === 'requests' || view === 'request') && detailsStatus === 'ready' && <button className="member-top__action" type="button" aria-label="Neuer Antrag" onClick={openRequest}><NavigationIcon name="add" /></button>}
      </div>
    </header> : <AppHeader area="member" headerRef={header} />}
    <main className={overview ? 'member-app' : 'dt-centered'}>{overview ? <>
      <nav className="member-app__nav" aria-label="Mitgliederbereich">
        {portalTabs.map((tab) => <button key={tab.id} type="button" aria-current={activeTab === tab.id ? 'page' : undefined} onClick={() => openTab(tab.id)}>
          <span className="member-app__nav-icon"><NavigationIcon name={tab.icon} /></span><span>{tab.label}</span>
          {tab.id === 'community' && unread > 0 && <span className="member-count">{unread > 99 ? '99+' : unread}<span className="visually-hidden"> ungelesene Nachrichten</span></span>}
        </button>)}
      </nav>
      <div className={`member-app__layout${activeTab === 'start' || activeTab === 'profile' ? ' member-app__layout--narrow' : ''}${view === 'membershipCardCheck' ? ' member-app__layout--check' : ''}`}>
      <div role="status" className="member-toast">{message && <p>{message}</p>}</div>
      {error && !sheetOpen && <p role="alert" className="dt-error member-app__feedback">{error}</p>}
      {activeTab !== 'start' && detailsStatus === 'loading' && <p role="status" className="member-app__feedback">Weitere Mitgliederdaten werden geladen.</p>}
      {activeTab !== 'start' && detailsStatus === 'error' && <p role="alert" className="member-app__feedback">Weitere Mitgliederdaten konnten nicht geladen werden.</p>}
      {activeTab === 'start' && <>
        <section className="member-group" aria-labelledby="member-next-event">
          <h2 id="member-next-event">Nächster Termin</h2>
          <div className="member-group__card member-app__card">
            {eventList.status === 'loading' ? <p role="status">Termine werden geladen.</p>
              : eventList.status === 'error' ? <p role="alert">Termine konnten nicht geladen werden.</p>
              : nextEvent ? <>
                <button className="member-app__event" type="button" onClick={() => navigate({ tab: 'events', view: 'event', id: nextEvent.eventId })}>
                  <span className="visually-hidden">Termin öffnen: </span>
                  <span className="member-app__date" aria-hidden="true">
                    <span>{portalDatePart(nextEvent.startsAt, { month: 'short' }, timeZone)}</span>
                    <strong>{portalDatePart(nextEvent.startsAt, { day: '2-digit' }, timeZone)}</strong>
                  </span>
                  <span className="member-row__text"><strong>{nextEvent.title}</strong>
                    <span>{portalDateTime(nextEvent.startsAt, timeZone)}{nextEvent.locationName && ` · ${nextEvent.locationName}`}</span>
                    <span>{nextEvent.source === 'Course'
                      ? 'Kursbuchung · Bestätigt'
                      : nextEvent.myStatus === 'Confirmed' || nextEvent.myStatus === 'Declined' ? portalParticipationLabel(nextEvent.myStatus) : 'Ihre Rückmeldung fehlt'}</span>
                  </span>
                </button>
                {nextEvent.source !== 'Course' && renderParticipation(nextEvent)}
              </> : <p>Keine kommenden Termine</p>}
          </div>
        </section>
        {hasPublishedCourses && <>
          <section className="member-group" aria-labelledby="member-my-courses">
            <h2 id="member-my-courses">Meine Kurse</h2>
            <div className="member-group__card member-app__card">
              {myCourses.status === 'loading' ? <p role="status">Kurse werden geladen.</p>
                : activeOwnCourses.length === 0 ? <p>Keine eigenen Kursbuchungen</p>
                : <ul className="member-portal-list member-course-list">
                  {activeOwnCourses.map((enrollment) => {
                    const session = nextCourseSession(enrollment.sessions, now)
                    return <li key={enrollment.courseEnrollmentId} className="member-portal-item">
                      <strong>{enrollment.courseTitle}</strong>
                      {enrollment.isPayerGroupMember && <span>Teilnehmer: {enrollment.participantName ?? 'Person der Zahlergemeinschaft'}</span>}
                      <span>Status: {portalCourseStatusLabel(enrollment.status)}</span>
                      {session && <span>Nächster Termin: {portalDateTime(session.startsAt, timeZone)}</span>}
                      {enrollment.paymentStatus !== 'Paid' && enrollment.amountDue > 0 &&
                        <span>Offene Kursgebühr: {portalMoney(enrollment.amountDue, enrollment.currency)}</span>}
                      {enrollment.status === 'Offered' && <>
                        {enrollment.offerExpiresAt && <span>Bestätigung bis {portalDateTime(enrollment.offerExpiresAt, timeZone)}</span>}
                        <div className="profile-actions"><button className="dt-btn dt-btn--primary" type="button" disabled={busy}
                          onClick={() => void confirmOfferedCourse(enrollment.courseEnrollmentId)}><NavigationIcon name="check" />Platz bestätigen</button></div>
                      </>}
                    </li>
                  })}
                </ul>}
            </div>
          </section>
          <section className="member-group" aria-labelledby="member-available-courses">
            <h2 id="member-available-courses">Verfügbare Kurse</h2>
            <ul className="member-group__card">
              {memberCourses.status === 'loading' ? <li className="member-app__card"><p role="status">Kurse werden geladen.</p></li>
                : availablePreview.length === 0 ? <li className="member-app__card"><p>Keine verfügbaren Kurse mit freien Plätzen</p></li>
                : availablePreview.map((course) => {
                  const session = nextCourseSession(course.sessions, now)
                  return <MemberRow key={course.courseId} icon="courses" title={course.title}
                    detail={<>{session ? portalDateTime(session.startsAt, timeZone) : 'Termin folgt'} · Mitglieder {portalMoney(course.memberPrice, course.currency)} · Externe {portalMoney(course.externalPrice, course.currency)}</>}
                    extra={<span className="dt-badge dt-badge--green">{course.availableSpots} frei</span>}
                    onClick={() => { setEventsTab('courses'); openTab('events') }} />
                })}
              <MemberRow icon="courses" title="Alle Kurse anzeigen" detail="Vollständige Kursliste und Anmeldung"
                onClick={() => { setEventsTab('courses'); openTab('events') }} />
            </ul>
          </section>
        </>}
        <section className="member-group" aria-labelledby="member-for-you">
          <h2 id="member-for-you">Für Sie</h2>
          <ul className="member-group__card">
            {nextPoll && <MemberRow icon="poll" title={nextPoll.title} detail={`Abstimmung bis ${portalDateTime(nextPoll.closesAt, timeZone)}`}
              extra={<span className="dt-badge dt-badge--orange">Abstimmen</span>} onClick={() => openPoll(nextPoll.pollId)} />}
            {unreadRooms.map((room) => <MemberRow key={room.chatRoomId} icon="chat" title={room.name} detail={room.latestMessage?.body}
              extra={<span className="member-count">{room.unreadCount}<span className="visually-hidden"> ungelesen</span></span>}
              onClick={() => navigate({ tab: 'community', section: 'chat', view: 'room', id: room.chatRoomId })} />)}
            {history ? <MemberRow icon="wallet" title="Meine Beiträge" detail={paymentSummary}
              extra={openClaims.length ? <span className="dt-badge dt-badge--orange">Offen</span> : paid && <span className="dt-badge dt-badge--green">Bezahlt</span>}
              onClick={() => openTab('contributions')} /> : <li className="member-app__card">{renderPaymentStatus()}</li>}
          </ul>
        </section>
      </>}

      {activeTab === 'profile' && !view && <>
        <div className="member-group"><ul className="member-group__card"><li className="member-row">
          <MemberInitials name={name || organizationName} />
          <span className="member-row__text"><strong>{name || 'Mitglied'}</strong><span>{organizationName}</span><span>Mitgliedsnummer <span className="dt-cell-mono">{profile?.memberNumber ?? '–'}</span></span></span>
        </li></ul></div>
        <section className="member-group" aria-labelledby="member-own-data">
          <h2 id="member-own-data">Meine Daten</h2>
          <ul className="member-group__card">
            <MemberRow icon="administrators" title="Kontaktdaten" detail="Name, Telefon, Mobil, Adresse" onClick={() => navigate({ tab: 'profile', view: 'contact' })} />
            <MemberRow icon="card" title="Mitgliedsausweis" detail="Zur Prüfung am Eingang" extra={cardStatus.status === 'ready' && <span className={`dt-badge ${cardStatus.active ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{cardStatus.active ? 'Aktiv' : 'Ausgetreten'}</span>} onClick={() => navigate({ tab: 'profile', view: 'membershipCard' })} />
            <MemberRow icon="audit" title="Anträge" extra={openRequests > 0 && <span className="dt-badge dt-badge--orange">{openRequests} offen</span>}
              onClick={() => navigate({ tab: 'profile', view: 'requests' })} />
          </ul>
        </section>
        {(profile?.honors?.length ?? 0) > 0 && <section className="member-group" aria-labelledby="member-own-honors">
          <h2 id="member-own-honors">Ehrungen</h2>
          <ul className="member-group__card">
            {profile!.honors!.map((honor) => <MemberRow key={honor.honorId} icon="honors" title={honor.name}
              detail={<>{honor.description}{honor.description && honor.awardedAt && <br />}{honor.awardedAt && <>Verliehen am {contributionDate(honor.awardedAt)}</>}</>} />)}
          </ul>
        </section>}
        <section className="member-group" aria-labelledby="member-app-settings">
          <h2 id="member-app-settings">App</h2>
          <ul className="member-group__card">
            <MemberRow icon="notifications" title="Benachrichtigungen" onClick={() => navigate({ tab: 'profile', view: 'notifications' })} />
            <li><InstallAppButton row /></li>
            <MemberRow icon="help" title="Hilfe" href={MEMBER_APP_HELP_URL} external />
            <MemberRow icon="administration" title="Zur Administration" href="/" />
            <MemberRow icon="exits" title="Abmelden" onClick={() => void logout()} disabled={loggingOut} />
          </ul>
        </section>
        <p className="member-product"><img src="/favicon.png" alt="WeVerein-App-Icon" /><BrandWordmark /></p>
      </>}

      {view === 'contact' && profile && profileForm && <section className="member-portal-section" aria-label="Kontaktdaten">
        <form className="dt-form" onSubmit={(event) => void saveProfile(event)}>
          <div className="event-form-grid">
            <label className="dt-field"><span className="dt-field__label">Vorname</span><input className="dt-input" disabled={!profile.editableFields.includes('firstName')} value={profileForm.firstName} onChange={(event) => setProfileForm({ ...profileForm, firstName: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Nachname</span><input className="dt-input" disabled={!profile.editableFields.includes('lastName')} value={profileForm.lastName} onChange={(event) => setProfileForm({ ...profileForm, lastName: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Firma</span><input className="dt-input" disabled={!profile.editableFields.includes('companyName')} value={profileForm.companyName} onChange={(event) => setProfileForm({ ...profileForm, companyName: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Geburtsdatum</span><input className="dt-input" type="date" disabled={!profile.editableFields.includes('birthDate')} value={profileForm.birthDate} onChange={(event) => setProfileForm({ ...profileForm, birthDate: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Telefon</span><input className="dt-input" disabled={!profile.editableFields.includes('phone')} value={profileForm.phone} onChange={(event) => setProfileForm({ ...profileForm, phone: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Mobil</span><input className="dt-input" disabled={!profile.editableFields.includes('mobile')} value={profileForm.mobile} onChange={(event) => setProfileForm({ ...profileForm, mobile: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Straße</span><input className="dt-input" disabled={!profile.editableFields.includes('address')} value={profileForm.street} onChange={(event) => setProfileForm({ ...profileForm, street: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Postleitzahl</span><input className="dt-input" disabled={!profile.editableFields.includes('address')} value={profileForm.postalCode} onChange={(event) => setProfileForm({ ...profileForm, postalCode: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Ort</span><input className="dt-input" disabled={!profile.editableFields.includes('address')} value={profileForm.city} onChange={(event) => setProfileForm({ ...profileForm, city: event.target.value })} /></label>
          </div>
          <div className="profile-actions">
            <button className="dt-btn dt-btn--secondary" type="submit" disabled={busy || profile.editableFields.length === 0}><NavigationIcon name="save" />Eigene Daten speichern</button>
          </div>
        </form>
      </section>}

      {view === 'membershipCard' && <MemberMembershipCard onShowCheck={() => navigate({ tab: 'profile', view: 'membershipCardCheck' })} onStatus={(next) => setCardStatus({ status: next === 'error' ? 'error' : 'ready', active: next === 'active' })} />}
      {view === 'membershipCardCheck' && <MemberMembershipCardCheck onClose={() => closeView('membershipCardCheck')} />}
      {view === 'notifications' && <MemberNotifications timeZone={timeZone} open={id => void openNotice(id)} />}
      {view === 'notifications' && profile && <section className="member-portal-section" aria-label="Benachrichtigungen">
        <label className="dt-check"><input type="checkbox" checked={emailNotifications} onChange={(event) => setEmailNotifications(event.target.checked)} />E-Mail-Benachrichtigungen</label>
        <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void savePreferences()}><NavigationIcon name="save" />Einstellungen speichern</button></div>
      </section>}

      {(view === 'requests' || view === 'request') && detailsStatus === 'ready' && <section className="member-group" aria-label="Eigene Anträge">
        {requests.length === 0 ? <p className="member-group__card member-app__card">Es sind keine Anträge vorhanden. Über das Pluszeichen oben stellen Sie einen neuen Antrag.</p> : <ul className="member-group__card">
          {requests.map((request) => {
            const requestValue = readRequestAmount(request)
            return <MemberRow key={request.memberRequestId} icon="audit" title={requestTypeLabels[request.requestType] ?? request.requestType}
              detail={<>
                {portalDateTime(request.submittedAt, timeZone)}
                {request.payload.note && <><br />{request.payload.note}</>}
                {requestValue !== null && <><br />Betrag: {portalMoney(requestValue, 'EUR')}</>}
                {(request.attachments?.length ?? 0) > 0 && <><br />Belege: {request.attachments!.map((attachment, index) => <span key={attachment.memberRequestAttachmentId}>
                  {index > 0 && ', '}<a href={`/api/member-access/requests/${encodeURIComponent(request.memberRequestId)}/attachments/${encodeURIComponent(attachment.memberRequestAttachmentId)}`}
                    download={attachment.fileName}>{attachment.fileName}</a></span>)}</>}
                {request.decisionNote && <><br />Entscheidung: {request.decisionNote}</>}
              </>}
              extra={<span className={`dt-badge ${request.status === 'Approved' ? 'dt-badge--green' : request.status === 'Open' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{requestStatusLabels[request.status] ?? request.status}</span>} />
          })}
        </ul>}
      </section>}

      {activeTab === 'contributions' && <><section className="member-portal-section" aria-label="Zahlungen/Forderungen">
        <h2>Zahlungen/Forderungen</h2>
        {renderPaymentStatus()}
        {history && <>
        <h3>Forderungen</h3>
        {history.claims.length === 0 ? <p>Für Sie sind keine Beitragsforderungen erfasst.</p> : <PortalPaymentEntries
          label="Tabelle der Forderungen"
          columns={['Jahr', 'Bereich', 'Beitragsgruppe', 'Betrag', 'Status', 'Bezahlt am', 'Storniert am', 'Grund']}
          rows={history.claims.map((claim) => {
            const amount = portalMoney(claim.amount, claim.currency)
            const status = claimStatusLabel(claim.status)
            return { id: claim.contributionClaimId, title: `${claim.contributionGroupName} · ${claim.contributionYear}`, summary: `${amount} · ${status}`,
              cells: [String(claim.contributionYear), claim.groupName ?? 'Hauptverein', claim.contributionGroupName, amount, status,
                claim.paidAt ? portalDateTime(claim.paidAt, timeZone) : '–', claim.returnedAt ? portalDateTime(claim.returnedAt, timeZone) : '–', claim.failureReason ?? '–'] }
          })} />}
        <h3>Zahlungen und Stornierungen</h3>
        {history.payments.length === 0 ? <p>Für Sie sind keine SEPA-Abbuchungen oder Stornierungen erfasst.</p> : <PortalPaymentEntries
          label="Tabelle der Zahlungsereignisse"
          columns={['Datum', 'Art', 'Jahr', 'Bereich', 'Beitragsgruppe / Kurs', 'Betrag', 'Grund']}
          rows={history.payments.map((payment) => {
            const returned = payment.kind === 'Return'
            const date = portalDateTime(payment.occurredAt, timeZone)
            const kind = returned ? 'Stornierung' : 'Abbuchung'
            const amount = portalMoney(returned ? -payment.amount : payment.amount, payment.currency)
            const area = payment.source === 'Course' ? 'Kurs' : payment.groupName ?? 'Hauptverein'
            return { id: payment.contributionClaimEventId, title: `${kind} · ${area} · ${payment.contributionGroupName}`, summary: amount,
              cells: [date, kind, String(payment.contributionYear), area, payment.contributionGroupName, amount,
                payment.reason || (returned ? '–' : 'SEPA-Einzug')] }
          })} />}
        </>}
      </section>
      <section className="member-portal-section" aria-label="Zahlerübersicht">
        <h2>Zahlerübersicht</h2>
        <p>Zahlendes Mitglied: {overview.legacyExternalPayer ? `${overview.payerName} (bestehender externer Zahler; Klärung erforderlich)` : overview.payerName ?? 'Selbstzahlung'}</p>
        <h3>Beitragsgruppen</h3>
        {overview.contributions.length ? <ul>{overview.contributions.map((contribution, index) => <li key={`${contribution.name}-${contribution.validFrom}-${index}`}>{contribution.name} · ab {contributionDate(contribution.validFrom)}{contribution.validUntil && ` bis ${contributionDate(contribution.validUntil)}`}</li>)}</ul> : <p>Es sind keine Beitragsgruppen zugeordnet.</p>}
        <p>Zahlt für andere Mitglieder:</p>
        {overview.dependents.length ? <ul aria-label="Mitglieder, für die gezahlt wird">{overview.dependents.map((member, index) => <li key={`${member.name}-${index}`}>{member.name}</li>)}</ul> : <p>Es sind keine weiteren Mitglieder zugeordnet.</p>}
      </section></>}

      {activeTab === 'community' && <nav className="member-app__subnav" aria-label="Austausch">
        {communitySections.map((section) => <button key={section.id} type="button" className="dt-btn dt-btn--secondary"
          aria-current={communitySection === section.id ? 'page' : undefined} onClick={() => navigate({ tab: 'community', section: section.id }, true)}><NavigationIcon name={section.icon} />{section.label}</button>)}
      </nav>}
      {activeTab === 'community' && communitySection === 'polls' && detailsStatus === 'ready' && <section className="member-portal-section" aria-label="Abstimmungen">
        <h2>Abstimmungen</h2>
        {polls.length === 0 ? <p>Es sind keine Abstimmungen für Sie verfügbar.</p> : <ul className="member-portal-list">
          {polls.map((poll) => <li key={poll.pollId} className="member-portal-item">
            <strong>{poll.title}</strong>
            <span>{poll.status === 'Open' ? 'Geöffnet' : 'Abgeschlossen'} · {portalDateTime(poll.opensAt, overview?.timeZone)} bis {portalDateTime(poll.closesAt, overview?.timeZone)}</span>
            {poll.description && <span>{poll.description}</span>}
            {poll.status === 'Open' && !poll.hasVoted
              ? <div className="profile-actions"><button className="dt-btn dt-btn--primary" type="button" onClick={() => openPoll(poll.pollId)}><NavigationIcon name="poll" />Abstimmen</button></div>
              : poll.hasVoted && <span>Ihre Auswahl: {poll.options.filter((option) => poll.myOptionIds.includes(option.pollOptionId)).map((option) => option.text).join(', ')}</span>}
            {poll.results ? <PollResults results={poll.results} totalVotes={poll.totalVotes} />
              : poll.status === 'Open' && <span>Ergebnisse werden nach Ende der Abstimmung angezeigt.</span>}
          </li>)}
        </ul>}
      </section>}

      {activeTab === 'community' && communitySection === 'chat' && profile && <MemberChat memberId={profile.memberId} timeZone={timeZone}
        rooms={rooms} setRooms={setRooms} selectedId={view === 'room' ? route.id ?? '' : ''} onBack={goBack}
        onSelect={(id) => navigate({ tab: 'community', section: 'chat', view: 'room', id }, view === 'room')} />}
      {activeTab === 'community' && communitySection === 'forum' && <MemberForum timeZone={timeZone}
        threadId={view === 'thread' ? route.id ?? '' : ''} onBack={goBack}
        onOpen={(id, replace) => navigate({ tab: 'community', section: 'forum', ...(id && { view: 'thread', id }) }, replace)} />}
      {activeTab === 'community' && communitySection === 'files' && <MemberFiles key={view === 'folder' ? route.id : ''} timeZone={timeZone}
        folderId={view === 'folder' ? route.id ?? '' : ''}
        onOpen={(folder) => navigate({ tab: 'community', section: 'files', view: 'folder', id: folder.fileFolderId, title: folder.name })} />}

      {activeTab === 'contributions' && detailsStatus === 'ready' && <section className="member-portal-section" aria-label="Bankverbindung und SEPA-Mandat">
        <h2>Bankverbindung und SEPA-Mandat</h2>
        {paymentDetails.accounts.length === 0 ? <p>Es ist keine Bankverbindung hinterlegt.</p> : <ul>
          {paymentDetails.accounts.map((account) => <li key={account.memberBankAccountId}>{account.iban} · {account.accountHolder}</li>)}
        </ul>}
        <form className="dt-form" onSubmit={(event) => void saveBankAccount(event)}>
          <div className="event-form-grid">
            <label className="dt-field"><span className="dt-field__label">IBAN</span><input className="dt-input" required value={iban} onChange={(event) => setIban(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Kontoinhaber</span><input className="dt-input" required value={accountHolder} onChange={(event) => setAccountHolder(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">BIC (optional)</span><input className="dt-input" value={bic} onChange={(event) => setBic(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Bankname (optional)</span><input className="dt-input" value={bankName} onChange={(event) => setBankName(event.target.value)} /></label>
          </div>
          <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="submit" disabled={busy}><NavigationIcon name="save" />Bankverbindung speichern</button></div>
        </form>
        {paymentDetails.mandates.length === 0 ? <p>Es ist kein SEPA-Mandat erteilt.</p> : <ul>
          {paymentDetails.mandates.map((mandate) => <li key={mandate.directDebitMandateId}>{mandate.mandateReference} · Status: {mandate.status === 'Active' ? 'Aktiv' : mandate.status}{mandate.grantedAt && ` · erteilt am ${contributionDate(mandate.grantedAt)}`}{mandate.hasAuthorizationEvidence && ' · Nachweis gespeichert'}</li>)}
        </ul>}
        {paymentDetails.accounts.length > 0 && <div className="profile-actions">
          <label className="dt-field"><span className="dt-field__label">Bankverbindung für Mandat</span><select className="dt-select" value={selectedAccountId} onChange={(event) => setSelectedAccountId(event.target.value)}>
            {paymentDetails.accounts.map((account) => <option key={account.memberBankAccountId} value={account.memberBankAccountId}>{account.iban}</option>)}
          </select></label>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy || !selectedAccountId} onClick={() => void createMandate()}><NavigationIcon name="check" />SEPA-Mandat erteilen</button>
        </div>}
      </section>}

      {activeTab === 'events' && <>
      <nav className="member-app__subnav" aria-label="Termine und Kurse">
        <button type="button" className="dt-btn dt-btn--secondary" aria-current={eventsTab === 'overview' ? 'page' : undefined}
          onClick={() => setEventsTab('overview')}><NavigationIcon name="calendar" />Übersicht</button>
        <button type="button" className="dt-btn dt-btn--secondary" aria-current={eventsTab === 'courses' ? 'page' : undefined}
          onClick={() => setEventsTab('courses')}><NavigationIcon name="courses" />Kurse</button>
      </nav>
      {(eventsTab === 'overview' || view === 'event') && <><section className="member-portal-section" aria-label="Termine im Mitgliederbereich">
        <h2>Terminübersicht</h2>
        {eventList.status === 'loading' ? <p role="status">Termine werden geladen.</p>
          : eventList.status === 'error' ? <><p role="alert">Termine konnten nicht geladen werden.</p><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setEventList({ status: 'loading' }); void loadEvents() }}><NavigationIcon name="refresh" />Erneut laden</button></>
          : eventSelection && !linkedEvent ? <p role="alert">Der verlinkte Termin ist nicht verfügbar oder für Sie nicht freigegeben.</p> : linkedEvent ? <>
          <section className="member-portal-section" aria-label="Ausgewählter Termin">
            <h2>Ausgewählter Termin</h2>
            <ul className="member-portal-list">{renderEventCard(linkedEvent, true)}</ul>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setEventsTab('overview'); openTab('events') }}><NavigationIcon name="back" />Alle Termine anzeigen</button>
          </section>
        </> : <>
          <EventsCalendar events={filteredEvents} selected={selectedCalendarDay} today={today} view={calendarView} zone={calendarZone} canWrite={false} available onSelect={setCalendarDay} onToday={() => { const current = Date.now(); setNow(current); setCalendarDay(zonedInput(current, calendarZone).slice(0, 10)) }} onView={setCalendarView} onCreate={() => {}} onOpen={item => navigate({ tab: 'events', view: 'event', id: item.eventId })} renderDayEvents={items => <ul className="member-portal-list">{items.map(item => renderEventCard(item))}</ul>} filtersOpen={calendarSearchOpen} onToggleFilters={() => setCalendarSearchOpen(value => !value)} activeFilterCount={(calendarSearch.trim() ? 1 : 0) + (calendarVisibility ? 1 : 0)} filters={<>
            <label className="dt-field"><span className="dt-field__label">Termine durchsuchen</span><input ref={calendarSearchInput} className="dt-input" type="search" value={calendarSearch} onChange={event => setCalendarSearch(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Sichtbarkeit</span><select className="dt-select" value={calendarVisibility} onChange={event => setCalendarVisibility(event.target.value)}><option value="">Alle</option><option value="Public">Öffentlich</option><option value="Internal">Vereinsintern</option><option value="Group">Gruppenbezogen</option></select></label>
            {(calendarSearch.trim() || calendarVisibility) && <button className="event-calendar__reset" type="button" onClick={() => { setCalendarSearch(''); setCalendarVisibility('') }}>Filter zurücksetzen</button>}
          </>} />
          {calendarView === 'list' && (listEvents.length === 0 ? <p>Keine Termine im angezeigten Zeitraum gefunden.</p> : <ul className="member-portal-list">{listEvents.map(item => renderEventCard(item))}</ul>)}
        </>}
      </section>

      <CalendarSubscriptions />
      {detailsStatus === 'ready' && <section className="member-portal-section" aria-label="Sitzungen im Mitgliederbereich">
        <h2>Sitzungen &amp; Protokolle</h2>
        {meetings.length === 0 ? <p>Es sind keine Sitzungen für Sie freigegeben.</p> : <ul className="member-portal-list">
          {meetings.map((item) => <li key={item.meetingId} className="member-portal-item">
            <strong>{item.title}</strong>
            <span>{portalDateTime(item.startsAt, overview.timeZone)}{item.publishedAt && ` · veröffentlicht am ${portalDateTime(item.publishedAt, overview.timeZone)}`}</span>
            {(item.agendaItems?.length ?? 0) > 0 ? <><h3>Tagesordnung und Protokoll</h3><ol>{item.agendaItems!.map((entry) => <li key={entry.agendaItemId}>
              <strong>{entry.title}</strong>
              {entry.minutes && <p className="meeting-minutes">{entry.minutes}</p>}
              {item.resolutions.filter((resolution) => resolution.agendaItemId === entry.agendaItemId).map((resolution) => <p key={resolution.resolutionId}>{resolution.text} · Ergebnis: {resolution.result}</p>)}
            </li>)}</ol></> : item.agenda.length > 0 && <><h3>Tagesordnung</h3><ol>{item.agenda.map((entry, index) => <li key={`${entry}-${index}`}>{entry}</li>)}</ol></>}
            {item.minutes && <><h3>Protokoll</h3><p className="meeting-minutes">{item.minutes}</p></>}
            {item.resolutions.filter((resolution) => !resolution.agendaItemId).length > 0 && <><h3>Beschlüsse</h3><ul>{item.resolutions.filter((resolution) => !resolution.agendaItemId).map((resolution) => <li key={resolution.resolutionId}>{resolution.text} · Ergebnis: {resolution.result}</li>)}</ul></>}
            {item.videoMeetingUrl && <div className="profile-actions">
              <a className="dt-btn dt-btn--primary" href={item.videoMeetingUrl} target="_blank" rel="noopener noreferrer"><NavigationIcon name="integrations" />Videomeeting beitreten</a>
              <span className="dt-muted">Kamera- und Mikrofonberechtigungen werden beim externen Anbieter erteilt.</span>
            </div>}
            {item.attachments.length > 0 && <><h3>Anlagen</h3><ul>{item.attachments.map((attachment) => <li key={attachment.meetingAttachmentId}>
              <a href={`/api/member-access/meetings/${encodeURIComponent(item.meetingId)}/attachments/${encodeURIComponent(attachment.meetingAttachmentId)}`} download={attachment.fileName}>{attachment.fileName}</a>
            </li>)}</ul></>}
          </li>)}
        </ul>}
      </section>}</>}
      {eventsTab === 'courses' && view !== 'event' && <section className="member-portal-section" aria-label="Kurse im Mitgliederbereich">
        <h2>Kursangebot</h2>
        {memberCourses.status === 'loading' ? <p role="status">Kurse werden geladen.</p>
          : memberCourses.status === 'error' ? <>
            <p>Kurse konnten nicht geladen werden.</p>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void refreshMemberCourses()}><NavigationIcon name="refresh" />Erneut laden</button>
          </>
          : availableCourses.length === 0 ? <p>Es sind keine Kurse veröffentlicht.</p>
          : <ul className="member-portal-list">
            {availableCourses.map((course) => {
              const enrollment = enrollmentByCourse.get(course.courseId)
              const groupEnrollments = activeGroupCourses.filter((item) => item.courseId === course.courseId)
              const session = nextCourseSession(course.sessions, now)
              return <li key={course.courseId} className="member-portal-item">
                <strong>{course.title}</strong>
                <span>{course.category ? `${course.category} · ` : ''}{session ? portalDateTime(session.startsAt, timeZone) : 'Termin folgt'}{course.locationName ? ` · ${course.locationName}` : ''}</span>
                {course.description && <span>{course.description}</span>}
                <span>Mitgliederpreis: {portalMoney(course.memberPrice, course.currency)} · Externenpreis: {portalMoney(course.externalPrice, course.currency)}</span>
                <span>{course.availableSpots > 0 ? `${course.availableSpots} freie Plätze` : 'Ausgebucht'}</span>
                {enrollment && <>
                  <span className={`dt-badge ${enrollment.status === 'Confirmed' ? 'dt-badge--green' : enrollment.status === 'Offered' || enrollment.status === 'Waitlisted' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{portalCourseStatusLabel(enrollment.status)}</span>
                  {enrollment.status === 'Offered' && enrollment.offerExpiresAt && <span>Bestätigung bis {portalDateTime(enrollment.offerExpiresAt, timeZone)}</span>}
                  {enrollment.paymentStatus !== 'Paid' && enrollment.amountDue > 0 && <span>Offene Kursgebühr: {portalMoney(enrollment.amountDue, enrollment.currency)}</span>}
                  <div className="profile-actions">
                    {enrollment.status === 'Offered' && <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void confirmOfferedCourse(enrollment.courseEnrollmentId)}><NavigationIcon name="check" />Platz bestätigen</button>}
                    <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => { setError(''); setCancelCourseTarget(enrollment) }}>Stornieren</button>
                  </div>
                </>}
                {groupEnrollments.map((groupEnrollment) => <div key={groupEnrollment.courseEnrollmentId} className="member-course-group-entry">
                  <span>Teilnehmer: <strong>{groupEnrollment.participantName ?? 'Person der Zahlergemeinschaft'}</strong></span>
                  <span className={`dt-badge ${groupEnrollment.status === 'Confirmed' ? 'dt-badge--green' : groupEnrollment.status === 'Offered' || groupEnrollment.status === 'Waitlisted' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{portalCourseStatusLabel(groupEnrollment.status)}</span>
                  {groupEnrollment.status === 'Offered' && groupEnrollment.offerExpiresAt && <span>Bestätigung bis {portalDateTime(groupEnrollment.offerExpiresAt, timeZone)}</span>}
                  {groupEnrollment.paymentStatus !== 'Paid' && groupEnrollment.amountDue > 0 && <span>Offene Kursgebühr: {portalMoney(groupEnrollment.amountDue, groupEnrollment.currency)}</span>}
                  <div className="profile-actions">
                    {groupEnrollment.status === 'Offered' && <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void confirmOfferedCourse(groupEnrollment.courseEnrollmentId)}><NavigationIcon name="check" />Platz bestätigen</button>}
                    <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => { setError(''); setCancelCourseTarget(groupEnrollment) }}>Stornieren</button>
                  </div>
                </div>)}
                {!course.isRegistrationOpen ? <p className="dt-muted">Die Anmeldefrist ist abgelaufen.</p> : <div className="profile-actions">
                  <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void openBooking(course)}><NavigationIcon name="add" />{enrollment ? 'Personen mitbuchen' : 'Anmelden'}</button>
                </div>}
              </li>
            })}
          </ul>}
      </section>}
      </>}

      {sheetPoll && <MemberSheet title={sheetPoll.title} onClose={goBack}>
        {sheetPoll.description && <p>{sheetPoll.description}</p>}
        <p className="dt-muted">Offen bis {portalDateTime(sheetPoll.closesAt, timeZone)}. {sheetPoll.selectionMode !== 'Single' && 'Mehrere Antworten sind möglich. '}Ihre Stimme kann danach nicht geändert werden.</p>
        <fieldset className="member-choices"><legend className="visually-hidden">Ihre Auswahl</legend>
          {sheetPoll.options.map((option) => <label key={option.pollOptionId} className="member-choice">
            <input type={sheetPoll.selectionMode === 'Single' ? 'radio' : 'checkbox'} name={`poll-${sheetPoll.pollId}`}
              checked={(pollSelections[sheetPoll.pollId] ?? []).includes(option.pollOptionId)}
              onChange={() => togglePollOption(sheetPoll, option.pollOptionId)} /><strong>{option.text}</strong>
          </label>)}
        </fieldset>
        {error && <p role="alert" className="dt-error">{error}</p>}
        <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void votePoll(sheetPoll.pollId)}><NavigationIcon name="check" />Stimme abgeben</button>
      </MemberSheet>}

      {view === 'request' && <MemberSheet title="Neuer Antrag" onClose={goBack}>
        {requestStep === 'type' ? <form onSubmit={(event) => { event.preventDefault(); setRequestStep('details') }}>
          <fieldset className="member-choices"><legend>Was möchten Sie beantragen?</legend>
            {requestTypeHints.map(({ type, hint }) => <label key={type} className="member-choice">
              <input type="radio" name="request-type" checked={requestType === type} onChange={() => setRequestType(type)} />
              <span className="member-row__text"><strong>{requestTypeLabels[type]}</strong><span>{hint}</span></span>
            </label>)}
          </fieldset>
          <button className="dt-btn dt-btn--primary" type="submit"><NavigationIcon name="profile" />Weiter</button>
        </form> : <form onSubmit={(event) => void createRequest(event)}>
          <h3>{requestTypeLabels[requestType]}</h3>
          {requestType === 'DataChange' && <>
            <label className="dt-field"><span className="dt-field__label">Neues Telefon</span><input className="dt-input" type="tel" value={requestPhone} onChange={(event) => setRequestPhone(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Neue Mobilnummer</span><input className="dt-input" type="tel" value={requestMobile} onChange={(event) => setRequestMobile(event.target.value)} /></label>
          </>}
          <label className="dt-field"><span className="dt-field__label">Anliegen{requestType === 'ExpenseReimbursement' && ' *'}</span><textarea className="dt-input" rows={3} maxLength={requestType === 'ExpenseReimbursement' ? 1000 : undefined} value={requestNote} onChange={(event) => setRequestNote(event.target.value)} /></label>
          {requestType === 'ExpenseReimbursement' && <>
            <label className="dt-field"><span className="dt-field__label">Betrag in Euro *</span><input className="dt-input" type="text" inputMode="decimal" placeholder="z. B. 45,00" value={requestAmount} onChange={(event) => setRequestAmount(event.target.value)} /></label>
            <div className="dt-field"><span className="dt-field__label">Belege (PDF oder JPG/JPEG, höchstens 5 Dateien mit je 10 MiB) *</span>
              <input aria-label="Belege auswählen" type="file" accept=".pdf,.jpg,.jpeg,application/pdf,image/jpeg" multiple disabled={requestFiles.length >= 5} onChange={selectRequestFiles} />
              {requestFiles.length > 0 && <ul aria-label="Ausgewählte Belege">{requestFiles.map((file, index) => <li key={`${file.name}-${index}`}>
                {file.name} · {attachmentSize(file.size)} <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setRequestFiles((current) => current.filter((_, position) => position !== index))}>Entfernen</button>
              </li>)}</ul>}
            </div>
          </>}
          {error && <p role="alert" className="dt-error">{error}</p>}
          <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}><NavigationIcon name="send" />Antrag einreichen</button>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => { setError(''); setRequestStep('type') }}><NavigationIcon name="back" />Antragstyp ändern</button>
        </form>}
      </MemberSheet>}

      {bookingCourse && <MemberSheet title={bookingCourse.title} onClose={() => { setBookingCourse(null); setBookingAnswers({}); setBookingTargets([]); setError('') }}>
        {bookingCourse.description && <p>{bookingCourse.description}</p>}
        <p className="dt-muted">Mitgliederpreis: {portalMoney(bookingCourse.memberPrice, bookingCourse.currency)} · Externenpreis: {portalMoney(bookingCourse.externalPrice, bookingCourse.currency)}</p>
        {bookingCourse.sessions.length > 0 && <p>Termine: {bookingCourse.sessions.map((session) => portalDateTime(session.startsAt, timeZone)).join(', ')}</p>}
        <p className="dt-muted">{enrollmentByCourse.has(bookingCourse.courseId)
          ? 'Sie sind für diesen Kurs bereits angemeldet. Sie können zusätzlich Personen aus Ihrer Zahlergemeinschaft mitbuchen.'
          : 'Die Buchung erfolgt für Sie selbst zum Mitgliederpreis. Zusätzlich können Sie Personen aus Ihrer Zahlergemeinschaft mitbuchen.'} Die Kursgebühr erscheint anschließend als offene Forderung unter „Meine Kurse“.</p>
        <form onSubmit={(event) => void submitBooking(event)}>
          {bookablePayerGroupFor(bookingCourse.courseId).length > 0 && <fieldset className="member-choices">
            <legend>Weitere Personen der Zahlergemeinschaft mitbuchen</legend>
            {bookablePayerGroupFor(bookingCourse.courseId).map((person) => <label key={person.memberId} className="member-choice">
              <input type="checkbox" checked={bookingTargets.includes(person.memberId)}
                onChange={() => toggleBookingTarget(person.memberId)} />
              <span className="member-row__text"><strong>{person.displayName}</strong>
                {person.memberNumber && <span>Mitgliedsnummer {person.memberNumber}</span>}</span>
            </label>)}
          </fieldset>}
          {bookablePayerGroupFor(bookingCourse.courseId).length === 0 && <p className="dt-muted">Für Ihre Zahlergemeinschaft sind keine weiteren Personen buchbar.</p>}
          {bookingCourse.formFields.map((field) => <label className="dt-field" key={field.key}>
            <span className="dt-field__label">{field.label}{field.required && ' *'}</span>
            {field.type === 'Checkbox'
              ? <span className="dt-check"><input type="checkbox" required={field.required} checked={bookingAnswers[field.key] === 'true'} onChange={(event) => setBookingAnswers({ ...bookingAnswers, [field.key]: event.target.checked ? 'true' : 'false' })} />{field.label}</span>
              : field.type === 'Textarea'
                ? <textarea className="dt-input" rows={3} required={field.required} value={bookingAnswers[field.key] ?? ''} onChange={(event) => setBookingAnswers({ ...bookingAnswers, [field.key]: event.target.value })} />
                : <input className="dt-input" type={field.type === 'Date' ? 'date' : field.type === 'Email' ? 'email' : 'text'} required={field.required} value={bookingAnswers[field.key] ?? ''} onChange={(event) => setBookingAnswers({ ...bookingAnswers, [field.key]: event.target.value })} />}
          </label>)}
          {error && <p role="alert" className="dt-error">{error}</p>}
          <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}><NavigationIcon name="check" />Kursanmeldung absenden</button>
        </form>
      </MemberSheet>}

      {cancelCourseTarget && <MemberSheet title="Kursbuchung stornieren" onClose={() => { setCancelCourseTarget(null); setError('') }}>
        <p><strong>{cancelCourseTarget.courseTitle}</strong></p>
        <p>Bei einer bestätigten Buchung wird der im Kurs festgelegte Stornobetrag berücksichtigt. Die Erstattung erfolgt außerhalb des Systems.</p>
        {error && <p role="alert" className="dt-error">{error}</p>}
        <div className="profile-actions">
          <button className="dt-btn dt-btn--danger" type="button" disabled={busy} onClick={() => void cancelMemberCourse()}><NavigationIcon name="close" />Stornierung bestätigen</button>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => { setCancelCourseTarget(null); setError('') }}>Abbrechen</button>
        </div>
      </MemberSheet>}
      </div>
    </> : <div className="dt-card dt-access-card">
    {!passwordResetView && <div>
      <LoginOrganization />
      <p className="dt-kicker">Mitgliederbereich</p>
      <h1 ref={pageTitle} tabIndex={-1}>{token ? 'Einladung annehmen' : 'Mitgliederanmeldung'}<span className="dt-dot">.</span></h1>
    </div>}
    {passwordResetView
      ? <PasswordReset area="members" token={resetToken} requested={resetRequested} onDone={() => window.location.assign('/?mitgliederbereich=1')} />
      : <><form className="dt-form" onSubmit={(event) => void submit(event)}>
      {!token && <label className="dt-field"><span className="dt-field__label">E-Mail</span><input className="dt-input" type="email" required autoComplete="username" value={email} onChange={(event) => setEmail(event.target.value)} /></label>}
      <label className="dt-field"><span className="dt-field__label">Passwort</span><input className="dt-input" type="password" required minLength={12} autoComplete={token ? 'new-password' : 'current-password'} value={password} onChange={(event) => setPassword(event.target.value)} /></label>
      {token && <label className="dt-field"><span className="dt-field__label">Passwort bestätigen</span><input className="dt-input" type="password" required minLength={12} autoComplete="new-password" value={confirmation} onChange={(event) => setConfirmation(event.target.value)} /></label>}
      {!token && <a className="login-link" href="/?mitgliederbereich=1&passwort-vergessen=1">Passwort vergessen?</a>}
      <button className="dt-btn dt-btn--primary" disabled={busy} type="submit"><NavigationIcon name={token ? 'unlock' : 'login'} />{token ? 'Zugang aktivieren' : 'Anmelden'}</button>
    </form>
      {error && <p role="alert" className="dt-error">{error}</p>}
    </>}
  </div>}
  </main></div>
}
