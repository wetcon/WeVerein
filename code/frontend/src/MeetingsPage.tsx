import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import LocationInput from './LocationInput'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type Resolution = { resolutionId: string; meetingId: string; text: string; result: string; decidedAt: string }
type Attachment = { meetingAttachmentId: string; meetingId: string; fileName: string; contentType: string; sizeBytes: number; uploadedAt: string }
type Meeting = {
  meetingId: string
  eventId: string
  title: string
  description: string | null
  startsAt: string
  endsAt: string
  locationId: string | null
  locationName: string | null
  visibility: string
  targetGroupIds: string[]
  agenda: string[]
  minutes: string | null
  status: string
  publishedAt: string | null
  videoMeetingUrl?: string | null
  resolutions: Resolution[]
  attachments: Attachment[]
}
type MeetingList = { items: Meeting[]; totalCount: number; page: number; pageSize: number; timeZone: string }
type LocationItem = { locationId: string; name: string; isActive: boolean }
type GroupOption = { groupId: string; name: string }
type MeetingDraft = {
  title: string
  description: string
  startsAtLocal: string
  endsAtLocal: string
  locationName: string
  visibility: string
  targetGroupIds: string[]
}
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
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

/** Liefert die deutsche Bezeichnung eines Sitzungsstatus. */
function statusLabel(value: string) {
  return value === 'Published' ? 'Veröffentlicht' : value === 'Archived' ? 'Archiviert' : 'Entwurf'
}

/** Liefert die deutsche Bezeichnung einer Sichtbarkeit. */
function visibilityLabel(value: string) {
  return value === 'Public' ? 'Öffentlich' : value === 'Group' ? 'Gruppenbezogen' : 'Vereinsintern'
}

/** Erstellt einen neuen Sitzungsentwurf. */
function emptyDraft(): MeetingDraft {
  return { title: '', description: '', startsAtLocal: '', endsAtLocal: '', locationName: '', visibility: 'Internal', targetGroupIds: [] }
}

/** Zeigt Sitzungen mit Tagesordnung, Protokoll, Beschlüssen, Anlagen und Veröffentlichung. */
export default function MeetingsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canRead, canWrite, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [meetings, setMeetings] = useState<Meeting[]>([])
  const [total, setTotal] = useState(0)
  const [timeZone, setTimeZone] = useState('UTC')
  const [locations, setLocations] = useState<LocationItem[]>([])
  const [groups, setGroups] = useState<GroupOption[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [refresh, setRefresh] = useState(0)
  const [draft, setDraft] = useState<MeetingDraft | null>(null)
  const [saving, setSaving] = useState(false)
  const [selected, setSelected] = useState<Meeting | null>(null)
  const [statusDraft, setStatusDraft] = useState('Draft')
  const [minutesDraft, setMinutesDraft] = useState('')
  const [videoUrlDraft, setVideoUrlDraft] = useState('')
  const [agendaItem, setAgendaItem] = useState('')
  const [resolutionText, setResolutionText] = useState('')
  const [resolutionResult, setResolutionResult] = useState('')
  const [editingResolutionId, setEditingResolutionId] = useState<string | null>(null)
  const [attachmentFile, setAttachmentFile] = useState<File | null>(null)
  const [dialogBusy, setDialogBusy] = useState(false)
  const [dialogError, setDialogError] = useState('')
  const [dialogNotice, setDialogNotice] = useState('')

  useEffect(() => {
    if (!canRead) return
    const abort = new AbortController()
    setLoading(true)
    api<MeetingList>('/api/meetings?page=1&pageSize=100', { signal: abort.signal })
      .then((result) => { setMeetings(result.items); setTotal(result.totalCount); setTimeZone(result.timeZone); setError('') })
      .catch((cause: unknown) => { if (!abort.signal.aborted) setError(cause instanceof Error ? cause.message : 'Sitzungen konnten nicht geladen werden.') })
      .finally(() => { if (!abort.signal.aborted) setLoading(false) })
    return () => abort.abort()
  }, [canRead, refresh])

  useEffect(() => {
    if (!canRead) return
    Promise.all([
      api<LocationItem[]>('/api/locations').catch(() => []),
      api<GroupOption[]>('/api/events/groups').catch(() => []),
    ]).then(([nextLocations, nextGroups]) => { setLocations(nextLocations); setGroups(nextGroups) })
  }, [canRead])

  useEffect(() => {
    if (!draft && !selected) return
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || dialogBusy || saving) return
      setDraft(null)
      setSelected(null)
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [draft, selected, dialogBusy, saving])

  /** Öffnet eine Sitzung mit ihren Unterlagen in der Detailbearbeitung. */
  function openMeeting(item: Meeting) {
    setError(''); setNotice(''); setDialogError(''); setDialogNotice('')
    setSelected({ ...item, agenda: [...item.agenda], resolutions: [...item.resolutions], attachments: [...item.attachments] })
    setStatusDraft(item.status)
    setMinutesDraft(item.minutes ?? '')
    setVideoUrlDraft(item.videoMeetingUrl ?? ''); setMinutesDraft(item.minutes ?? '')
    setAgendaItem(''); setResolutionText(''); setResolutionResult(''); setEditingResolutionId(null); setAttachmentFile(null)
  }

  /** Speichert eine neue Sitzung samt Termin. */
  async function saveMeeting(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setSaving(true); setError('')
    try {
      await api('/api/meetings', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          title: draft.title, description: draft.description || null,
          startsAt: draft.startsAtLocal ? new Date(draft.startsAtLocal).toISOString() : null,
          endsAt: draft.endsAtLocal ? new Date(draft.endsAtLocal).toISOString() : null,
          locationName: draft.locationName.trim(), visibility: draft.visibility,
          targetGroupIds: draft.visibility === 'Group' ? draft.targetGroupIds : [],
        }),
      })
      setDraft(null); setNotice('Die Sitzung wurde angelegt.'); setRefresh((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Sitzung konnte nicht angelegt werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Übernimmt eine geänderte Sitzung in Auswahl und Liste. */
  function applyMeeting(updated: Meeting) {
    setSelected(updated)
    setStatusDraft(updated.status)
    setMinutesDraft(updated.minutes ?? '')
    setVideoUrlDraft(updated.videoMeetingUrl ?? '')
    setMeetings((current) => current.map((item) => item.meetingId === updated.meetingId ? updated : item))
  }

  /** Speichert Status und Protokoll der ausgewählten Sitzung. */
  async function saveStatusAndMinutes() {
    if (!selected) return
    setDialogBusy(true); setDialogError(''); setDialogNotice('')
    try {
      const updated = await api<Meeting>(`/api/meetings/${encodeURIComponent(selected.meetingId)}`, {
        method: 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          status: statusDraft, minutes: minutesDraft,
          videoMeetingUrl: videoUrlDraft.trim() || null, clearVideoMeetingUrl: videoUrlDraft.trim().length === 0,
        }),
      })
      applyMeeting(updated); setDialogNotice('Die Sitzung wurde gespeichert.')
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Die Sitzung konnte nicht gespeichert werden.')
    } finally { setDialogBusy(false) }
  }

  /** Speichert eine geänderte Tagesordnung und aktualisiert die Anzeige. */
  async function saveAgenda(items: string[]) {
    if (!selected) return
    setDialogBusy(true); setDialogError(''); setDialogNotice('')
    try {
      const updated = await api<Meeting>(`/api/meetings/${encodeURIComponent(selected.meetingId)}/agenda`, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ items }),
      })
      applyMeeting(updated)
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Die Tagesordnung konnte nicht gespeichert werden.')
    } finally { setDialogBusy(false) }
  }

  /** Fügt einen Tagesordnungspunkt am Ende hinzu. */
  async function addAgendaItem(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected || !agendaItem.trim()) return
    await saveAgenda([...selected.agenda, agendaItem.trim()])
    setAgendaItem('')
  }

  /** Verschiebt einen Tagesordnungspunkt um eine Position. */
  async function moveAgendaItem(index: number, offset: number) {
    if (!selected) return
    const target = index + offset
    if (target < 0 || target >= selected.agenda.length) return
    const next = [...selected.agenda]
    ;[next[index], next[target]] = [next[target], next[index]]
    await saveAgenda(next)
  }

  /** Entfernt einen Tagesordnungspunkt. */
  async function removeAgendaItem(index: number) {
    if (!selected) return
    await saveAgenda(selected.agenda.filter((_, itemIndex) => itemIndex !== index))
  }

  /** Speichert einen neuen oder bearbeiteten Beschluss. */
  async function saveResolution(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected) return
    setDialogBusy(true); setDialogError(''); setDialogNotice('')
    try {
      const url = editingResolutionId
        ? `/api/meetings/${encodeURIComponent(selected.meetingId)}/resolutions/${encodeURIComponent(editingResolutionId)}`
        : `/api/meetings/${encodeURIComponent(selected.meetingId)}/resolutions`
      await api<Resolution>(url, {
        method: editingResolutionId ? 'PATCH' : 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ text: resolutionText, result: resolutionResult }),
      })
      const fresh = await api<Meeting>(`/api/meetings/${encodeURIComponent(selected.meetingId)}`)
      applyMeeting(fresh)
      setResolutionText(''); setResolutionResult(''); setEditingResolutionId(null)
      setDialogNotice(editingResolutionId ? 'Der Beschluss wurde geändert.' : 'Der Beschluss wurde dokumentiert.')
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Der Beschluss konnte nicht gespeichert werden.')
    } finally { setDialogBusy(false) }
  }

  /** Lädt einen Beschluss zur Bearbeitung in das Formular. */
  function editResolution(item: Resolution) {
    setEditingResolutionId(item.resolutionId); setResolutionText(item.text); setResolutionResult(item.result)
    setDialogError(''); setDialogNotice('')
  }

  /** Entfernt einen Beschluss nach Bestätigung. */
  async function deleteResolution(item: Resolution) {
    if (!selected || !window.confirm(`Beschluss „${item.text}“ wirklich entfernen?`)) return
    setDialogBusy(true); setDialogError(''); setDialogNotice('')
    try {
      await api(`/api/meetings/${encodeURIComponent(selected.meetingId)}/resolutions/${encodeURIComponent(item.resolutionId)}`, { method: 'DELETE' })
      const fresh = await api<Meeting>(`/api/meetings/${encodeURIComponent(selected.meetingId)}`)
      applyMeeting(fresh); setDialogNotice('Der Beschluss wurde entfernt.')
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Der Beschluss konnte nicht entfernt werden.')
    } finally { setDialogBusy(false) }
  }

  /** Lädt eine Sitzungsanlage hoch. */
  async function uploadAttachment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected || !attachmentFile) return
    setDialogBusy(true); setDialogError(''); setDialogNotice('')
    try {
      const form = new FormData()
      form.append('file', attachmentFile)
      await api<Attachment>(`/api/meetings/${encodeURIComponent(selected.meetingId)}/attachments`, { method: 'POST', body: form })
      const fresh = await api<Meeting>(`/api/meetings/${encodeURIComponent(selected.meetingId)}`)
      applyMeeting(fresh); setAttachmentFile(null); setDialogNotice('Die Anlage wurde hinzugefügt.')
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Die Anlage konnte nicht hinzugefügt werden.')
    } finally { setDialogBusy(false) }
  }

  /** Entfernt eine Sitzungsanlage nach Bestätigung. */
  async function deleteAttachment(item: Attachment) {
    if (!selected || !window.confirm(`Anlage „${item.fileName}“ wirklich entfernen?`)) return
    setDialogBusy(true); setDialogError(''); setDialogNotice('')
    try {
      await api(`/api/meetings/${encodeURIComponent(selected.meetingId)}/attachments/${encodeURIComponent(item.meetingAttachmentId)}`, { method: 'DELETE' })
      const fresh = await api<Meeting>(`/api/meetings/${encodeURIComponent(selected.meetingId)}`)
      applyMeeting(fresh); setDialogNotice('Die Anlage wurde entfernt.')
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Die Anlage konnte nicht entfernt werden.')
    } finally { setDialogBusy(false) }
  }

  if (!canRead) {
    return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header><div className="dt-content"><section className="dt-card"><p role="alert">Keine Leseberechtigung für Sitzungen.</p></section></div></main></div>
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
      meetingsActive="meetings"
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
        <div><p className="dt-kicker">Sitzungen</p><h1>Sitzungen &amp; Protokolle<span className="dt-dot">.</span></h1></div>
        {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => { setError(''); setNotice(''); setDraft(emptyDraft()) }}>Sitzung anlegen</button>}
      </header>
      <div className="dt-content">
        {notice && !draft && !selected && <p className="dt-success" role="status">{notice}</p>}
        {error && !draft && !selected && <p className="dt-error" role="alert">{error}</p>}
        <section className="dt-tablecard" aria-label="Sitzungsliste">
          <div className="dt-tablecard__head"><span>{total} Sitzungen</span></div>
          {loading ? <p role="status">Sitzungen werden geladen.</p> : meetings.length === 0 ? <p className="dt-muted">Keine Sitzungen gefunden.</p> : <div className="dt-table-scroll"><table className="dt-table">
            <thead><tr><th>Titel</th><th>Termin</th><th>Status</th><th>Tagesordnung</th><th>Beschlüsse</th><th>Anlagen</th><th>Sichtbarkeit</th><th>Aktionen</th></tr></thead>
            <tbody>{meetings.map((item) => <tr key={item.meetingId}>
              <td className="dt-cell-strong">{item.title}</td>
              <td>{formatDateTime(item.startsAt, timeZone)}</td>
              <td><span className={`dt-badge ${item.status === 'Published' ? 'dt-badge--green' : item.status === 'Archived' ? 'dt-badge--neutral' : 'dt-badge--orange'}`}>{statusLabel(item.status)}</span></td>
              <td>{item.agenda.length} Punkte</td>
              <td>{item.resolutions.length} Beschlüsse</td>
              <td>{item.attachments.length} Anlagen</td>
              <td>{visibilityLabel(item.visibility)}</td>
              <td><button className="dt-btn dt-btn--secondary" type="button" onClick={() => openMeeting(item)}>Bearbeiten</button></td>
            </tr>)}</tbody>
          </table></div>}
        </section>
      </div>
    </main>
    {draft && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !saving) setDraft(null) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="meeting-create-title">
        <div className="dt-modal__head"><div><p className="dt-kicker">Sitzung</p><h2 id="meeting-create-title">Sitzung anlegen<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={saving} onClick={() => setDraft(null)}>×</button></div>
        <form onSubmit={saveMeeting}>
          <div className="dt-modal__body">
            {error && <p className="dt-error" role="alert">{error}</p>}
            <div className="dt-form">
              <label className="dt-field"><span className="dt-field__label">Sitzungstitel</span><input className="dt-input" required maxLength={200} value={draft.title} onChange={(event) => setDraft({ ...draft, title: event.target.value })} /></label>
              <label className="dt-field"><span className="dt-field__label">Beschreibung</span><textarea className="dt-input" maxLength={5000} value={draft.description} onChange={(event) => setDraft({ ...draft, description: event.target.value })} /></label>
              <div className="event-form-grid">
                <label className="dt-field"><span className="dt-field__label">Beginn der Sitzung</span><input className="dt-input" type="datetime-local" required value={draft.startsAtLocal} onChange={(event) => setDraft({ ...draft, startsAtLocal: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Ende der Sitzung</span><input className="dt-input" type="datetime-local" required value={draft.endsAtLocal} onChange={(event) => setDraft({ ...draft, endsAtLocal: event.target.value })} /></label>
              </div>
              <label className="dt-field"><span className="dt-field__label">Sichtbarkeit</span><select className="dt-select" value={draft.visibility} onChange={(event) => setDraft({ ...draft, visibility: event.target.value })}>
                <option value="Internal">Vereinsintern</option><option value="Public">Öffentlich</option><option value="Group">Gruppenbezogen</option>
              </select></label>
              {draft.visibility === 'Group' && <fieldset className="dt-field">
                <legend className="dt-field__label">Zielgruppen</legend>
                {groups.map((group) => <label className="dt-check" key={group.groupId}>
                  <input type="checkbox" checked={draft.targetGroupIds.includes(group.groupId)} onChange={(event) => setDraft({
                    ...draft, targetGroupIds: event.target.checked
                      ? [...draft.targetGroupIds, group.groupId]
                      : draft.targetGroupIds.filter((id) => id !== group.groupId),
                  })} />{group.name}
                </label>)}
              </fieldset>}
              <div className="dt-field">
                <label className="dt-field__label" htmlFor="meeting-location">Ort</label>
                <LocationInput id="meeting-location" value={draft.locationName} locations={locations} onChange={(value) => setDraft({ ...draft, locationName: value })} />
                <span className="dt-field__note">Vorschläge aus der zentralen Ortsverwaltung; eigene Eingabe möglich.</span>
              </div>
            </div>
          </div>
          <div className="dt-modal__foot">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setDraft(null)}>Abbrechen</button>
            <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{saving ? 'Speichern läuft' : 'Sitzung speichern'}</button>
          </div>
        </form>
      </section>
    </div>}
    {selected && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !dialogBusy) setSelected(null) }}>
      <section className="dt-modal dt-modal--meeting" role="dialog" aria-modal="true" aria-labelledby="meeting-detail-title">
        <div className="dt-modal__head">
          <div><p className="dt-kicker">Sitzung bearbeiten</p><h2 id="meeting-detail-title">{selected.title}<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={dialogBusy} onClick={() => setSelected(null)}>×</button>
        </div>
        <div className="dt-modal__body">
          {dialogError && <p className="dt-error" role="alert">{dialogError}</p>}
          {dialogNotice && <p className="dt-success" role="status">{dialogNotice}</p>}
          <section className="meeting-section" aria-label="Status und Protokoll">
            <h3>Status und Protokoll</h3>
            <p className="dt-muted">Termin: {formatDateTime(selected.startsAt, timeZone)} · Sichtbarkeit: {visibilityLabel(selected.visibility)}</p>
            <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-select" value={statusDraft} disabled={!canWrite} onChange={(event) => setStatusDraft(event.target.value)}>
              <option value="Draft">Entwurf</option><option value="Published">Veröffentlicht</option><option value="Archived">Archiviert</option>
            </select></label>
            {selected.publishedAt && <p className="dt-muted">Veröffentlicht am {formatDateTime(selected.publishedAt, timeZone)}</p>}
            <label className="dt-field"><span className="dt-field__label">Videomeeting-Link (optional, HTTPS)</span><input className="dt-input" type="url" maxLength={1000} placeholder="https://meet.example.org/raum" disabled={!canWrite} value={videoUrlDraft} onChange={(event) => setVideoUrlDraft(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Protokoll</span><textarea className="dt-input" rows={5} maxLength={20000} disabled={!canWrite} value={minutesDraft} onChange={(event) => setMinutesDraft(event.target.value)} /></label>
            {canWrite && <div className="profile-actions"><button className="dt-btn dt-btn--primary" type="button" disabled={dialogBusy} onClick={() => void saveStatusAndMinutes()}>Sitzung speichern</button></div>}
          </section>
          <section className="meeting-section" aria-label="Tagesordnung">
            <h3>Tagesordnung</h3>
            {selected.agenda.length === 0 ? <p className="dt-muted">Noch keine Tagesordnungspunkte.</p> : <ol className="meeting-agenda" aria-label="Tagesordnungspunkte">
              {selected.agenda.map((item, index) => <li key={`${item}-${index}`}>
                <span className="meeting-agenda__text">{item}</span>
                {canWrite && <>
                  <button className="dt-iconbtn" type="button" aria-label="Nach oben" disabled={dialogBusy || index === 0} onClick={() => void moveAgendaItem(index, -1)}>↑</button>
                  <button className="dt-iconbtn" type="button" aria-label="Nach unten" disabled={dialogBusy || index === selected.agenda.length - 1} onClick={() => void moveAgendaItem(index, 1)}>↓</button>
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={dialogBusy} onClick={() => void removeAgendaItem(index)}>Entfernen</button>
                </>}
              </li>)}
            </ol>}
            {canWrite && <form className="meeting-inline-form" onSubmit={addAgendaItem}>
              <label className="dt-field"><span className="dt-field__label">Tagesordnungspunkt</span><input className="dt-input" maxLength={500} value={agendaItem} onChange={(event) => setAgendaItem(event.target.value)} /></label>
              <button className="dt-btn dt-btn--secondary" type="submit" disabled={dialogBusy || !agendaItem.trim()}>Tagesordnungspunkt hinzufügen</button>
            </form>}
          </section>
          <section className="meeting-section" aria-label="Beschlüsse">
            <h3>Beschlüsse</h3>
            {selected.resolutions.length === 0 ? <p className="dt-muted">Noch keine Beschlüsse dokumentiert.</p> : <ul className="meeting-resolution-list">
              {selected.resolutions.map((item) => <li key={item.resolutionId}>
                <div><strong>{item.text}</strong><br /><span className="dt-muted">{item.result} · {formatDateTime(item.decidedAt, timeZone)}</span></div>
                {canWrite && <div className="profile-actions">
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={dialogBusy} onClick={() => editResolution(item)}>Beschluss bearbeiten</button>
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={dialogBusy} onClick={() => void deleteResolution(item)}>Beschluss entfernen</button>
                </div>}
              </li>)}
            </ul>}
            {canWrite && <form className="meeting-inline-form" onSubmit={saveResolution}>
              <label className="dt-field"><span className="dt-field__label">Beschlusstext</span><textarea className="dt-input" required maxLength={5000} value={resolutionText} onChange={(event) => setResolutionText(event.target.value)} /></label>
              <label className="dt-field"><span className="dt-field__label">Ergebnis</span><input className="dt-input" required maxLength={200} value={resolutionResult} onChange={(event) => setResolutionResult(event.target.value)} /></label>
              <div className="profile-actions">
                <button className="dt-btn dt-btn--secondary" type="submit" disabled={dialogBusy}>{editingResolutionId ? 'Beschluss speichern' : 'Beschluss erfassen'}</button>
                {editingResolutionId && <button className="dt-btn dt-btn--secondary" type="button" disabled={dialogBusy} onClick={() => { setEditingResolutionId(null); setResolutionText(''); setResolutionResult('') }}>Abbrechen</button>}
              </div>
            </form>}
          </section>
          <section className="meeting-section" aria-label="Anlagen">
            <h3>Anlagen</h3>
            {selected.attachments.length === 0 ? <p className="dt-muted">Noch keine Anlagen vorhanden.</p> : <ul className="meeting-attachment-list">
              {selected.attachments.map((item) => <li key={item.meetingAttachmentId}>
                <a href={`/api/meetings/${encodeURIComponent(selected.meetingId)}/attachments/${encodeURIComponent(item.meetingAttachmentId)}`} download={item.fileName}>{item.fileName}</a>
                <span className="dt-muted">{Math.max(1, Math.round(item.sizeBytes / 1024))} KiB</span>
                {canWrite && <button className="dt-btn dt-btn--secondary" type="button" disabled={dialogBusy} onClick={() => void deleteAttachment(item)}>Anlage entfernen</button>}
              </li>)}
            </ul>}
            {canWrite && <form className="meeting-inline-form" onSubmit={uploadAttachment}>
              <label className="dt-field"><span className="dt-field__label">Anlage auswählen</span><input className="dt-input" type="file" onChange={(event) => setAttachmentFile(event.target.files?.[0] ?? null)} /></label>
              <button className="dt-btn dt-btn--secondary" type="submit" disabled={dialogBusy || !attachmentFile}>Anlage hochladen</button>
            </form>}
          </section>
        </div>
        <div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={dialogBusy} onClick={() => setSelected(null)}>Schließen</button></div>
      </section>
    </div>}
  </div>
}
