import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import { FileDialog } from './FileDialogs'

type MemberOption = { memberId: string; name: string }
type GroupOption = { groupId: string; name: string }
type ChatOptions = { members: MemberOption[]; groups: GroupOption[] }
type Membership = { memberId: string; memberName: string; role: string; joinedAt: string }
type ChatRoom = {
  chatRoomId: string
  name: string
  roomType: string
  groupId: string | null
  groupName: string | null
  postingPolicy: string
  isPublic: boolean
  members: Membership[]
}
type ChatMessage = {
  chatMessageId: string
  chatRoomId: string
  senderId: string
  senderName: string
  body: string
  sentAt: string
  reportStatus: string
  reportedByMemberId: string | null
  reportedByName: string | null
  reportedAt: string | null
  reportReason: string | null
  isHidden: boolean
}
type RoomDraft = { chatRoomId?: string; name: string; groupId: string; isPublic: boolean; postingPolicy: string }
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  permissions: string[]
  busy: boolean
  onLogout: () => void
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
function formatDateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
}

/** Verwaltet Chaträume, Mitgliedschaften, Meldungen und Moderationsaktionen. */
export default function ChatAdminPage({ email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout }: Props) {
  const canReadMessages = permissions.includes('tasks.read')
  const canWrite = canReadMessages && permissions.includes('tasks.write')
  const canDelete = permissions.includes('members.write')
  const [rooms, setRooms] = useState<ChatRoom[]>([])
  const [options, setOptions] = useState<ChatOptions>({ members: [], groups: [] })
  const [selected, setSelected] = useState<ChatRoom | null>(null)
  const [messages, setMessages] = useState<ChatMessage[]>([])
  const [draft, setDraft] = useState<RoomDraft | null>(null)
  const [memberDraft, setMemberDraft] = useState({ memberId: '', role: 'Member' })
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [deleteTarget, setDeleteTarget] = useState<ChatRoom | null>(null)
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState('')
  const roomListHeading = useRef<HTMLHeadingElement>(null)
  const roomListRequest = useRef(0)
  const selectedRoomId = useRef<string | null>(null)

  /** Lädt die Raumliste und bei Verwaltungsrechten die Formularoptionen. */
  const loadRooms = useCallback(async () => {
    const request = ++roomListRequest.current
    try {
      const [roomList, optionList] = await Promise.all([
        api<ChatRoom[]>('/api/chat-rooms'),
        canWrite ? api<ChatOptions>('/api/chat-rooms/options') : null,
      ])
      if (request !== roomListRequest.current) return
      setRooms(roomList)
      if (optionList) setOptions(optionList)
      setSelected(current => current ? roomList.find(room => room.chatRoomId === current.chatRoomId) ?? null : null)
    } catch (cause) {
      if (request === roomListRequest.current) setError(cause instanceof Error ? cause.message : 'Chaträume konnten nicht geladen werden.')
    }
    finally { setLoading(false) }
  }, [canWrite])

  /** Zeigt den Verlauf nur, solange der angefragte Raum ausgewählt ist. */
  async function loadMessages(roomId: string) {
    try {
      const list = await api<ChatMessage[]>(`/api/chat-rooms/${encodeURIComponent(roomId)}/messages`)
      if (selectedRoomId.current === roomId) setMessages(list)
    } catch (cause) {
      if (selectedRoomId.current === roomId) setError(cause instanceof Error ? cause.message : 'Nachrichten konnten nicht geladen werden.')
    }
  }

  useEffect(() => { void loadRooms() }, [loadRooms])

  /** Wählt einen Raum aus und lädt seinen Nachrichtenverlauf. */
  async function openRoom(room: ChatRoom) {
    selectedRoomId.current = room.chatRoomId
    setMessages([])
    setSelected(room); setError(''); setNotice('')
    await loadMessages(room.chatRoomId)
  }

  /** Löscht den bestätigten Raum und entfernt seinen Verlauf aus der Ansicht. */
  async function deleteRoom() {
    if (!deleteTarget || deleting) return
    const id = deleteTarget.chatRoomId
    setDeleting(true)
    setDeleteError('')
    try {
      await api(`/api/chat-rooms/${encodeURIComponent(id)}?confirmed=true`, { method: 'DELETE' })
      roomListRequest.current++
      setRooms(current => current.filter(room => room.chatRoomId !== id))
      if (selectedRoomId.current === id) {
        selectedRoomId.current = null
        setSelected(null)
        setMessages([])
      }
      setDeleteTarget(null)
      setError('')
      setNotice('Der Chat wurde gelöscht.')
      window.requestAnimationFrame(() => roomListHeading.current?.focus())
    } catch (cause) {
      setDeleteError(cause instanceof Error ? cause.message : 'Der Chat konnte nicht gelöscht werden.')
    } finally { setDeleting(false) }
  }

  function startEdit(room: ChatRoom) {
    setDraft({ chatRoomId: room.chatRoomId, name: room.name, groupId: room.groupId ?? '', isPublic: room.isPublic, postingPolicy: room.postingPolicy })
  }

  async function saveRoom(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setError(''); setNotice('')
    try {
      const body = { name: draft.name, roomType: 'Group', groupId: draft.groupId || null, isPublic: draft.isPublic, postingPolicy: draft.postingPolicy }
      if (draft.chatRoomId) await api(`/api/chat-rooms/${encodeURIComponent(draft.chatRoomId)}`, { method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
      else await api('/api/chat-rooms', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
      setDraft(null); setNotice(draft.chatRoomId ? 'Der Chatraum wurde geändert.' : 'Der Gruppenchat wurde angelegt.')
      await loadRooms()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Der Chatraum konnte nicht gespeichert werden.') }
  }

  async function addMember(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected) return
    setError(''); setNotice('')
    try {
      await api(`/api/chat-rooms/${encodeURIComponent(selected.chatRoomId)}/members`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ memberId: memberDraft.memberId, role: memberDraft.role }),
      })
      setMemberDraft({ memberId: '', role: 'Member' }); setNotice('Die Mitgliedschaft wurde gespeichert.')
      await loadRooms()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Mitgliedschaft konnte nicht gespeichert werden.') }
  }

  async function removeMember(memberId: string) {
    if (!selected) return
    setError(''); setNotice('')
    try {
      await api(`/api/chat-rooms/${encodeURIComponent(selected.chatRoomId)}/members/${encodeURIComponent(memberId)}`, { method: 'DELETE' })
      setNotice('Das Mitglied wurde entfernt.'); await loadRooms()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Das Mitglied konnte nicht entfernt werden.') }
  }

  async function moderate(message: ChatMessage, change: { reportStatus?: string; isHidden?: boolean }) {
    setError(''); setNotice('')
    try {
      await api(`/api/chat-messages/${encodeURIComponent(message.chatMessageId)}`, {
        method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(change),
      })
      setNotice('Die Moderation wurde gespeichert.')
      if (selected) await loadMessages(selected.chatRoomId)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Moderation konnte nicht gespeichert werden.') }
  }

  return <div className="dt-app"><AppSidebar
    email={email} organizationName={organizationName} organizationLogoUrl={organizationLogoUrl}
    organizationLogoError={organizationLogoError} permissions={permissions} busy={busy}
    onLogout={onLogout} filesActive="chat"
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
    onNavigateTasks={() => window.location.assign('/?bereich=aufgaben')}
    onNavigateChat={() => window.location.assign('/?bereich=chat')}
    onNavigateAdministration={(section) => window.location.assign(`/?bereich=administration&abschnitt=${section}`)}
  /><main className="dt-main">
    <header className="dt-topbar">
      <div><p className="dt-kicker">Mitglieder App</p><h1>Chat<span className="dt-dot">.</span></h1></div>
      {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => setDraft({ name: '', groupId: '', isPublic: false, postingPolicy: 'AllMembers' })}>Gruppenchat anlegen</button>}
    </header>
    <div className="dt-content">
      {notice && <p className="dt-success" role="status">{notice}</p>}
      {error && <p className="dt-error" role="alert">{error}</p>}
      {loading && <p role="status">Chaträume werden geladen.</p>}
      <div className="chat-admin-layout">
        <section className="dt-card">
          <h2 ref={roomListHeading} tabIndex={-1}>Chaträume</h2>
          {rooms.length === 0 ? <p className="dt-muted">Keine Chaträume vorhanden.</p> : <ul className="chat-admin-list">
            {rooms.map(room => <li key={room.chatRoomId} className={selected?.chatRoomId === room.chatRoomId ? 'is-selected' : ''}>
              {canReadMessages ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void openRoom(room)}>
                {room.name} ({room.roomType === 'Direct' ? 'Direkt' : 'Gruppe'})
              </button> : <strong>{room.name} ({room.roomType === 'Direct' ? 'Direkt' : 'Gruppe'})</strong>}
              <span className="dt-muted">{room.members.length} Mitglieder{room.groupName ? ` · ${room.groupName}` : ''}</span>
              {canWrite && room.roomType === 'Group' && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => startEdit(room)}>Bearbeiten</button>}
              {canDelete && <button className="dt-btn dt-btn--danger" type="button" aria-label={`Chat löschen: ${room.name}`}
                onClick={() => { setDeleteError(''); setDeleteTarget(room) }}>Chat löschen</button>}
            </li>)}
          </ul>}
        </section>
        {selected && <section className="dt-card">
          <h2>{selected.name}</h2>
          {selected.roomType === 'Group' && <p className="dt-muted">{selected.postingPolicy === 'RoomAdminsOnly' ? 'Nur Raumverantwortliche schreiben' : 'Alle Mitglieder schreiben'} · {selected.isPublic ? 'Öffentlich beitretbar' : 'Nur eingeladene Mitglieder'}</p>}
          {selected.roomType === 'Group' && canWrite && <>
            {selected.members.length > 0 && <ul className="chat-admin-list">{selected.members.map(member => <li key={member.memberId}>
              <span>{member.memberName} ({member.role === 'RoomAdmin' ? 'Raumverwaltung' : 'Mitglied'})</span>
              <button className="dt-btn dt-btn--danger" type="button" onClick={() => void removeMember(member.memberId)}>Entfernen</button>
            </li>)}</ul>}
            <form className="chat-admin-form" onSubmit={addMember}>
              <label className="dt-field"><span className="dt-field__label">Mitglied</span><select className="dt-select" value={memberDraft.memberId} onChange={event => setMemberDraft({ ...memberDraft, memberId: event.target.value })}><option value="">Bitte wählen</option>{options.members.filter(member => selected.members.every(item => item.memberId !== member.memberId)).map(member => <option key={member.memberId} value={member.memberId}>{member.name}</option>)}</select></label>
              <label className="dt-field"><span className="dt-field__label">Rolle</span><select className="dt-select" value={memberDraft.role} onChange={event => setMemberDraft({ ...memberDraft, role: event.target.value })}><option value="Member">Mitglied</option><option value="RoomAdmin">Raumverwaltung</option></select></label>
              <button className="dt-btn dt-btn--secondary" type="submit">Mitglied hinzufügen</button>
            </form>
          </>}
          <h3>Nachrichten</h3>
          {messages.length === 0 ? <p className="dt-muted">Keine Nachrichten vorhanden.</p> : <ul className="chat-message-list">
            {messages.map(message => <li key={message.chatMessageId} className={message.isHidden ? 'is-hidden' : ''}>
              <strong>{message.senderName}</strong> <span className="dt-muted">{formatDateTime(message.sentAt)}</span>
              <p>{message.body}</p>
              {message.isHidden && <p className="dt-muted">Ausgeblendet</p>}
              {message.reportStatus !== 'None' && <p className="dt-muted">Meldung: {message.reportStatus === 'Resolved' ? 'Erledigt' : 'Gemeldet'}{message.reportedByName ? ` durch ${message.reportedByName}` : ''}{message.reportReason ? ` – ${message.reportReason}` : ''}</p>}
              {canWrite && <div className="admin-actions">
                {message.reportStatus === 'Reported' && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void moderate(message, { reportStatus: 'Resolved' })}>Meldung erledigen</button>}
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void moderate(message, { isHidden: !message.isHidden })}>{message.isHidden ? 'Einblenden' : 'Ausblenden'}</button>
              </div>}
            </li>)}
          </ul>}
        </section>}
      </div>
      {deleteTarget && canDelete && <FileDialog kicker="Chat" title="Chat löschen" small busy={deleting} error={deleteError}
        onClose={() => setDeleteTarget(null)} onSubmit={() => void deleteRoom()}
        actions={<button className="dt-btn dt-btn--danger" type="submit" disabled={deleting}>Endgültig löschen</button>}>
        <p>„{deleteTarget.name}“ wird für alle Teilnehmenden samt Nachrichtenverlauf dauerhaft gelöscht.</p>
      </FileDialog>}
      {draft && canWrite && <div className="dt-backdrop" role="presentation" onMouseDown={event => { if (event.target === event.currentTarget) setDraft(null) }}>
        <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="chat-dialog-title">
          <div className="dt-modal__head"><div><p className="dt-kicker">Chat</p><h2 id="chat-dialog-title">{draft.chatRoomId ? 'Gruppenchat bearbeiten' : 'Gruppenchat anlegen'}<span className="dt-dot">.</span></h2></div><button className="dt-modal__close" type="button" onClick={() => setDraft(null)}>Schließen</button></div>
          <form className="dt-form dt-modal__body" onSubmit={saveRoom}>
            <label className="dt-field"><span className="dt-field__label">Name</span><input className="dt-input" required maxLength={200} value={draft.name} onChange={event => setDraft({ ...draft, name: event.target.value })} /></label>
            <label className="dt-field"><span className="dt-field__label">Gruppe (optional)</span><select className="dt-select" value={draft.groupId} onChange={event => setDraft({ ...draft, groupId: event.target.value })}><option value="">Keine Gruppenbindung</option>{options.groups.map(group => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}</select></label>
            <label className="dt-field"><span className="dt-field__label">Schreibregel</span><select className="dt-select" value={draft.postingPolicy} onChange={event => setDraft({ ...draft, postingPolicy: event.target.value })}><option value="AllMembers">Alle Mitglieder</option><option value="RoomAdminsOnly">Nur Raumverwaltung</option></select></label>
            <label className="dt-check"><input type="checkbox" checked={draft.isPublic} onChange={event => setDraft({ ...draft, isPublic: event.target.checked })} />Öffentlich beitretbar</label>
            <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit">Chatraum speichern</button><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDraft(null)}>Abbrechen</button></div>
          </form>
        </section>
      </div>}
    </div>
  </main></div>
}
