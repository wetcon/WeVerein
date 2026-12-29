import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import LocationInput from './LocationInput'
import MeetingDetailPage from './MeetingDetailPage'
import { api, formatDateTime, statusLabel, visibilityLabel } from './meetingShared'
import type { GroupOption, LocationItem, Meeting, MeetingDraft, MeetingList } from './meetingShared'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canRead: boolean
  canWrite: boolean
  permissions: string[]
  busy: boolean
  meetingId: string | null
  onSelectMeeting: (meetingId: string) => void
  onBackToList: () => void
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

/** Erstellt einen neuen Sitzungsentwurf. */
function emptyDraft(): MeetingDraft {
  return { title: '', description: '', startsAtLocal: '', endsAtLocal: '', locationName: '', visibility: 'Internal', targetGroupIds: [] }
}

/** Verschiebt einen lokalen datetime-local-Wert um die angegebene Stundenzahl. */
function addHoursLocal(value: string, hours: number) {
  if (!value) return ''
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return ''
  const shifted = new Date(date.getTime() + hours * 3_600_000)
  const offset = shifted.getTimezoneOffset() * 60_000
  return new Date(shifted.getTime() - offset).toISOString().slice(0, 16)
}

/** Zeigt die Sitzungsliste, legt Sitzungen an und öffnet Protokolle als eingebettete Seite. */
export default function MeetingsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canRead, canWrite, permissions, busy,
  meetingId, onSelectMeeting, onBackToList, onLogout,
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
  const [deleteTarget, setDeleteTarget] = useState<Meeting | null>(null)
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState('')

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
    if (!draft && !deleteTarget) return
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || saving || deleting) return
      if (deleteTarget) { setDeleteTarget(null); setDeleteError(''); return }
      setDraft(null)
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [draft, deleteTarget, saving, deleting])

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

  /** Öffnet die Löschbestätigung für eine noch nicht veröffentlichte Sitzung. */
  function openDelete(item: Meeting) {
    setDeleteTarget(item); setDeleteError(''); setError(''); setNotice('')
  }

  /** Schließt die Löschbestätigung, solange nicht gelöscht wird. */
  function closeDelete() {
    if (deleting) return
    setDeleteTarget(null); setDeleteError('')
  }

  /** Löscht die bestätigte Entwurfssitzung samt Unterlagen und verknüpftem Termin und lädt die Liste neu. */
  async function removeMeeting() {
    if (!deleteTarget || deleting) return
    setDeleting(true); setDeleteError('')
    try {
      await api<void>(`/api/meetings/${encodeURIComponent(deleteTarget.meetingId)}?confirmed=true`, { method: 'DELETE' })
      setDeleteTarget(null); setNotice('Die Sitzung wurde gelöscht.'); setRefresh((value) => value + 1)
    } catch (cause) {
      setDeleteError(cause instanceof Error ? cause.message : 'Die Sitzung konnte nicht gelöscht werden.')
    } finally {
      setDeleting(false)
    }
  }

  /** Kehrt von der Protokollseite zur Liste zurück und lädt geänderte Sitzungsdaten neu. */
  function backToList() {
    setNotice('')
    setRefresh((value) => value + 1)
    onBackToList()
  }

  if (!canRead) {
    return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header><div className="dt-content"><section className="dt-card"><p role="alert">Keine Leseberechtigung für Sitzungen.</p></section></div></main></div>
  }

  const sidebar = <AppSidebar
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

  if (meetingId) {
    return <div className="dt-app">
      {sidebar}
      <main className="dt-main">
        <MeetingDetailPage key={meetingId} meetingId={meetingId} timeZone={timeZone} canWrite={canWrite} onBack={backToList} />
      </main>
    </div>
  }

  return <div className="dt-app">
    {sidebar}
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Sitzungen</p><h1>Sitzungen &amp; Protokolle<span className="dt-dot">.</span></h1></div>
        {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => { setError(''); setNotice(''); setDraft(emptyDraft()) }}>Sitzung anlegen</button>}
      </header>
      <div className="dt-content">
        {notice && !draft && <p className="dt-success" role="status">{notice}</p>}
        {error && !draft && <p className="dt-error" role="alert">{error}</p>}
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
              <td className="member-table-actions">
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setError(''); setNotice(''); onSelectMeeting(item.meetingId) }}>{canWrite ? 'Bearbeiten' : 'Protokoll ansehen'}</button>
                {canWrite && item.status === 'Draft' && <button className="dt-btn dt-btn--danger" type="button" onClick={() => openDelete(item)}>Löschen</button>}
              </td>
            </tr>)}</tbody>
          </table></div>}
        </section>
      </div>
    </main>
    {deleteTarget && <div className="dt-backdrop" role="presentation" onClick={(event) => { if (event.target === event.currentTarget && !deleting) closeDelete() }}>
      <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="meeting-delete-title">
        <form onSubmit={(event) => { event.preventDefault(); void removeMeeting() }}>
          <div className="dt-modal__head">
            <div><p className="dt-kicker">Sitzung</p><h2 id="meeting-delete-title">Sitzung löschen<span className="dt-dot">.</span></h2></div>
            <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={deleting} onClick={closeDelete}>×</button>
          </div>
          <div className="dt-modal__body">
            <p>Die Sitzung „{deleteTarget.title}“ am {formatDateTime(deleteTarget.startsAt, timeZone)} wird endgültig gelöscht und kann nicht wiederhergestellt werden.</p>
            <p>Tagesordnungspunkte, Protokoll, Beschlüsse, Anlagen und der verknüpfte Termin werden ebenfalls entfernt.</p>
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
                <label className="dt-field"><span className="dt-field__label">Beginn der Sitzung</span><input className="dt-input" type="datetime-local" required value={draft.startsAtLocal} onChange={(event) => { const startsAtLocal = event.target.value; setDraft({ ...draft, startsAtLocal, endsAtLocal: draft.endsAtLocal || addHoursLocal(startsAtLocal, 1) }) }} /></label>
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
  </div>
}
