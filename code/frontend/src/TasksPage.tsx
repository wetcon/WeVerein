import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type TaskComment = {
  taskCommentId: string
  taskId: string
  authorId: string
  authorName: string
  body: string
  createdAt: string
}
type TaskItem = {
  taskId: string
  title: string
  description: string | null
  status: string
  dueAt: string | null
  createdBy: string
  assigneeIds: string[]
  assigneeNames: string[]
  groupId: string | null
  groupName: string | null
  comments: TaskComment[]
}
type TaskList = { items: TaskItem[]; totalCount: number; page: number; pageSize: number; timeZone: string }
type AssigneeOption = { administratorId: string; name: string; email: string }
type GroupOption = { groupId: string; name: string }
type TaskOptions = { assignees: AssigneeOption[]; groups: GroupOption[] }
type TaskDraft = {
  taskId?: string
  title: string
  description: string
  status: string
  dueAt: string
  assigneeIds: string[]
  groupId: string
}
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  initialTaskId?: string | null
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

const statuses = ['Open', 'InProgress', 'Done', 'Cancelled'] as const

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

/** Liefert die deutsche Bezeichnung eines Aufgabenstatus. */
function statusLabel(value: string) {
  return value === 'InProgress' ? 'In Arbeit' : value === 'Done' ? 'Erledigt' : value === 'Cancelled' ? 'Abgebrochen' : 'Offen'
}

/** Formatiert ein reines Datum ohne Zeitzonenverschiebung als deutsches Datum. */
function formatDate(value: string | null) {
  if (!value) return 'Keine Fälligkeit'
  const [year, month, day] = value.split('-')
  return year && month && day ? `${day}.${month}.${year}` : value
}

/** Formatiert einen Zeitpunkt in der Zeitzone der Organisation. */
function formatDateTime(value: string, timeZone: string) {
  try {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value))
  } catch {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
  }
}

/** Erstellt einen leeren Aufgabenentwurf. */
function emptyDraft(): TaskDraft {
  return { title: '', description: '', status: 'Open', dueAt: '', assigneeIds: [], groupId: '' }
}

/** Zeigt Aufgaben mit Filtern, Zuständigkeiten, Statuswechsel und chronologischen Kommentaren. */
export default function TasksPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, initialTaskId, canRead, canWrite, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [tasks, setTasks] = useState<TaskItem[]>([])
  const [total, setTotal] = useState(0)
  const [timeZone, setTimeZone] = useState('UTC')
  const [options, setOptions] = useState<TaskOptions>({ assignees: [], groups: [] })
  const [statusFilter, setStatusFilter] = useState('')
  const [assigneeFilter, setAssigneeFilter] = useState('')
  const [dueFrom, setDueFrom] = useState('')
  const [dueTo, setDueTo] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [refresh, setRefresh] = useState(0)
  const [selected, setSelected] = useState<TaskItem | null>(null)
  const [draft, setDraft] = useState<TaskDraft | null>(null)
  const [saving, setSaving] = useState(false)
  const [dialogError, setDialogError] = useState('')
  const [dialogNotice, setDialogNotice] = useState('')
  const [commentBody, setCommentBody] = useState('')
  const [savingComment, setSavingComment] = useState(false)
  const [deleteTarget, setDeleteTarget] = useState<TaskItem | null>(null)
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState('')
  const [handledInitialTaskId, setHandledInitialTaskId] = useState<string | null>(null)

  useEffect(() => {
    if (!canRead || !initialTaskId || handledInitialTaskId === initialTaskId) return
    let active = true
    api<TaskItem>(`/api/tasks/${encodeURIComponent(initialTaskId)}`)
      .then((item) => {
        if (!active) return
        setError(''); setNotice(''); setDialogError(''); setDialogNotice(''); setCommentBody('')
        setSelected(item)
        setDraft(null)
        setHandledInitialTaskId(initialTaskId)
      })
      .catch((cause: unknown) => {
        if (!active) return
        setError(cause instanceof Error ? cause.message : 'Die Aufgabe konnte nicht geladen werden.')
        setHandledInitialTaskId(initialTaskId)
      })
    return () => { active = false }
  }, [canRead, initialTaskId, handledInitialTaskId])

  useEffect(() => {
    if (!canRead) return
    const abort = new AbortController()
    const query = new URLSearchParams({ page: '1', pageSize: '100' })
    if (statusFilter) query.set('status', statusFilter)
    if (assigneeFilter === 'unassigned') query.set('unassigned', 'true')
    else if (assigneeFilter) query.set('assigneeId', assigneeFilter)
    if (dueFrom) query.set('dueFrom', dueFrom)
    if (dueTo) query.set('dueTo', dueTo)
    setLoading(true)
    api<TaskList>(`/api/tasks?${query}`, { signal: abort.signal })
      .then((result) => {
        setTasks(result.items)
        setTotal(result.totalCount)
        setTimeZone(result.timeZone)
        setError('')
      })
      .catch((cause: unknown) => {
        if (!abort.signal.aborted) setError(cause instanceof Error ? cause.message : 'Aufgaben konnten nicht geladen werden.')
      })
      .finally(() => { if (!abort.signal.aborted) setLoading(false) })
    return () => abort.abort()
  }, [canRead, statusFilter, assigneeFilter, dueFrom, dueTo, refresh])

  useEffect(() => {
    if (!canRead) return
    api<TaskOptions>('/api/tasks/options')
      .then(setOptions)
      .catch(() => setOptions({ assignees: [], groups: [] }))
  }, [canRead])

  useEffect(() => {
    if (!draft && !selected && !deleteTarget) return
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || saving || savingComment || deleting) return
      if (deleteTarget) { setDeleteTarget(null); setDeleteError(''); return }
      setDraft(null)
      setSelected(null)
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [draft, selected, deleteTarget, saving, savingComment, deleting])

  /** Öffnet die Aufgabenanlage mit leeren Feldern. */
  function openCreate() {
    setError(''); setNotice(''); setDialogError(''); setDialogNotice('')
    setSelected(null)
    setDraft(emptyDraft())
  }

  /** Öffnet eine Aufgabe mit Details und chronologischen Kommentaren. */
  function openTask(item: TaskItem) {
    setError(''); setNotice(''); setDialogError(''); setDialogNotice(''); setCommentBody('')
    setSelected(item)
    setDraft(null)
  }

  /** Öffnet die Felder einer Aufgabe zur Bearbeitung. */
  function editTask(item: TaskItem) {
    setDialogError(''); setDialogNotice('')
    setSelected(item)
    setDraft({
      taskId: item.taskId,
      title: item.title,
      description: item.description ?? '',
      status: item.status,
      dueAt: item.dueAt ?? '',
      assigneeIds: [...item.assigneeIds],
      groupId: item.groupId ?? '',
    })
  }

  /** Öffnet die Löschbestätigung für eine erledigte oder abgebrochene Aufgabe. */
  function openDelete(item: TaskItem) {
    setDeleteTarget(item); setDeleteError(''); setError(''); setNotice('')
  }

  /** Schließt die Löschbestätigung, solange nicht gelöscht wird. */
  function closeDelete() {
    if (deleting) return
    setDeleteTarget(null); setDeleteError('')
  }

  /** Löscht die bestätigte Aufgabe samt Kommentaren und lädt die Aufgabenliste neu. */
  async function removeTask() {
    if (!deleteTarget || deleting) return
    setDeleting(true); setDeleteError('')
    try {
      await api<void>(`/api/tasks/${encodeURIComponent(deleteTarget.taskId)}?confirmed=true`, { method: 'DELETE' })
      setDeleteTarget(null); setNotice('Die Aufgabe wurde gelöscht.'); setRefresh((value) => value + 1)
    } catch (cause) {
      setDeleteError(cause instanceof Error ? cause.message : 'Die Aufgabe konnte nicht gelöscht werden.')
    } finally {
      setDeleting(false)
    }
  }

  /** Schließt den Aufgaben- oder Bearbeitungsdialog und leert Meldungen. */
  function closeDialog() {
    setDraft(null)
    setSelected(null)
    setDialogError('')
    setDialogNotice('')
  }

  /** Speichert eine neue oder geänderte Aufgabe nach serverseitiger Prüfung. */
  async function saveTask(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setSaving(true); setDialogError(''); setDialogNotice('')
    try {
      const base = {
        title: draft.title,
        description: draft.description,
        status: draft.status,
        dueAt: draft.dueAt || null,
        assigneeIds: draft.assigneeIds,
        groupId: draft.groupId || null,
      }
      const payload = draft.taskId
        ? { ...base, clearDueAt: !draft.dueAt, clearGroupId: !draft.groupId }
        : base
      const saved = await api<TaskItem>(
        draft.taskId ? `/api/tasks/${encodeURIComponent(draft.taskId)}` : '/api/tasks',
        {
          method: draft.taskId ? 'PATCH' : 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(payload),
        })
      setTasks((current) => {
        const exists = current.some((item) => item.taskId === saved.taskId)
        return exists ? current.map((item) => item.taskId === saved.taskId ? saved : item) : [saved, ...current]
      })
      setSelected(null)
      setDraft(null)
      setNotice('Die Aufgabe wurde gespeichert.')
      setRefresh((value) => value + 1)
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Die Aufgabe konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Speichert einen Kommentar zur geöffneten Aufgabe und zeigt ihn chronologisch an. */
  async function saveComment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected) return
    setSavingComment(true); setDialogError(''); setDialogNotice('')
    try {
      const created = await api<TaskComment>(`/api/tasks/${encodeURIComponent(selected.taskId)}/comments`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ body: commentBody }),
      })
      const updated = { ...selected, comments: [...selected.comments, created] }
      setSelected(updated)
      setTasks((current) => current.map((item) => item.taskId === updated.taskId ? updated : item))
      setCommentBody('')
      setDialogNotice('Der Kommentar wurde gespeichert.')
    } catch (cause) {
      setDialogError(cause instanceof Error ? cause.message : 'Der Kommentar konnte nicht gespeichert werden.')
    } finally {
      setSavingComment(false)
    }
  }

  if (!canRead) {
    return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header><div className="dt-content"><section className="dt-card"><p role="alert">Keine Leseberechtigung für Aufgaben.</p></section></div></main></div>
  }

  const assigneeChoices = [...options.assignees]
  for (const item of selected ? [selected] : []) {
    item.assigneeIds.forEach((id, index) => {
      if (!assigneeChoices.some((option) => option.administratorId === id))
        assigneeChoices.push({ administratorId: id, name: item.assigneeNames[index] ?? 'Unbekannt', email: '' })
    })
  }
  const groupChoices = [...options.groups]
  if (selected?.groupId && !groupChoices.some((group) => group.groupId === selected.groupId))
    groupChoices.push({ groupId: selected.groupId, name: selected.groupName ?? 'Gruppe' })

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      meetingsActive="tasks"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateTasks={() => undefined}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Termine, Sitzungen und Aufgaben</p><h1>Aufgaben<span className="dt-dot">.</span></h1></div>
        {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={openCreate}>Aufgabe anlegen</button>}
      </header>
      <div className="dt-content">
        {notice && !draft && !selected && !deleteTarget && <p className="dt-success" role="status">{notice}</p>}
        {error && !draft && !selected && !deleteTarget && <p className="dt-error" role="alert">{error}</p>}
        <div className="task-filters" role="group" aria-label="Aufgabenfilter">
          <label className="dt-field"><span className="dt-field__label">Status</span>
            <select className="dt-select" value={statusFilter} onChange={(event) => setStatusFilter(event.target.value)}>
              <option value="">Alle Status</option>
              {statuses.map((value) => <option key={value} value={value}>{statusLabel(value)}</option>)}
            </select>
          </label>
          <label className="dt-field"><span className="dt-field__label">Zuständigkeit</span>
            <select className="dt-select" value={assigneeFilter} onChange={(event) => setAssigneeFilter(event.target.value)}>
              <option value="">Alle Zuständigkeiten</option>
              <option value="unassigned">Nicht zugewiesen</option>
              {options.assignees.map((option) => <option key={option.administratorId} value={option.administratorId}>{option.name}</option>)}
            </select>
          </label>
          <label className="dt-field"><span className="dt-field__label">Fällig von</span>
            <input className="dt-input" type="date" value={dueFrom} onChange={(event) => setDueFrom(event.target.value)} />
          </label>
          <label className="dt-field"><span className="dt-field__label">Fällig bis</span>
            <input className="dt-input" type="date" value={dueTo} onChange={(event) => setDueTo(event.target.value)} />
          </label>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => {
            setStatusFilter(''); setAssigneeFilter(''); setDueFrom(''); setDueTo('')
          }}>Filter zurücksetzen</button>
        </div>
        <section className="dt-tablecard" aria-label="Aufgabenliste">
          <div className="dt-tablecard__head"><span>{loading ? 'Aufgaben werden geladen.' : `${total} Aufgaben`}</span></div>
          {loading ? <p role="status">Aufgaben werden geladen.</p>
            : tasks.length === 0 ? <p className="dt-muted">Keine Aufgaben gefunden.</p>
              : <div className="dt-table-scroll"><table className="dt-table">
                <thead><tr><th>Titel</th><th>Status</th><th>Fälligkeit</th><th>Zuständigkeit</th><th>Gruppe</th><th>Aktionen</th></tr></thead>
                <tbody>{tasks.map((item) => <tr key={item.taskId}>
                  <td className="dt-cell-strong">{item.title}</td>
                  <td><span className={`dt-badge ${item.status === 'Done' ? 'dt-badge--green' : item.status === 'Cancelled' ? 'dt-badge--neutral' : item.status === 'InProgress' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{statusLabel(item.status)}</span></td>
                  <td>{formatDate(item.dueAt)}</td>
                  <td>{item.assigneeNames.length > 0 ? item.assigneeNames.join(', ') : 'Nicht zugewiesen'}</td>
                  <td>{item.groupName ?? 'Keine Gruppenbeschränkung'}</td>
                  <td className="member-table-actions">
                    <button className="dt-btn dt-btn--secondary" type="button" onClick={() => openTask(item)}>Öffnen</button>
                    {canWrite && (item.status === 'Done' || item.status === 'Cancelled') && <button className="dt-btn dt-btn--danger" type="button" onClick={() => openDelete(item)}>Löschen</button>}
                  </td>
                </tr>)}</tbody>
              </table></div>}
        </section>
      </div>
    </main>
    {deleteTarget && <div className="dt-backdrop" role="presentation" onClick={(event) => { if (event.target === event.currentTarget && !deleting) closeDelete() }}>
      <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="task-delete-title">
        <form onSubmit={(event) => { event.preventDefault(); void removeTask() }}>
          <div className="dt-modal__head">
            <div><p className="dt-kicker">Aufgabe</p><h2 id="task-delete-title">Aufgabe löschen<span className="dt-dot">.</span></h2></div>
            <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={deleting} onClick={closeDelete}>×</button>
          </div>
          <div className="dt-modal__body">
            <p>Die Aufgabe „{deleteTarget.title}“ wird endgültig gelöscht und kann nicht wiederhergestellt werden.</p>
            <p>Kommentare zur Aufgabe werden ebenfalls entfernt.</p>
            {deleteError && <p className="dt-error" role="alert">{deleteError}</p>}
          </div>
          <div className="dt-modal__foot">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={deleting} autoFocus onClick={closeDelete}>Abbrechen</button>
            <button className="dt-btn dt-btn--danger" type="submit" disabled={deleting}>{deleting ? 'Wird gelöscht' : 'Endgültig löschen'}</button>
          </div>
        </form>
      </section>
    </div>}
    {draft && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !saving) closeDialog() }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="task-dialog-title">
        <div className="dt-modal__head">
          <div><p className="dt-kicker">Aufgabe</p><h2 id="task-dialog-title">{draft.taskId ? 'Aufgabe bearbeiten' : 'Aufgabe anlegen'}<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={saving} onClick={closeDialog}>×</button>
        </div>
        <form onSubmit={saveTask}>
          <div className="dt-modal__body">
            {dialogError && <p className="dt-error" role="alert">{dialogError}</p>}
            {dialogNotice && <p className="dt-success" role="status">{dialogNotice}</p>}
            <div className="dt-form">
              <label className="dt-field"><span className="dt-field__label">Titel</span>
                <input className="dt-input" required maxLength={300} value={draft.title} onChange={(event) => setDraft({ ...draft, title: event.target.value })} />
              </label>
              <label className="dt-field"><span className="dt-field__label">Beschreibung</span>
                <textarea className="dt-input" rows={4} maxLength={5000} value={draft.description} onChange={(event) => setDraft({ ...draft, description: event.target.value })} />
              </label>
              <div className="event-form-grid">
                <label className="dt-field"><span className="dt-field__label">Status</span>
                  <select className="dt-select" value={draft.status} onChange={(event) => setDraft({ ...draft, status: event.target.value })}>
                    {statuses.map((value) => <option key={value} value={value}>{statusLabel(value)}</option>)}
                  </select>
                </label>
                <label className="dt-field"><span className="dt-field__label">Fälligkeit</span>
                  <input className="dt-input" type="date" value={draft.dueAt} onChange={(event) => setDraft({ ...draft, dueAt: event.target.value })} />
                </label>
              </div>
              <fieldset className="dt-field task-assignees">
                <legend className="dt-field__label">Zuständigkeit</legend>
                {assigneeChoices.length === 0 ? <p className="dt-muted">Keine zuweisbaren Administrationskonten vorhanden.</p>
                  : <div className="admin-checklist">
                    {assigneeChoices.map((option) => <label className="dt-check" key={option.administratorId}>
                      <input type="checkbox" checked={draft.assigneeIds.includes(option.administratorId)}
                        onChange={(event) => setDraft({
                          ...draft,
                          assigneeIds: event.target.checked
                            ? [...draft.assigneeIds, option.administratorId]
                            : draft.assigneeIds.filter((id) => id !== option.administratorId),
                        })} />{option.name}
                    </label>)}
                  </div>}
              </fieldset>
              <label className="dt-field"><span className="dt-field__label">Gruppe</span>
                <select className="dt-select" value={draft.groupId} onChange={(event) => setDraft({ ...draft, groupId: event.target.value })}>
                  <option value="">Keine Gruppenbeschränkung</option>
                  {groupChoices.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}
                </select>
                <span className="dt-field__note">Gruppenbeschränkte Aufgaben sind nur für zugeordnete Konten sichtbar.</span>
              </label>
            </div>
          </div>
          <div className="dt-modal__foot">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={closeDialog}>Abbrechen</button>
            {canWrite && <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{saving ? 'Speichern läuft' : draft.taskId ? 'Änderungen speichern' : 'Aufgabe speichern'}</button>}
          </div>
        </form>
      </section>
    </div>}
    {selected && !draft && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !savingComment) closeDialog() }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="task-detail-title">
        <div className="dt-modal__head">
          <div><p className="dt-kicker">Aufgabe</p><h2 id="task-detail-title">{selected.title}<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" disabled={savingComment} onClick={closeDialog}>×</button>
        </div>
        <div className="dt-modal__body">
          {dialogError && <p className="dt-error" role="alert">{dialogError}</p>}
          {dialogNotice && <p className="dt-success" role="status">{dialogNotice}</p>}
          {selected.description && <p className="task-description">{selected.description}</p>}
          <dl className="profile-details">
            <div><dt>Status</dt><dd>{statusLabel(selected.status)}</dd></div>
            <div><dt>Fälligkeit</dt><dd>{formatDate(selected.dueAt)}</dd></div>
            <div><dt>Zuständigkeit</dt><dd>{selected.assigneeNames.length > 0 ? selected.assigneeNames.join(', ') : 'Nicht zugewiesen'}</dd></div>
            <div><dt>Gruppe</dt><dd>{selected.groupName ?? 'Keine Gruppenbeschränkung'}</dd></div>
          </dl>
          <section className="meeting-section" aria-label="Kommentare">
            <h3>Kommentare</h3>
            {selected.comments.length === 0 ? <p className="dt-muted">Noch keine Kommentare vorhanden.</p>
              : <ol className="task-comments">
                {selected.comments.map((comment) => <li key={comment.taskCommentId}>
                  <p>{comment.body}</p>
                  <p className="dt-muted"><strong>{comment.authorName}</strong> · {formatDateTime(comment.createdAt, timeZone)}</p>
                </li>)}
              </ol>}
            {canWrite && <form className="task-comment-form" onSubmit={saveComment}>
              <label className="dt-field"><span className="dt-field__label">Neuer Kommentar</span>
                <textarea className="dt-input" rows={3} maxLength={5000} required value={commentBody} onChange={(event) => setCommentBody(event.target.value)} />
              </label>
              <button className="dt-btn dt-btn--secondary" type="submit" disabled={savingComment || !commentBody.trim()}>{savingComment ? 'Speichern läuft' : 'Kommentar speichern'}</button>
            </form>}
          </section>
          {canWrite && <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => editTask(selected)}>Bearbeiten</button></div>}
        </div>
        <div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={savingComment} onClick={closeDialog}>Schließen</button></div>
      </section>
    </div>}
  </div>
}
