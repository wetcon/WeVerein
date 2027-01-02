import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import LocationInput from './LocationInput'
import { applyEndTimeChange } from './localDateTime'
import EventsCalendar from './EventsCalendar'
import type { CalendarView } from './eventCalendarTime'
import { addCalendarDays, calendarMonthDays, calendarPeriod, startOfZonedDay, zonedCandidates, zonedInput, zoneOffset } from './eventCalendarTime'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type EventItem = {
  cancelledAt?: string
  cancellationReason?: string
  eventId: string
  title: string
  startsAt: string
  endsAt: string
  description: string | null
  locationId: string | null
  locationName: string | null
  visibility: string
  targetGroupIds: string[]
  capacity: number | null
  organizerId: string | null
  confirmedCount: number
  declinedCount: number
}
type EventList = { items: EventItem[]; totalCount: number; timeZone: string }
type LocationItem = { locationId: string; name: string; address: string | null; capacity: number | null; isBookable: boolean; isActive: boolean }
type GroupOption = { groupId: string; name: string }
type Participation = { eventParticipationId: string; eventId: string; memberId: string; memberName: string; status: string; respondedAt: string }
type ParticipationList = { eventId: string; capacity: number | null; confirmedCount: number; declinedCount: number; items: Participation[] }
type InvitationPreview = {
  eventId: string
  title: string
  startsAt: string
  endsAt: string
  isResend: boolean
  recipientCount: number
  skippedCount: number
  recipients: { name: string; email: string }[]
  skipped: { name: string; email: string | null; reason: string }[]
}
type InvitationResult = { eventInvitationId: string; recipientCount: number; sentCount: number; failedCount: number; skippedCount: number; status: string }
type EventDraft = {
  eventId?: string
  title: string
  description: string
  startsAtLocal: string
  endsAtLocal: string
  suggestedEndsAtLocal?: string
  locationName: string
  visibility: string
  targetGroupIds: string[]
  capacity: string
}
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  initialEventId?: string | null
  canRead: boolean
  canWrite: boolean
  permissions: string[]
  busy: boolean
  onLogout: () => void
  onNavigateMembers: () => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
}

/** Führt eine JSON-API-Anfrage aus und liefert verständliche Fehlermeldungen. */
async function api<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    try {
      const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
      message = Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? message
    } catch { /* Standardmeldung verwenden */ }
    throw new Error(message)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Formatiert einen Zeitpunkt in der Zeitzone der Organisation. */
function formatDateTime(value: string, timeZone: string) {
  try {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value))
  } catch {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
  }
}

/** Liefert die deutsche Bezeichnung einer Terminsichtbarkeit. */
function visibilityLabel(value: string) {
  return value === 'Public' ? 'Öffentlich' : value === 'Group' ? 'Gruppenbezogen' : 'Vereinsintern'
}

/** Liefert die deutsche Bezeichnung eines Teilnahmestatus. */
function participationLabel(value: string) {
  return value === 'Confirmed' ? 'Bestätigt' : value === 'Declined' ? 'Abgesagt' : 'Offen'
}

function emptyDraft(): EventDraft {
  return {
    title: '', description: '', startsAtLocal: '', endsAtLocal: '', locationName: '',
    visibility: 'Internal', targetGroupIds: [], capacity: '',
  }
}

/** Zeigt Termine als Kalenderliste mit Pflege, Sichtbarkeit und Teilnahmeübersicht. */
export default function EventsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, initialEventId, canRead, canWrite, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [events, setEvents] = useState<EventItem[]>([])
  const [total, setTotal] = useState(0)
  const [timeZone, setTimeZone] = useState('')
  const [calendarView, setCalendarView] = useState<CalendarView>('list')
  const [selectedDay, setSelectedDay] = useState(() => new Date().toISOString().slice(0, 10))
  const [calendarDateOnly, setCalendarDateOnly] = useState<string | null>(null)
  const [detailsEvent, setDetailsEvent] = useState<EventItem | null>(null)
  const detailsTrigger = useRef<HTMLElement | null>(null)
  const [startChoice, setStartChoice] = useState('')
  const [endChoice, setEndChoice] = useState('')
  const [locations, setLocations] = useState<LocationItem[]>([])
  const [groups, setGroups] = useState<GroupOption[]>([])
  const [search, setSearch] = useState('')
  const [searchOpen, setSearchOpen] = useState(false)
  const searchInput = useRef<HTMLInputElement | null>(null)
  const [visibilityFilter, setVisibilityFilter] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [refresh, setRefresh] = useState(0)
  const [draft, setDraft] = useState<EventDraft | null>(null)
  const [saving, setSaving] = useState(false)
  const [cancelTarget, setCancelTarget] = useState<EventItem | null>(null)
  const [deleteTarget, setDeleteTarget] = useState<EventItem | null>(null)
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState('')
  const [loadedAt, setLoadedAt] = useState(Date.now)
  const [now, setNow] = useState(Date.now)

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60_000)
    return () => window.clearInterval(timer)
  }, [])

  useEffect(() => {
    if (searchOpen) searchInput.current?.focus()
  }, [searchOpen])

  /** Übernimmt einen Wert des Beginn-Felds; Zwischenwerte der Segment-Eingabe bleiben unbeachtet, Leeren setzt beide Felder zurück. */
  function applyStartValue(raw: string) {
    if (!draft) return
    if (raw === '') setDraft({ ...draft, startsAtLocal: '', endsAtLocal: '' })
    else if (raw !== draft.startsAtLocal && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(raw) && Number.isFinite(Date.parse(`${raw}:00Z`))) {
      const suggested = new Date(Date.parse(`${raw}:00Z`) + 3_600_000).toISOString().slice(0, 16)
      const keepManual = Boolean(draft.endsAtLocal) && draft.endsAtLocal !== draft.suggestedEndsAtLocal
      setDraft({ ...draft, startsAtLocal: raw, endsAtLocal: keepManual ? draft.endsAtLocal : suggested, suggestedEndsAtLocal: suggested })
      setStartChoice(''); setEndChoice('')
    }
  }

  /** Übernimmt einen gültigen Wert des Ende-Felds; Zwischenwerte der Segment-Eingabe bleiben unbeachtet. */
  function applyEndValue(raw: string) {
    if (!draft) return
    if (raw === '') setDraft({ ...draft, endsAtLocal: '' })
    else if (raw !== draft.endsAtLocal && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(raw)) { setDraft(applyEndTimeChange(draft, raw)); setEndChoice('') }
  }

  /** Sagt ausschließlich den im Dialog bestätigten Termin ab. */
  async function cancelEvent(reason: string) {
    if (!cancelTarget || saving) return
    setSaving(true); setError('')
    try {
      await api(`/api/events/${cancelTarget.eventId}/cancel`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmed: true, reason }) })
      setCancelTarget(null); setDraft(null); setNotice('Der Termin wurde abgesagt.'); setRefresh(value => value + 1)
    } catch { setError('Der Termin konnte nicht abgesagt werden. Bitte prüfen Sie den aktuellen Stand.') }
    finally { setSaving(false) }
  }

  /** Öffnet die Löschbestätigung für einen Termin. */
  function openDelete(item: EventItem) {
    setDeleteTarget(item); setDeleteError(''); setError(''); setNotice('')
  }

  /** Schließt die Löschbestätigung, solange nicht gelöscht wird. */
  function closeDelete() {
    if (deleting) return
    setDeleteTarget(null); setDeleteError('')
  }

  /** Löscht den bestätigten Termin samt abhängiger Daten und lädt die Übersicht neu. */
  async function removeEvent() {
    if (!deleteTarget || deleting) return
    setDeleting(true); setDeleteError('')
    try {
      await api<void>(`/api/events/${encodeURIComponent(deleteTarget.eventId)}?confirmed=true`, { method: 'DELETE' })
      setDeleteTarget(null); setNotice('Der Termin wurde gelöscht.'); setRefresh(value => value + 1)
    } catch (cause) {
      setDeleteError(cause instanceof Error ? cause.message : 'Der Termin konnte nicht gelöscht werden.')
    } finally { setDeleting(false) }
  }
  const [participationEvent, setParticipationEvent] = useState<EventItem | null>(null)
  const [participationStatus, setParticipationStatus] = useState('')
  const [participations, setParticipations] = useState<ParticipationList | null>(null)
  const [loadingParticipations, setLoadingParticipations] = useState(false)
  const [calendarError, setCalendarError] = useState('')
  const [participationError, setParticipationError] = useState('')
  const [handledInitialEventId, setHandledInitialEventId] = useState<string | null>(null)
  const [invitationEvent, setInvitationEvent] = useState<EventItem | null>(null)
  const [invitationPreview, setInvitationPreview] = useState<InvitationPreview | null>(null)
  const [invitationLoading, setInvitationLoading] = useState(false)
  const [invitationError, setInvitationError] = useState('')
  const [invitationConfirmed, setInvitationConfirmed] = useState(false)
  const [invitationSending, setInvitationSending] = useState(false)

  useEffect(() => {
    if (!canRead || !timeZone || !initialEventId || handledInitialEventId === initialEventId) return
    let active = true
    api<EventItem>(`/api/events/${encodeURIComponent(initialEventId)}`)
      .then((item) => {
        if (!active) return
        if (canWrite) editEvent(item)
        else openParticipations(item)
        setHandledInitialEventId(initialEventId)
      })
      .catch((cause: unknown) => {
        if (!active) return
        setError(cause instanceof Error ? cause.message : 'Der Termin konnte nicht geladen werden.')
        setHandledInitialEventId(initialEventId)
      })
    return () => { active = false }
  }, [canRead, canWrite, initialEventId, handledInitialEventId, timeZone])

  useEffect(() => {
    if (!canRead) return
    const abort = new AbortController()
    api<EventList>('/api/events?page=1&pageSize=1', { signal: abort.signal })
      .then((result) => { setTimeZone(result.timeZone); setSelectedDay(zonedInput(Date.now(), result.timeZone).slice(0, 10)) })
      .catch((cause: unknown) => { if (!abort.signal.aborted) { setError(cause instanceof Error ? cause.message : 'Die Zeitzone konnte nicht geladen werden.'); setLoading(false) } })
    return () => abort.abort()
  }, [canRead])

  const calendarRange = calendarPeriod(selectedDay, calendarView)
  const monthDays = calendarView === 'month' ? calendarMonthDays(selectedDay) : []
  const rangeStart = monthDays[0] ?? calendarRange.start
  const rangeEnd = monthDays.length ? addCalendarDays(monthDays[monthDays.length - 1], 1) : calendarRange.end

  useEffect(() => {
    if (!canRead || !timeZone) return
    const abort = new AbortController()
    setLoading(true); setEvents([]); setCalendarError('')
    /** Lädt alle Seiten des gewünschten Zeitraums, bevor ein vollständiges Ergebnis angezeigt wird. */
    async function load() {
      const query = new URLSearchParams({ page: '1', pageSize: '100', overlapsFrom: new Date(startOfZonedDay(rangeStart, timeZone)).toISOString(), overlapsUntil: new Date(startOfZonedDay(rangeEnd, timeZone)).toISOString() })
      if (search.trim()) query.set('search', search.trim())
      if (visibilityFilter) query.set('visibility', visibilityFilter)
      const first = await api<EventList>(`/api/events?${query}`, { signal: abort.signal })
      const items = [...first.items]
      for (let page = 2; items.length < first.totalCount; page++) {
        query.set('page', String(page))
        const next = await api<EventList>(`/api/events?${query}`, { signal: abort.signal })
        if (!next.items.length) throw new Error('Die Terminliste konnte nicht vollständig geladen werden.')
        items.push(...next.items)
      }
      if (!abort.signal.aborted) { setLoadedAt(Date.now()); setEvents(items); setTotal(first.totalCount) }
    }
    load()
      .catch((cause: unknown) => { if (!abort.signal.aborted) { setEvents([]); setCalendarError(cause instanceof Error ? cause.message : 'Termine konnten nicht geladen werden.') } })
      .finally(() => { if (!abort.signal.aborted) setLoading(false) })
    return () => abort.abort()
  }, [canRead, timeZone, rangeStart, rangeEnd, search, visibilityFilter, refresh])

  useEffect(() => {
    if (!canRead) return
    Promise.all([
      api<LocationItem[]>('/api/locations').catch(() => []),
      api<GroupOption[]>('/api/events/groups').catch(() => []),
    ]).then(([nextLocations, nextGroups]) => { setLocations(nextLocations); setGroups(nextGroups) })
  }, [canRead])

  useEffect(() => {
    if (!draft && !participationEvent && !invitationEvent && !deleteTarget) return
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return
      if (!saving) setDraft(null)
      if (!loadingParticipations) setParticipationEvent(null)
      if (!invitationSending) setInvitationEvent(null)
      if (!deleting) { setDeleteTarget(null); setDeleteError('') }
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [draft, participationEvent, invitationEvent, deleteTarget, saving, loadingParticipations, invitationSending, deleting])

  useEffect(() => {
    if (!participationEvent) { setParticipations(null); return }
    const abort = new AbortController()
    const query = participationStatus ? `?status=${encodeURIComponent(participationStatus)}` : ''
    setLoadingParticipations(true); setParticipationError('')
    api<ParticipationList>(`/api/events/${encodeURIComponent(participationEvent.eventId)}/participations${query}`, { signal: abort.signal })
      .then(setParticipations)
      .catch((cause: unknown) => { if (!abort.signal.aborted) setParticipationError(cause instanceof Error ? cause.message : 'Teilnahmen konnten nicht geladen werden.') })
      .finally(() => { if (!abort.signal.aborted) setLoadingParticipations(false) })
    return () => abort.abort()
  }, [participationEvent, participationStatus])

  /** Öffnet einen neuen oder vorhandenen Termin zur Bearbeitung. */
  function editEvent(item?: EventItem) {
    setError(''); setNotice('')
    setCalendarDateOnly(null); setStartChoice(item ? new Date(item.startsAt).toISOString() : ''); setEndChoice(item ? new Date(item.endsAt).toISOString() : '')
    setDraft(item ? {
      eventId: item.eventId, title: item.title, description: item.description ?? '',
      startsAtLocal: zonedInput(item.startsAt, timeZone), endsAtLocal: zonedInput(item.endsAt, timeZone),
      locationName: item.locationName ?? '', visibility: item.visibility,
      targetGroupIds: item.targetGroupIds, capacity: item.capacity?.toString() ?? '',
    } : emptyDraft())
  }

  /** Öffnet die Terminanlage mit dem ausgewählten Tag und gegebenenfalls einer Beginnzeit. */
  function createFromCalendar(day: string, time?: string) {
    setError(''); setNotice(''); setStartChoice(''); setEndChoice(''); setCalendarDateOnly(time ? null : day)
    if (!time) { setDraft(emptyDraft()); return }
    const startsAtLocal = `${day}T${time}`
    const suggested = new Date(Date.parse(`${startsAtLocal}:00Z`) + 3_600_000).toISOString().slice(0, 16)
    setDraft({ ...emptyDraft(), startsAtLocal, endsAtLocal: suggested, suggestedEndsAtLocal: suggested })
  }

  /** Öffnet die Details und merkt sich das auslösende Bedienelement für die Fokusrückgabe. */
  function showDetails(item: EventItem) {
    detailsTrigger.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
    setDetailsEvent(item)
  }

  /** Schließt die Details und führt den Tastaturfokus zum auslösenden Element zurück. */
  function closeDetails() {
    setDetailsEvent(null)
    requestAnimationFrame(() => { if (detailsTrigger.current?.isConnected) detailsTrigger.current.focus() })
  }

  /** Speichert einen Termin nach serverseitiger Prüfung. */
  async function saveEvent(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setSaving(true); setError('')
    try {
      const starts = zonedCandidates(draft.startsAtLocal, timeZone), ends = zonedCandidates(draft.endsAtLocal, timeZone)
      if (!starts.length || !ends.length) throw new Error('Beginn oder Ende ist in der Organisationszeitzone ungültig. Bitte wählen Sie eine gültige Uhrzeit.')
      if ((starts.length > 1 && !startChoice) || (ends.length > 1 && !endChoice)) throw new Error('Bitte wählen Sie den UTC-Versatz für die doppelt vorkommende Uhrzeit.')
      const start = starts.length === 1 ? starts[0] : starts.find(value => value === Date.parse(startChoice))
      const end = ends.length === 1 ? ends[0] : ends.find(value => value === Date.parse(endChoice))
      if (start === undefined || end === undefined) throw new Error('Bitte wählen Sie den gültigen UTC-Versatz.')
      const payload = {
        title: draft.title,
        description: draft.description || null,
        startsAt: new Date(start).toISOString(),
        endsAt: new Date(end).toISOString(),
        locationName: draft.locationName.trim(),
        visibility: draft.visibility,
        targetGroupIds: draft.visibility === 'Group' ? draft.targetGroupIds : [],
        capacity: draft.capacity ? Number(draft.capacity) : null,
      }
      await api(draft.eventId ? `/api/events/${encodeURIComponent(draft.eventId)}` : '/api/events', {
        method: draft.eventId ? 'PATCH' : 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload),
      })
      setDraft(null)
      setSelectedDay(draft.startsAtLocal.slice(0, 10))
      setNotice('Der Termin wurde gespeichert.')
      setRefresh((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Termin konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Öffnet die Teilnehmerübersicht eines Termins. */
  function openParticipations(item: EventItem) {
    setParticipationStatus(''); setParticipationError(''); setParticipations(null)
    setParticipationEvent(item)
  }

  /** Lädt Empfänger und übersprungene Mitglieder für eine Termineinladung. */
  async function openInvitation(item: EventItem) {
    setInvitationEvent(item); setInvitationPreview(null); setInvitationError('')
    setInvitationConfirmed(false); setInvitationSending(false); setInvitationLoading(true)
    try {
      const preview = await api<InvitationPreview>(`/api/events/${encodeURIComponent(item.eventId)}/invitation-preview`)
      setInvitationPreview(preview)
    } catch (cause) {
      setInvitationError(cause instanceof Error ? cause.message : 'Die Einladungsvorschau konnte nicht geladen werden.')
    } finally {
      setInvitationLoading(false)
    }
  }

  /** Versendet die bestätigte Termineinladung an den geprüften Empfängerkreis. */
  async function sendInvitation() {
    if (!invitationEvent || !invitationConfirmed) return
    setInvitationSending(true); setInvitationError('')
    try {
      const result = await api<InvitationResult>(`/api/events/${encodeURIComponent(invitationEvent.eventId)}/invitations`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ confirmed: true }),
      })
      setInvitationEvent(null)
      setNotice(`Termineinladung versendet: ${result.sentCount} erfolgreich, ${result.failedCount} fehlgeschlagen, ${result.skippedCount} übersprungen.`)
    } catch (cause) {
      setInvitationError(cause instanceof Error ? cause.message : 'Die Termineinladung konnte nicht versendet werden.')
    } finally {
      setInvitationSending(false)
    }
  }

  if (!canRead) {
    return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header><div className="dt-content"><section className="dt-card"><p role="alert">Keine Leseberechtigung für Termine.</p></section></div></main></div>
  }

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      meetingsActive="events"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Termine</p><h1>Termine<span className="dt-dot">.</span></h1></div>
        {canWrite && timeZone && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editEvent()}>Termin anlegen</button>}
      </header>
      <div className="dt-content">
        {notice && !draft && !invitationEvent && <p className="dt-success" role="status">{notice}</p>}
        {error && !draft && !invitationEvent && <p className="dt-error" role="alert">{error}</p>}
        {timeZone && <EventsCalendar events={events} selected={selectedDay} today={zonedInput(now, timeZone).slice(0, 10)} view={calendarView} zone={timeZone} canWrite={canWrite} available={!loading && !calendarError} onSelect={setSelectedDay} onToday={() => { const current = Date.now(); setNow(current); setSelectedDay(zonedInput(current, timeZone).slice(0, 10)) }} onView={setCalendarView} onCreate={createFromCalendar} onOpen={item => showDetails(item as EventItem)} filtersOpen={searchOpen} onToggleFilters={() => setSearchOpen(value => !value)} activeFilterCount={(search.trim() ? 1 : 0) + (visibilityFilter ? 1 : 0)} filters={<>
          <label className="dt-field"><span className="dt-field__label">Termine durchsuchen</span><input ref={searchInput} className="dt-input" type="search" value={search} onChange={(event) => setSearch(event.target.value)} /></label>
          <label className="dt-field"><span className="dt-field__label">Sichtbarkeit</span><select className="dt-select" value={visibilityFilter} onChange={(event) => setVisibilityFilter(event.target.value)}>
            <option value="">Alle</option><option value="Public">Öffentlich</option><option value="Internal">Vereinsintern</option><option value="Group">Gruppenbezogen</option>
          </select></label>
          {(search.trim() || visibilityFilter) && <button className="event-calendar__reset" type="button" onClick={() => { setSearch(''); setVisibilityFilter('') }}>Filter zurücksetzen</button>}
        </>} />}
        {loading && <p role="status">Termine werden geladen.</p>}
        {calendarError && <p className="dt-error" role="alert">{calendarError}</p>}
        {calendarView === 'list' && !loading && !calendarError && <section className="dt-tablecard" aria-label="Terminliste">
          <div className="dt-tablecard__head"><span>{total} Termine</span></div>
          {events.length === 0 ? <p className="dt-muted">Keine Termine gefunden.</p> : <div className="dt-table-scroll"><table className="dt-table">
            <thead><tr><th>Titel</th><th>Beginn</th><th>Ende</th><th>Ort</th><th>Sichtbarkeit</th><th>Kapazität</th><th>Teilnahmen</th><th>Aktionen</th></tr></thead>
            <tbody>{events.map((item) => <tr key={item.eventId}>
              <td className="dt-cell-strong"><button className="event-calendar__title" type="button" onClick={() => showDetails(item)}>{item.title}</button>{item.cancelledAt && <p>Abgesagt{item.cancellationReason && `: ${item.cancellationReason}`}</p>}</td>
              <td>{formatDateTime(item.startsAt, timeZone)}</td>
              <td>{formatDateTime(item.endsAt, timeZone)}</td>
              <td>{item.locationName ?? '–'}</td>
              <td><span className={`dt-badge ${item.visibility === 'Public' ? 'dt-badge--green' : item.visibility === 'Group' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{visibilityLabel(item.visibility)}</span></td>
              <td>{item.capacity ?? 'Unbegrenzt'}</td>
              <td>{item.confirmedCount} bestätigt · {item.declinedCount} abgesagt</td>
              <td className="member-table-actions">
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => openParticipations(item)}>Teilnahmen</button>
                {canWrite && !item.cancelledAt && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void openInvitation(item)}>Einladen</button>}
                {canWrite && !item.cancelledAt && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => editEvent(item)}>Bearbeiten</button>}
                {canWrite && !item.cancelledAt && Date.parse(item.endsAt) > loadedAt && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setError(''); setCancelTarget(item) }}>Termin absagen</button>}
                {canWrite && <button className="dt-btn dt-btn--danger" type="button" onClick={() => openDelete(item)}>Löschen</button>}
              </td>
            </tr>)}</tbody>
          </table></div>}
        </section>}
      </div>
    </main>
    {detailsEvent && <dialog className="dt-modal" aria-labelledby="event-detail-title" ref={element => { if (element && !element.open) element.showModal() }} onCancel={event => { event.preventDefault(); closeDetails() }}>
      <div className="dt-modal__head"><div><p className="dt-kicker">Termin</p><h2 id="event-detail-title">{detailsEvent.title}<span className="dt-dot">.</span></h2></div><button className="dt-modal__close" type="button" aria-label="Details schließen" onClick={closeDetails}>×</button></div>
      <div className="dt-modal__body event-calendar__details"><dl><dt>Beginn</dt><dd>{formatDateTime(detailsEvent.startsAt, timeZone)}</dd><dt>Ende</dt><dd>{formatDateTime(detailsEvent.endsAt, timeZone)}</dd><dt>Ort</dt><dd>{detailsEvent.locationName ?? 'Nicht angegeben'}</dd><dt>Sichtbarkeit</dt><dd>{visibilityLabel(detailsEvent.visibility)}</dd><dt>Kapazität</dt><dd>{detailsEvent.capacity ?? 'Unbegrenzt'}</dd><dt>Teilnahmen</dt><dd>{detailsEvent.confirmedCount} bestätigt · {detailsEvent.declinedCount} abgesagt</dd>{detailsEvent.cancelledAt && <><dt>Status</dt><dd>Abgesagt{detailsEvent.cancellationReason && `: ${detailsEvent.cancellationReason}`}</dd></>}</dl>{detailsEvent.description && <p className="dt-pre-line">{detailsEvent.description}</p>}</div>
      <div className="dt-modal__foot event-calendar__detail-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setDetailsEvent(null); openParticipations(detailsEvent) }}>Teilnahmen</button>{canWrite && !detailsEvent.cancelledAt && <><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setDetailsEvent(null); void openInvitation(detailsEvent) }}>Einladen</button><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setDetailsEvent(null); editEvent(detailsEvent) }}>Bearbeiten</button>{Date.parse(detailsEvent.endsAt) > loadedAt && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setDetailsEvent(null); setCancelTarget(detailsEvent) }}>Termin absagen</button>}</>}{canWrite && <button className="dt-btn dt-btn--danger" type="button" onClick={() => { setDetailsEvent(null); openDelete(detailsEvent) }}>Löschen</button>}<button className="dt-btn dt-btn--secondary" type="button" onClick={closeDetails}>Schließen</button></div>
    </dialog>}
    {cancelTarget && <dialog className="dt-modal dt-modal--sm" aria-labelledby="cancel-title" ref={element => { if (element && !element.open) element.showModal() }} onCancel={event => { if (saving) event.preventDefault(); else setCancelTarget(null) }}>
      <form onSubmit={event => { event.preventDefault(); void cancelEvent(String(new FormData(event.currentTarget).get('reason'))) }}>
        <div className="dt-modal__head"><h2 id="cancel-title">Termin absagen<span className="dt-dot">.</span></h2></div>
        <div className="dt-modal__body"><p>{cancelTarget.title} · {formatDateTime(cancelTarget.startsAt, timeZone)}</p>
          <label className="dt-field">Grund (optional)<textarea name="reason" className="dt-input" maxLength={500} /></label>
          {error && <p role="alert">{error}</p>}</div>
        <div className="dt-modal__foot"><button type="button" className="dt-btn dt-btn--secondary" disabled={saving} onClick={() => setCancelTarget(null)}>Abbrechen</button>
          <button type="submit" className="dt-btn dt-btn--danger" disabled={saving}>Absage bestätigen</button></div>
      </form>
    </dialog>}
    {deleteTarget && <div className="dt-backdrop" role="presentation" onClick={(event) => { if (event.target === event.currentTarget) closeDelete() }}>
      <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="event-delete-title">
        <form onSubmit={(event) => { event.preventDefault(); void removeEvent() }}>
          <div className="dt-modal__head">
            <div><p className="dt-kicker">Termin</p><h2 id="event-delete-title">Termin löschen<span className="dt-dot">.</span></h2></div>
            <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={deleting} onClick={closeDelete}>×</button>
          </div>
          <div className="dt-modal__body">
            <p>Der Termin „{deleteTarget.title}“ am {formatDateTime(deleteTarget.startsAt, timeZone)} wird endgültig gelöscht und kann nicht wiederhergestellt werden.</p>
            <p>Teilnahmen, Einladungen und Hinweise zum Termin werden ebenfalls entfernt.</p>
            {deleteError && <p className="dt-error" role="alert">{deleteError}</p>}
          </div>
          <div className="dt-modal__foot">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={deleting} autoFocus onClick={closeDelete}>Abbrechen</button>
            <button className="dt-btn dt-btn--danger" type="submit" disabled={deleting}>{deleting ? 'Wird gelöscht' : 'Endgültig löschen'}</button>
          </div>
        </form>
      </section>
    </div>}
    {draft && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !saving) setDraft(null) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="event-dialog-title">
        <div className="dt-modal__head">
          <div><p className="dt-kicker">Termin</p><h2 id="event-dialog-title">{draft.eventId ? 'Termin bearbeiten' : 'Termin anlegen'}<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={saving} onClick={() => setDraft(null)}>×</button>
        </div>
        <form onSubmit={saveEvent}>
          <div className="dt-modal__body">
            {error && <p className="dt-error" role="alert">{error}</p>}
            <div className="dt-form">
              <label className="dt-field"><span className="dt-field__label">Titel</span><input className="dt-input" required maxLength={200} value={draft.title} onChange={(event) => setDraft({ ...draft, title: event.target.value })} /></label>
              <label className="dt-field"><span className="dt-field__label">Beschreibung</span><textarea className="dt-input" maxLength={5000} value={draft.description} onChange={(event) => setDraft({ ...draft, description: event.target.value })} /></label>
              <div className="event-form-grid">
                {calendarDateOnly !== null ? <><label className="dt-field"><span className="dt-field__label">Datum des Termins</span><input className="dt-input" type="date" required value={calendarDateOnly} onChange={event => { const day = event.target.value; setCalendarDateOnly(day); if (day && draft.startsAtLocal) applyStartValue(`${day}T${draft.startsAtLocal.slice(11)}`) }} /></label><label className="dt-field"><span className="dt-field__label">Beginn</span><input className="dt-input" type="time" required value={draft.startsAtLocal.slice(11)} onChange={event => applyStartValue(event.target.value && calendarDateOnly ? `${calendarDateOnly}T${event.target.value}` : '')} /></label></> : <label className="dt-field"><span className="dt-field__label">Beginn</span><input className="dt-input" type="datetime-local" required value={draft.startsAtLocal} onChange={(event) => applyStartValue(event.target.value)} onBlur={(event) => applyStartValue(event.target.value)} /></label>}
                <label className="dt-field"><span className="dt-field__label">Ende</span><input className="dt-input" type="datetime-local" required value={draft.endsAtLocal} onChange={(event) => applyEndValue(event.target.value)} onBlur={(event) => applyEndValue(event.target.value)} /></label>
              </div>
              {zonedCandidates(draft.startsAtLocal, timeZone).length > 1 && <label className="dt-field"><span className="dt-field__label">UTC-Versatz Beginn</span><select className="dt-select" value={startChoice} onChange={event => setStartChoice(event.target.value)} required><option value="">Bitte auswählen</option>{zonedCandidates(draft.startsAtLocal, timeZone).map(value => <option key={value} value={new Date(value).toISOString()}>{zoneOffset(value, timeZone)}</option>)}</select></label>}
              {zonedCandidates(draft.endsAtLocal, timeZone).length > 1 && <label className="dt-field"><span className="dt-field__label">UTC-Versatz Ende</span><select className="dt-select" value={endChoice} onChange={event => setEndChoice(event.target.value)} required><option value="">Bitte auswählen</option>{zonedCandidates(draft.endsAtLocal, timeZone).map(value => <option key={value} value={new Date(value).toISOString()}>{zoneOffset(value, timeZone)}</option>)}</select></label>}
              <label className="dt-field"><span className="dt-field__label">Sichtbarkeit</span><select className="dt-select" value={draft.visibility} onChange={(event) => setDraft({ ...draft, visibility: event.target.value })}>
                <option value="Internal">Vereinsintern</option><option value="Public">Öffentlich</option><option value="Group">Gruppenbezogen</option>
              </select></label>
              {draft.visibility === 'Group' && <fieldset className="dt-field">
                <legend className="dt-field__label">Zielgruppen</legend>
                {groups.length === 0 ? <p className="dt-muted">Es sind keine Gruppen vorhanden.</p> : groups.map((group) => <label className="dt-check" key={group.groupId}>
                  <input type="checkbox" checked={draft.targetGroupIds.includes(group.groupId)} onChange={(event) => setDraft({
                    ...draft, targetGroupIds: event.target.checked
                      ? [...draft.targetGroupIds, group.groupId]
                      : draft.targetGroupIds.filter((id) => id !== group.groupId),
                  })} />{group.name}
                </label>)}
              </fieldset>}
              <div className="dt-field">
                <label className="dt-field__label" htmlFor="event-location">Ort</label>
                <LocationInput id="event-location" value={draft.locationName} locations={locations} onChange={(value) => setDraft({ ...draft, locationName: value })} />
                <span className="dt-field__note">Vorschläge aus der zentralen Ortsverwaltung; eigene Eingabe möglich.</span>
              </div>
              <label className="dt-field"><span className="dt-field__label">Kapazität</span><input className="dt-input" type="number" min={1} value={draft.capacity} onChange={(event) => setDraft({ ...draft, capacity: event.target.value })} /></label>
            </div>
          </div>
          <div className="dt-modal__foot">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setDraft(null)}>Abbrechen</button>
            <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{saving ? 'Speichern läuft' : 'Termin speichern'}</button>
          </div>
        </form>
      </section>
    </div>}
    {invitationEvent && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !invitationSending) setInvitationEvent(null) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="event-invitation-title">
        <div className="dt-modal__head">
          <div><p className="dt-kicker">Termineinladung</p><h2 id="event-invitation-title">{invitationEvent.title}<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={invitationSending} onClick={() => setInvitationEvent(null)}>×</button>
        </div>
        <div className="dt-modal__body">
          {invitationError && <p className="dt-error" role="alert">{invitationError}</p>}
          {invitationLoading ? <p aria-busy="true">Einladungsvorschau wird geladen.</p> : invitationPreview && <>
            <p className="event-participation-summary">{invitationPreview.recipientCount} adressierbare Empfänger · {invitationPreview.skippedCount} übersprungene Empfänger</p>
            {invitationPreview.isResend && <p className="dt-muted">Erneuter Versand: Es werden ausschließlich zuletzt fehlgeschlagene Empfänger angeschrieben.</p>}
            {invitationPreview.recipients.length > 0 && <div>
              <h3>Empfänger</h3>
              <ul>{invitationPreview.recipients.map((recipient) => <li key={recipient.email}>{recipient.name} · {recipient.email}</li>)}</ul>
            </div>}
            {invitationPreview.skipped.length > 0 && <div>
              <h3>Übersprungene Mitglieder</h3>
              <ul className="event-invitation-skipped">{invitationPreview.skipped.map((item, index) => <li key={`${item.name}-${index}`}><strong>{item.name}</strong>{item.email && ` · ${item.email}`}: {item.reason}</li>)}</ul>
            </div>}
            <label className="dt-check"><input type="checkbox" checked={invitationConfirmed} onChange={(event) => setInvitationConfirmed(event.target.checked)} />Ich habe die Einladung geprüft und bestätige den Versand.</label>
          </>}
        </div>
        <div className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" disabled={invitationSending} onClick={() => setInvitationEvent(null)}>Abbrechen</button>
          <button className="dt-btn dt-btn--primary" type="button" disabled={!invitationPreview || !invitationConfirmed || invitationSending || invitationPreview.recipientCount === 0} onClick={() => void sendInvitation()}>{invitationSending ? 'Versand läuft' : 'Einladung senden'}</button>
        </div>
      </section>
    </div>}
    {participationEvent && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !loadingParticipations) setParticipationEvent(null) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="participation-dialog-title">
        <div className="dt-modal__head">
          <div><p className="dt-kicker">Teilnahmen</p><h2 id="participation-dialog-title">{participationEvent.title}<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" onClick={() => setParticipationEvent(null)}>×</button>
        </div>
        <div className="dt-modal__body">
          {participationError && <p className="dt-error" role="alert">{participationError}</p>}
          {participations && <p className="event-participation-summary" role="status">
            {participations.confirmedCount} bestätigt · {participations.declinedCount} abgesagt
            {participations.capacity != null && ` · Kapazität ${participations.capacity}`}
          </p>}
          <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-select" value={participationStatus} onChange={(event) => setParticipationStatus(event.target.value)}>
            <option value="">Alle</option><option value="Confirmed">Bestätigt</option><option value="Declined">Abgesagt</option>
          </select></label>
          {loadingParticipations ? <p role="status">Teilnahmen werden geladen.</p> : participations && participations.items.length === 0
            ? <p className="dt-muted">Keine Teilnahmen gefunden.</p>
            : participations && <div className="dt-table-scroll"><table className="dt-table">
              <thead><tr><th>Mitglied</th><th>Status</th><th>Antwortzeitpunkt</th></tr></thead>
              <tbody>{participations.items.map((item) => <tr key={item.eventParticipationId}>
                <td>{item.memberName}</td>
                <td><span className={`dt-badge ${item.status === 'Confirmed' ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{participationLabel(item.status)}</span></td>
                <td>{formatDateTime(item.respondedAt, timeZone)}</td>
              </tr>)}</tbody>
            </table></div>}
        </div>
        <div className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setParticipationEvent(null)}>Schließen</button>
        </div>
      </section>
    </div>}
  </div>
}
