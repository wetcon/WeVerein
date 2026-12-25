import { Fragment, useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { Dispatch, FormEvent, SetStateAction } from 'react'
import { MEMBER_APP_HELP_URL } from './help'
import NavigationIcon from './NavigationIcon'
import { exchangeChange, exchangeRequest, portalDatePart, portalDateTime } from './memberPortalFormat'
import { MemberInitials } from './MemberPortalUi'

export type Room = {
  chatRoomId: string; name: string; roomType: string; joined: boolean; canJoin: boolean; canPost: boolean
  latestMessage?: { body: string; sentAt: string } | null; unreadCount: number; memberCount: number
}
type MemberChatProps = {
  memberId: string
  timeZone?: string
  rooms: Room[] | null
  setRooms: Dispatch<SetStateAction<Room[] | null>>
  selectedId: string
  onSelect: (roomId: string) => void
  onBack: () => void
}
type Message = { chatMessageId: string; senderId: string; senderName: string; body: string; sentAt: string; reportStatus: string }
type Contact = { memberId: string; name: string }
const refreshInterval = 4000

/** Zeigt laufende Gespräche und getrennt davon beitretbare Gruppenräume. */
export default function MemberChat({ memberId, timeZone, rooms, setRooms, selectedId, onSelect, onBack }: MemberChatProps) {
  const [contacts, setContacts] = useState<Contact[] | null>(null)
  const [contactId, setContactId] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [loadError, setLoadError] = useState('')
  const selected = rooms?.find((room) => room.chatRoomId === selectedId && room.joined)

  useEffect(() => {
    if (busy) return
    const controller = new AbortController()
    let timer: number
    /** Aktualisiert Vorschauen und Raumrechte, ohne sich überlappende Abfragen zu starten. */
    async function refresh() {
      try {
        const result = await exchangeRequest<Room[]>('chat-rooms', 'Die Chats konnten nicht geladen werden.', { signal: controller.signal })
        if (controller.signal.aborted) return
        setRooms(result)
        setLoadError('')
      } catch (cause) {
        if (!controller.signal.aborted) {
          if (cause instanceof Error && (cause.cause === 401 || cause.cause === 403)) setRooms(null)
          setLoadError((cause as Error).message)
        }
      } finally {
        if (!controller.signal.aborted) timer = window.setTimeout(refresh, refreshInterval)
      }
    }
    void refresh()
    return () => { controller.abort(); window.clearTimeout(timer) }
  }, [busy, setRooms])

  /** Öffnet die Auswahl der berechtigten Direktchat-Partner. */
  async function chooseContact() {
    setBusy(true)
    setError('')
    try {
      const options = await exchangeRequest<{ members: Contact[] }>('chat-options', 'Die Kontakte konnten nicht geladen werden.')
      setContacts(options.members)
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  /** Öffnet einen vorhandenen oder soeben angelegten Direktchat beziehungsweise Gruppenchat. */
  async function enterRoom(room?: Room) {
    setBusy(true)
    setError('')
    try {
      const joined = room
        ? await exchangeRequest<Room>(`chat-rooms/${room.chatRoomId}/join`, 'Der Beitritt ist nicht möglich.', { method: 'POST' })
        : await exchangeRequest<Room>('chat-rooms/direct', 'Der Direktchat konnte nicht geöffnet werden.', exchangeChange({ memberId: contactId }))
      setRooms((current) => [...(current ?? []).filter((item) => item.chatRoomId !== joined.chatRoomId), joined])
      setContacts(null)
      setContactId('')
      onSelect(joined.chatRoomId)
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  /** Entfernt den Zähler eines gelesenen Gesprächs bis zur nächsten Aktualisierung der Liste. */
  function markRead(roomId: string) {
    setRooms((current) => current?.map((room) => room.chatRoomId === roomId ? { ...room, unreadCount: 0 } : room) ?? null)
  }

  const conversations = (rooms ?? []).filter((room) => room.joined).sort((left, right) =>
    (right.latestMessage ? Date.parse(right.latestMessage.sentAt) : 0) - (left.latestMessage ? Date.parse(left.latestMessage.sentAt) : 0)
    || left.name.localeCompare(right.name, 'de'))
  const available = rooms?.filter((room) => !room.joined && room.canJoin) ?? []

  return <section className={`member-chat${selected ? ' member-chat--open' : ''}`} aria-label="Chat">
    <div className="member-chat__list">
      <div className="member-exchange-heading">
        <h2>Chats</h2>
        <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void chooseContact()}><NavigationIcon name="add" />Neuer Chat</button>
      </div>
      {loadError && <p role="alert">{loadError}</p>}
      {!rooms && !loadError && <p role="status">Chats werden geladen.</p>}
      {error && <p role="alert">{error}</p>}
      {contacts && <form className="member-exchange-form" onSubmit={(event) => { event.preventDefault(); void enterRoom() }}>
        <label className="dt-field"><span className="dt-field__label">Direktchat mit Mitglied</span>
          <select className="dt-select" required value={contactId} onChange={(event) => setContactId(event.target.value)}>
            <option value="">{contacts.length ? 'Bitte wählen' : 'Keine Kontakte verfügbar'}</option>
            {contacts.map((contact) => <option key={contact.memberId} value={contact.memberId}>{contact.name}</option>)}
          </select>
        </label>
        <div className="profile-actions">
          <button className="dt-btn dt-btn--primary" disabled={busy || !contactId} type="submit"><NavigationIcon name="chat" />Chat öffnen</button>
          <button className="dt-btn dt-btn--secondary" disabled={busy} type="button" onClick={() => setContacts(null)}><NavigationIcon name="close" />Abbrechen</button>
        </div>
      </form>}
      {rooms && !conversations.length && <p>Sie haben noch keine Gespräche.</p>}
      <ul className="member-exchange-list" aria-label="Meine Gespräche">
        {conversations.map((room) => <li key={room.chatRoomId}>
          <button type="button" className="member-exchange-row" aria-current={room.chatRoomId === selectedId ? 'true' : undefined} onClick={() => onSelect(room.chatRoomId)}>
            <MemberInitials name={room.name} />
            <span><strong>{room.name}</strong>{room.latestMessage && <span className="member-chat__preview">{room.latestMessage.body}</span>}</span>
            <span className="member-exchange-row__meta">
              {room.latestMessage && <time dateTime={room.latestMessage.sentAt}>{portalDateTime(room.latestMessage.sentAt, timeZone)}</time>}
              {room.unreadCount > 0 && <span className="member-count">{room.unreadCount}<span className="visually-hidden"> ungelesen</span></span>}
            </span>
          </button>
        </li>)}
      </ul>
      {available.length > 0 && <section aria-label="Beitretbare Gruppenchats">
        <h3>Beitretbare Gruppenchats</h3>
        <ul className="member-exchange-list">{available.map((room) => <li key={room.chatRoomId} className="member-chat__join">
          <span><NavigationIcon name="groups" /> {room.name}</span>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void enterRoom(room)}><NavigationIcon name="add" />Beitreten</button>
        </li>)}</ul>
      </section>}
    </div>
    {selected && <Conversation key={selected.chatRoomId} room={selected} memberId={memberId} timeZone={timeZone} onBack={onBack} onRead={markRead} />}
  </section>
}

/** Zeigt den Nachrichtenverlauf mit unabhängiger Aktualisierung, Eingabe und Meldung. */
function Conversation({ room, memberId, timeZone, onBack, onRead }: { room: Room; memberId: string; timeZone?: string; onBack: () => void; onRead: (roomId: string) => void }) {
  const [messages, setMessages] = useState<Message[] | null>(null)
  const [draft, setDraft] = useState('')
  const [busy, setBusy] = useState(false)
  const [loadError, setLoadError] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const heading = useRef<HTMLHeadingElement>(null)
  const panel = useRef<HTMLDivElement>(null)
  const history = useRef<HTMLDivElement>(null)
  const atBottom = useRef(true)
  const lastRead = useRef('')
  const path = `chat-rooms/${room.chatRoomId}/messages`

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const viewport = window.visualViewport
    if (!viewport) return
    /** Hält die Eingabe bei eingeblendeter Bildschirmtastatur im sichtbaren Teil des Fensters. */
    function resize() {
      const element = panel.current
      if (!element || !viewport) return
      element.style.setProperty('--chat-viewport', `${viewport.height}px`)
      element.style.setProperty('--chat-offset', `${viewport.offsetTop}px`)
      const composer = element.querySelector('.member-chat__composer')
      if (window.innerHeight - viewport.height > 100 && composer?.contains(document.activeElement)) {
        composer.scrollIntoView({ block: 'nearest' })
      }
    }
    resize()
    viewport.addEventListener('resize', resize)
    viewport.addEventListener('scroll', resize)
    return () => {
      viewport.removeEventListener('resize', resize)
      viewport.removeEventListener('scroll', resize)
    }
  }, [])

  useEffect(() => {
    if (busy) return
    const controller = new AbortController()
    let timer: number
    /** Liest nur den geöffneten Verlauf und verwirft Antworten nach einem Raumwechsel. */
    async function refresh() {
      try {
        const result = await exchangeRequest<Message[]>(path, 'Die Nachrichten konnten nicht geladen werden.', { signal: controller.signal })
        if (controller.signal.aborted) return
        setMessages(result)
        setLoadError('')
      } catch (cause) {
        if (!controller.signal.aborted) {
          setMessages(null)
          setLoadError((cause as Error).message)
        }
      } finally {
        if (!controller.signal.aborted) timer = window.setTimeout(refresh, refreshInterval)
      }
    }
    void refresh()
    return () => { controller.abort(); window.clearTimeout(timer) }
  }, [path, busy])

  useLayoutEffect(() => {
    if (atBottom.current && history.current) history.current.scrollTop = history.current.scrollHeight
  }, [messages])

  useEffect(() => {
    const newest = messages?.at(-1)?.chatMessageId
    if (!newest || newest === lastRead.current || !atBottom.current || document.visibilityState === 'hidden') return
    lastRead.current = newest
    fetch(`/api/member-access/chat-rooms/${room.chatRoomId}/read`, exchangeChange({ chatMessageId: newest }))
      .then((response) => {
        if (!response.ok) throw new Error()
        onRead(room.chatRoomId)
      })
      .catch(() => { if (lastRead.current === newest) lastRead.current = '' })
  }, [messages, onRead, room.chatRoomId])

  /** Speichert die Eingabe und behält den Entwurf bei einem Fehler. */
  async function send(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setError(''); setNotice('')
    try {
      const created = await exchangeRequest<Message>(path, 'Die Nachricht konnte nicht gesendet werden.', exchangeChange({ body: draft }))
      atBottom.current = true
      setMessages((current) => [...(current ?? []).filter((item) => item.chatMessageId !== created.chatMessageId), created])
      setDraft('')
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  /** Meldet eine Nachricht, ohne den Verlauf zu verlassen. */
  async function report(messageId: string) {
    const reason = window.prompt('Grund der Meldung (optional):')
    if (reason === null) return
    setBusy(true); setError(''); setNotice('')
    try {
      const updated = await exchangeRequest<Message>(`chat-messages/${messageId}/reports`, 'Die Nachricht konnte nicht gemeldet werden.', exchangeChange({ reason }))
      setMessages((current) => current?.map((item) => item.chatMessageId === messageId ? updated : item) ?? null)
      setNotice('Die Nachricht wurde gemeldet.')
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  /** Benennt den Kalendertag für die Abschnitte im Verlauf. */
  const day = (value: string) => portalDatePart(value, { dateStyle: 'medium' }, timeZone)

  return <div className="member-chat__conversation" ref={panel}>
    <div className="member-chat__head">
      <button type="button" className="member-top__action" aria-label="Zurück zu Chats" onClick={onBack}><NavigationIcon name="back" /></button>
      <MemberInitials name={room.name} />
      <div className="member-top__title"><h2 ref={heading} tabIndex={-1}>{room.name}</h2>
        <p>{room.roomType === 'Direct' ? 'Direktchat' : `${room.memberCount} ${room.memberCount === 1 ? 'Mitglied' : 'Mitglieder'}`}</p></div>
      <a className="member-top__action" href={MEMBER_APP_HELP_URL} target="_blank" rel="noopener noreferrer" aria-label="Hilfe" title="Hilfe"><NavigationIcon name="help" /></a>
    </div>
    <div className="member-chat__history" role="region" aria-label="Nachrichtenverlauf" tabIndex={0} ref={history} onScroll={(event) => {
      const element = event.currentTarget
      atBottom.current = element.scrollHeight - element.scrollTop - element.clientHeight < 32
    }}>
      {loadError ? <p role="alert">{loadError}</p> : !messages ? <p role="status">Nachrichten werden geladen.</p> :
        messages.length === 0 ? <p>Es sind keine Nachrichten vorhanden.</p> : <ol className="member-exchange-list">
          {messages.map((message, index) => <Fragment key={message.chatMessageId}>
            {(index === 0 || day(messages[index - 1].sentAt) !== day(message.sentAt)) && <li className="member-chat__day">{day(message.sentAt)}</li>}
            <li className={`member-chat__bubble${message.senderId === memberId ? ' member-chat__bubble--own' : ''}`}>
            {room.roomType !== 'Direct' && message.senderId !== memberId && <strong>{message.senderName}</strong>}
            <p>{message.body}</p>
            <div className="member-chat__meta">
              <time dateTime={message.sentAt}>{portalDatePart(message.sentAt, { timeStyle: 'short' }, timeZone)}</time>
              {message.reportStatus === 'None' && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void report(message.chatMessageId)}><NavigationIcon name="flag" />Melden</button>}
            </div>
          </li></Fragment>)}
        </ol>}
    </div>
    <div className="member-chat__composer">
      {error && <p role="alert">{error}</p>}
      {notice && <p role="status">{notice}</p>}
      {room.canPost ? <form onSubmit={(event) => void send(event)}>
        <label className="dt-field"><span className="visually-hidden">Nachricht</span><textarea className="dt-input" rows={1} placeholder="Nachricht" maxLength={4000} value={draft} onChange={(event) => setDraft(event.target.value)} readOnly={busy} /></label>
        <button className="member-chat__send" type="submit" aria-label="Senden" disabled={busy || !!loadError || !draft.trim()}><NavigationIcon name="send" /></button>
      </form> : <p>In diesem Raum dürfen Sie derzeit nicht schreiben.</p>}
    </div>
  </div>
}
