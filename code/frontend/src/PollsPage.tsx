import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import PollResults, { type PollResult } from './PollResults'
import { applyEndTimeChange, applyStartTimeChange, toLocalInput } from './localDateTime'

type PollOption = { pollOptionId: string; text: string; sortOrder: number }
type PollVoter = { memberId: string; memberName: string; optionIds: string[] }
type Poll = {
  pollId: string
  title: string
  description: string | null
  selectionMode: string
  visibility: string
  targetGroupIds: string[]
  opensAt: string
  closesAt: string
  resultVisibility: string
  isAnonymous: boolean
  status: string
  options: PollOption[]
  results: PollResult[]
  totalVotes: number
  voters: PollVoter[]
}
type PollList = { items: Poll[]; timeZone: string }
type GroupOption = { groupId: string; name: string }
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  permissions: string[]
  busy: boolean
  onLogout: () => void
}
type Draft = {
  pollId?: string
  title: string
  description: string
  selectionMode: string
  visibility: string
  targetGroupId: string
  opensAtLocal: string
  closesAtLocal: string
  suggestedClosesAtLocal?: string
  resultVisibility: string
  isAnonymous: boolean
  optionsText: string
}

/** Führt eine JSON-API-Anfrage aus und liefert verständliche Fehlermeldungen. */
async function api<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    try {
      const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
      message = Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? message
    } catch { /* Standardmeldung */ }
    throw new Error(message)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Formatiert einen Zeitpunkt in der Zeitzone der Organisation. */
function formatDateTime(value: string, timeZone: string) {
  try { return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value)) }
  catch { return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)) }
}

/** Liefert die deutsche Statusbezeichnung einer Abstimmung. */
function statusLabel(status: string) {
  return status === 'Open' ? 'Geöffnet' : status === 'Closed' ? 'Abgeschlossen' : 'Geplant'
}

/** Erzeugt einen leeren Entwurf für eine neue Abstimmung. */
function emptyDraft(): Draft {
  const startsAtLocal = toLocalInput(new Date().toISOString())
  const range = applyStartTimeChange({ startsAtLocal, endsAtLocal: '' }, startsAtLocal)
  return {
    title: '', description: '', selectionMode: 'Single', visibility: 'AllMembers', targetGroupId: '',
    opensAtLocal: range.startsAtLocal, closesAtLocal: range.endsAtLocal, suggestedClosesAtLocal: range.suggestedEndsAtLocal,
    resultVisibility: 'AfterClose', isAnonymous: true, optionsText: 'Ja\nNein',
  }
}

/** Verwaltet Abstimmungen mit Optionen, Zeitraum, Sichtbarkeit und Ergebnissen. */
export default function PollsPage({ email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout }: Props) {
  const canWrite = permissions.includes('meetings.write')
  const [polls, setPolls] = useState<Poll[]>([])
  const [timeZone, setTimeZone] = useState('UTC')
  const [groups, setGroups] = useState<GroupOption[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [draft, setDraft] = useState<Draft | null>(null)
  const [saving, setSaving] = useState(false)
  const [deleteTarget, setDeleteTarget] = useState<Poll | null>(null)
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState('')

  async function load() {
    setLoading(true); setError('')
    try {
      const [list, groupList] = await Promise.all([
        api<PollList>('/api/polls'),
        api<GroupOption[]>('/api/events/groups'),
      ])
      setPolls(list.items); setTimeZone(list.timeZone); setGroups(groupList)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Abstimmungen konnten nicht geladen werden.') }
    finally { setLoading(false) }
  }

  useEffect(() => { void load() }, [])

  useEffect(() => {
    if (!deleteTarget) return
    function escape(event: KeyboardEvent) {
      if (event.key === 'Escape' && !deleting) { setDeleteTarget(null); setDeleteError('') }
    }
    window.addEventListener('keydown', escape)
    return () => window.removeEventListener('keydown', escape)
  }, [deleteTarget, deleting])

  /** Öffnet die Löschbestätigung für eine Abstimmung. */
  function openDelete(poll: Poll) {
    setDeleteTarget(poll); setDeleteError(''); setError(''); setNotice('')
  }

  /** Schließt die Löschbestätigung, solange nicht gelöscht wird. */
  function closeDelete() {
    if (deleting) return
    setDeleteTarget(null); setDeleteError('')
  }

  /** Löscht die bestätigte Abstimmung samt Stimmen und lädt die Übersicht neu. */
  async function removePoll(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!deleteTarget) return
    setDeleting(true); setDeleteError('')
    try {
      await api<void>(`/api/polls/${encodeURIComponent(deleteTarget.pollId)}?confirmed=true`, { method: 'DELETE' })
      setDeleteTarget(null)
      setNotice('Die Abstimmung wurde gelöscht.')
      await load()
    } catch (cause) { setDeleteError(cause instanceof Error ? cause.message : 'Die Abstimmung konnte nicht gelöscht werden.') }
    finally { setDeleting(false) }
  }

  function startEdit(poll: Poll) {
    setError(''); setNotice('')
    setDraft({
      pollId: poll.pollId, title: poll.title, description: poll.description ?? '',
      selectionMode: poll.selectionMode, visibility: poll.visibility,
      targetGroupId: poll.targetGroupIds[0] ?? '', opensAtLocal: toLocalInput(poll.opensAt),
      closesAtLocal: toLocalInput(poll.closesAt), resultVisibility: poll.resultVisibility,
      isAnonymous: poll.isAnonymous, optionsText: poll.options.map(item => item.text).join('\n'),
    })
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setSaving(true); setError(''); setNotice('')
    try {
      const body = {
        title: draft.title, description: draft.description || null, selectionMode: draft.selectionMode,
        visibility: draft.visibility,
        targetGroupIds: draft.visibility === 'Group' && draft.targetGroupId ? [draft.targetGroupId] : [],
        opensAt: new Date(draft.opensAtLocal).toISOString(), closesAt: new Date(draft.closesAtLocal).toISOString(),
        resultVisibility: draft.resultVisibility, isAnonymous: draft.isAnonymous,
        options: draft.optionsText.split(/\r?\n/).map(item => item.trim()).filter(Boolean),
      }
      if (draft.pollId) {
        await api<Poll>(`/api/polls/${encodeURIComponent(draft.pollId)}`, { method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
        setNotice('Die Abstimmung wurde geändert.')
      } else {
        await api<Poll>('/api/polls', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
        setNotice('Die Abstimmung wurde angelegt.')
      }
      setDraft(null)
      await load()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Abstimmung konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  const sidebar = <AppSidebar
    email={email} organizationName={organizationName} organizationLogoUrl={organizationLogoUrl}
    organizationLogoError={organizationLogoError} permissions={permissions} busy={busy}
    onLogout={onLogout} filesActive="polls"
    onNavigateMembers={() => window.location.assign('/?bereich=mitglieder')}
    onNavigateContacts={() => window.location.assign('/?bereich=adressen')}
    onNavigateCommunication={(section) => window.location.assign(`/?bereich=kommunikation&abschnitt=${section}`)}
    onNavigateEvents={() => window.location.assign('/?bereich=termine')}
    onNavigateMeetings={() => window.location.assign('/?bereich=sitzungen')}
    onNavigatePolls={() => window.location.assign('/?bereich=abstimmungen')}
    onNavigateVideoMeetings={() => window.location.assign('/?bereich=videomeeting')}
    onNavigateContributions={() => window.location.assign('/?bereich=beitraege')}
    onNavigateContributionRuns={() => window.location.assign('/?bereich=sepa-laeufe')}
    onNavigateGroups={() => window.location.assign('/?bereich=gruppen')}
    onNavigateAdministration={(section) => window.location.assign(`/?bereich=administration&abschnitt=${section}`)}
  />

  return <div className="dt-app">{sidebar}<main className="dt-main">
    <header className="dt-topbar">
      <div><p className="dt-kicker">Abstimmungen</p><h1>Abstimmungen<span className="dt-dot">.</span></h1></div>
      <button className="dt-btn dt-btn--primary" type="button" onClick={() => { setDraft(emptyDraft()); setError(''); setNotice('') }}>Abstimmung anlegen</button>
    </header>
    <div className="dt-content">
      {notice && <p className="dt-success" role="status">{notice}</p>}
      {error && <p className="dt-error" role="alert">{error}</p>}
      {loading && <p role="status">Abstimmungen werden geladen.</p>}
      {!loading && polls.length === 0 && <p className="dt-muted">Keine Abstimmungen vorhanden.</p>}
      <div className="stage13-grid">
        {polls.map(poll => <section key={poll.pollId} className="dt-card stage13-card" aria-label={`Abstimmung ${poll.title}`}>
          <div className="stage13-card__head">
            <div><h2>{poll.title}</h2><p className="dt-muted">{statusLabel(poll.status)} · {formatDateTime(poll.opensAt, timeZone)} bis {formatDateTime(poll.closesAt, timeZone)}</p></div>
            {canWrite && <div className="stage13-card__actions">
              {poll.status === 'Scheduled' && poll.totalVotes === 0 && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => startEdit(poll)}>Bearbeiten</button>}
              <button className="dt-btn dt-btn--danger" type="button" onClick={() => openDelete(poll)}>Löschen</button>
            </div>}
          </div>
          {poll.description && <p>{poll.description}</p>}
          <p className="dt-muted">{poll.selectionMode === 'Multiple' ? 'Mehrfachauswahl' : 'Einzelauswahl'} · {poll.visibility === 'Group' ? 'Gruppenbezogen' : 'Alle Mitglieder'} · {poll.isAnonymous ? 'Anonym' : 'Namentlich'} · Ergebnis: {poll.resultVisibility === 'Always' ? 'laufend sichtbar' : 'nach Ende'}</p>
          <PollResults results={poll.results} totalVotes={poll.totalVotes} />
          {!poll.isAnonymous && poll.voters.length > 0 && <div className="dt-table-scroll"><table className="dt-table">
            <thead><tr><th>Mitglied</th><th>Auswahl</th></tr></thead>
            <tbody>{poll.voters.map(voter => <tr key={voter.memberId}><td>{voter.memberName}</td><td>{voter.optionIds.map(id => poll.options.find(option => option.pollOptionId === id)?.text).join(', ')}</td></tr>)}</tbody>
          </table></div>}
        </section>)}
      </div>
      {draft && <div className="dt-backdrop" role="presentation" onMouseDown={(event) => { if (event.target === event.currentTarget) setDraft(null) }}>
        <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="poll-dialog-title">
          <div className="dt-modal__head"><div><p className="dt-kicker">Abstimmung</p><h2 id="poll-dialog-title">{draft.pollId ? 'Abstimmung bearbeiten' : 'Abstimmung anlegen'}<span className="dt-dot">.</span></h2></div><button className="dt-modal__close" type="button" onClick={() => setDraft(null)}>Schließen</button></div>
          <form className="dt-form dt-modal__body" onSubmit={save}>
            <div className="event-form-grid">
              <label className="dt-field"><span className="dt-field__label">Titel</span><input className="dt-input" required maxLength={200} value={draft.title} onChange={event => setDraft({ ...draft, title: event.target.value })} /></label>
              <label className="dt-field"><span className="dt-field__label">Auswahlmodus</span><select className="dt-select" value={draft.selectionMode} onChange={event => setDraft({ ...draft, selectionMode: event.target.value })}><option value="Single">Einzelauswahl</option><option value="Multiple">Mehrfachauswahl</option></select></label>
            </div>
            <label className="dt-field"><span className="dt-field__label">Beschreibung (optional)</span><textarea className="dt-input" rows={2} maxLength={2000} value={draft.description} onChange={event => setDraft({ ...draft, description: event.target.value })} /></label>
            <div className="event-form-grid">
              <label className="dt-field"><span className="dt-field__label">Sichtbarkeit</span><select className="dt-select" value={draft.visibility} onChange={event => setDraft({ ...draft, visibility: event.target.value })}><option value="AllMembers">Alle Mitglieder</option><option value="Group">Gruppe</option></select></label>
              {draft.visibility === 'Group' && <label className="dt-field"><span className="dt-field__label">Zielgruppe</span><select className="dt-select" required value={draft.targetGroupId} onChange={event => setDraft({ ...draft, targetGroupId: event.target.value })}><option value="">Bitte wählen</option>{groups.map(group => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}</select></label>}
              <label className="dt-field"><span className="dt-field__label">Beginn</span><input className="dt-input" type="datetime-local" required value={draft.opensAtLocal} onChange={event => {
                const next = applyStartTimeChange({ startsAtLocal: draft.opensAtLocal, endsAtLocal: draft.closesAtLocal, suggestedEndsAtLocal: draft.suggestedClosesAtLocal }, event.target.value)
                setDraft({ ...draft, opensAtLocal: next.startsAtLocal, closesAtLocal: next.endsAtLocal, suggestedClosesAtLocal: next.suggestedEndsAtLocal })
              }} /></label>
              <label className="dt-field"><span className="dt-field__label">Ende</span><input className="dt-input" type="datetime-local" required value={draft.closesAtLocal} onChange={event => {
                const next = applyEndTimeChange({ startsAtLocal: draft.opensAtLocal, endsAtLocal: draft.closesAtLocal, suggestedEndsAtLocal: draft.suggestedClosesAtLocal }, event.target.value)
                setDraft({ ...draft, closesAtLocal: next.endsAtLocal, suggestedClosesAtLocal: next.suggestedEndsAtLocal })
              }} /></label>
              <label className="dt-field"><span className="dt-field__label">Ergebnisanzeige</span><select className="dt-select" value={draft.resultVisibility} onChange={event => setDraft({ ...draft, resultVisibility: event.target.value })}><option value="Always">Laufend</option><option value="AfterClose">Nach Ende</option></select></label>
            </div>
            <label className="dt-check"><input type="checkbox" checked={draft.isAnonymous} onChange={event => setDraft({ ...draft, isAnonymous: event.target.checked })} />Anonyme Abstimmung</label>
            <label className="dt-field"><span className="dt-field__label">Optionen (eine pro Zeile)</span><textarea className="dt-input" rows={4} required value={draft.optionsText} onChange={event => setDraft({ ...draft, optionsText: event.target.value })} /></label>
            <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{saving ? 'Speichert' : 'Abstimmung speichern'}</button><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDraft(null)}>Abbrechen</button></div>
          </form>
        </section>
      </div>}
      {deleteTarget && <div className="dt-backdrop" role="presentation" onMouseDown={(event) => { if (event.target === event.currentTarget) closeDelete() }}>
        <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="poll-delete-title">
          <form onSubmit={removePoll}>
            <div className="dt-modal__head"><div><p className="dt-kicker">Abstimmung</p><h2 id="poll-delete-title">Abstimmung löschen<span className="dt-dot">.</span></h2></div><button className="dt-modal__close" type="button" disabled={deleting} onClick={closeDelete}>Schließen</button></div>
            <div className="dt-modal__body">
              <p>Die Abstimmung „{deleteTarget.title}“ wird endgültig gelöscht und kann nicht wiederhergestellt werden.</p>
              {deleteTarget.totalVotes > 0 && <p>{deleteTarget.totalVotes === 1 ? 'Die abgegebene Stimme wird ebenfalls gelöscht.' : `Die ${deleteTarget.totalVotes} abgegebenen Stimmen werden ebenfalls gelöscht.`}</p>}
              {deleteError && <p className="dt-error" role="alert">{deleteError}</p>}
            </div>
            <div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={deleting} autoFocus onClick={closeDelete}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="submit" disabled={deleting}>{deleting ? 'Wird gelöscht' : 'Endgültig löschen'}</button></div>
          </form>
        </section>
      </div>}
    </div>
  </main></div>
}
