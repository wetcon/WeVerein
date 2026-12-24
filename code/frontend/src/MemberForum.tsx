import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import NavigationIcon from './NavigationIcon'
import { exchangeChange, exchangeRequest, portalDateTime } from './memberPortalFormat'

type ForumGroup = { groupId: string; name: string }
type Post = { forumPostId: string; authorName: string; body: string; createdAt: string; isOpeningPost?: boolean }
type Thread = {
  forumThreadId: string; title: string; authorName: string; createdAt: string; visibility: string
  targetGroupIds: string[]; status: string; isOwnThread: boolean; posts: Post[]
}

/** Ermittelt die letzte Beitragsaktivität oder den Erstellzeitpunkt eines leeren Themas. */
function lastActivity(thread: Thread) {
  return thread.posts.at(-1)?.createdAt ?? thread.createdAt
}

type MemberForumProps = {
  timeZone?: string
  threadId: string
  onOpen: (threadId: string, replace: boolean) => void
  onBack: () => void
}

const newThreadId = 'new'

/** Zeigt allgemeine und gruppenbezogene Themenlisten sowie die ausgewählte Diskussion. */
export default function MemberForum({ timeZone, threadId, onOpen, onBack }: MemberForumProps) {
  const [groups, setGroups] = useState<ForumGroup[]>([])
  const [threads, setThreads] = useState<Thread[] | null>(null)
  const [forum, setForum] = useState('')
  const [title, setTitle] = useState('')
  const [openingPost, setOpeningPost] = useState('')
  const [visibility, setVisibility] = useState('AllMembers')
  const [targets, setTargets] = useState<string[]>([])
  const [reply, setReply] = useState('')
  const [answering, setAnswering] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const heading = useRef<HTMLHeadingElement>(null)
  const shown = (threads ?? []).filter((thread) => forum ? thread.targetGroupIds.includes(forum) : thread.visibility === 'AllMembers')
    .sort((left, right) => Date.parse(lastActivity(right)) - Date.parse(lastActivity(left)))
  const selected = threads?.find((thread) => thread.forumThreadId === threadId)
  const creating = threadId === newThreadId

  useEffect(() => {
    const controller = new AbortController()
    const options = { signal: controller.signal }
    Promise.all([
      exchangeRequest<ForumGroup[]>('forum-groups', 'Die Foren konnten nicht geladen werden.', options),
      exchangeRequest<Thread[]>('forum-threads', 'Die Themen konnten nicht geladen werden.', options),
    ]).then(([visibleGroups, visibleThreads]) => {
      if (controller.signal.aborted) return
      setGroups(visibleGroups)
      setThreads(visibleThreads)
    }).catch((cause) => { if (!controller.signal.aborted) setError((cause as Error).message) })
    return () => controller.abort()
  }, [attempt])

  /** Wechselt das Forum oder die Themenansicht und führt den Fokus zum neuen Inhalt. */
  function openView(groupId: string, id = '', replace = false) {
    setForum(groupId); setAnswering(false); setReply(''); setError('')
    if (id !== threadId) onOpen(id, replace)
    window.requestAnimationFrame(() => heading.current?.focus())
  }

  /** Kehrt über den Verlauf zur Themenliste zurück und verwirft eine offene Antwort. */
  function closeView() {
    setAnswering(false); setReply(''); setError('')
    onBack()
  }

  /** Öffnet das Formular mit der Freigabe des aktuellen Forums als Vorauswahl. */
  function newThread() {
    setTitle(''); setOpeningPost('')
    setVisibility(forum ? 'Group' : 'AllMembers')
    setTargets(forum ? [forum] : [])
    openView(forum, newThreadId)
  }

  /** Legt Titel und Eröffnungsbeitrag in einer einzigen Anfrage an. */
  async function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setError('')
    try {
      const created = await exchangeRequest<Thread>('forum-threads', 'Das Thema konnte nicht eröffnet werden.',
        exchangeChange({ title, openingPost, visibility, targetGroupIds: visibility === 'Group' ? targets : [] }))
      setThreads((items) => [created, ...(items ?? [])])
      const targetForum = visibility === 'AllMembers' ? '' : created.targetGroupIds.includes(forum) ? forum : created.targetGroupIds[0]
      openView(targetForum ?? forum, created.forumThreadId, true)
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  /** Ändert den Status eines eigenen Themas und übernimmt den aktuellen Verlauf vom Server. */
  async function toggleStatus(thread: Thread) {
    setBusy(true); setError('')
    try {
      const updated = await exchangeRequest<Thread>(`forum-threads/${thread.forumThreadId}`, 'Der Themenstatus konnte nicht geändert werden.',
        exchangeChange({ status: thread.status === 'Open' ? 'Closed' : 'Open' }, 'PATCH'))
      setThreads((items) => items?.map((item) => item.forumThreadId === updated.forumThreadId ? updated : item) ?? null)
      setAnswering(false)
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  /** Hängt die gespeicherte Antwort an das Thema an und leert danach die Eingabe. */
  async function addPost(event: FormEvent<HTMLFormElement>, thread: Thread) {
    event.preventDefault()
    setBusy(true); setError('')
    try {
      const post = await exchangeRequest<Post>(`forum-threads/${thread.forumThreadId}/posts`, 'Die Antwort konnte nicht gespeichert werden.', exchangeChange({ body: reply }))
      setThreads((items) => items?.map((item) => item.forumThreadId === thread.forumThreadId ? { ...item, posts: [...item.posts, post] } : item) ?? null)
      setReply(''); setAnswering(false)
    } catch (cause) { setError((cause as Error).message) }
    finally { setBusy(false) }
  }

  const forumName = groups.find((group) => group.groupId === forum)?.name ?? 'Allgemein'
  return <section className="member-forum" aria-label="Mitgliederforum">
    <h2>Mitgliederforum</h2>
    <nav className="member-app__subnav member-forum__tabs" aria-label="Foren">
      {[{ groupId: '', name: 'Allgemein' }, ...groups].map((group) => <button className="dt-btn dt-btn--secondary" type="button" key={group.groupId}
        disabled={busy} aria-current={group.groupId === forum ? 'page' : undefined} onClick={() => openView(group.groupId, '', true)}>
        <NavigationIcon name={group.groupId ? 'groups' : 'forum'} />{group.name}
      </button>)}
    </nav>
    <div className="member-forum__content">
      <div className="member-exchange-heading">
        <h3 ref={heading} tabIndex={-1}>{selected?.title ?? (creating ? 'Neues Thema' : forumName)}</h3>
        {(selected || creating) ? <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={closeView}><NavigationIcon name="back" />Zurück zur Themenliste</button>
          : threads && <button className="dt-btn dt-btn--primary" type="button" onClick={newThread}><NavigationIcon name="add" />Neues Thema</button>}
      </div>
      {error && <p role="alert">{error}</p>}
      {!threads ? error ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setError(''); setAttempt(attempt + 1) }}><NavigationIcon name="refresh" />Erneut laden</button>
        : <p role="status">Foren werden geladen.</p>
        : creating ? <form className="member-exchange-form" onSubmit={(event) => void create(event)}>
          <label className="dt-field"><span className="dt-field__label">Titel</span><input className="dt-input" required maxLength={200} value={title} onChange={(event) => setTitle(event.target.value)} /></label>
          <label className="dt-field"><span className="dt-field__label">Eröffnungsbeitrag</span><textarea className="dt-input" required rows={4} maxLength={4000} value={openingPost} onChange={(event) => setOpeningPost(event.target.value)} /></label>
          <label className="dt-field"><span className="dt-field__label">Sichtbarkeit</span><select className="dt-select" value={visibility} onChange={(event) => setVisibility(event.target.value)}>
            <option value="AllMembers">Alle Mitglieder</option>{groups.length > 0 && <option value="Group">Ausgewählte Gruppen</option>}
          </select></label>
          {visibility === 'Group' && <fieldset><legend>Zielgruppen</legend>{groups.map((group) => <label className="dt-check" key={group.groupId}>
            <input type="checkbox" checked={targets.includes(group.groupId)} onChange={(event) => setTargets(event.target.checked ? [...targets, group.groupId] : targets.filter((id) => id !== group.groupId))} />{group.name}
          </label>)}</fieldset>}
          <button className="dt-btn dt-btn--primary" type="submit" disabled={busy || !title.trim() || !openingPost.trim() || (visibility === 'Group' && !targets.length)}><NavigationIcon name="send" />Thema eröffnen</button>
        </form> : selected ? <>
          <div className="member-exchange-heading">
            <span className="dt-badge">{selected.status === 'Open' ? 'Offen' : 'Geschlossen'}</span>
            {selected.isOwnThread && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void toggleStatus(selected)}>
              <NavigationIcon name={selected.status === 'Open' ? 'lock' : 'unlock'} />{selected.status === 'Open' ? 'Thema schließen' : 'Thema wieder öffnen'}
            </button>}
          </div>
          <ol className="member-exchange-list member-forum__posts">{selected.posts.map((post) => <li key={post.forumPostId}>
            <div className="member-exchange-heading"><strong>{post.authorName}{post.isOpeningPost && ' · Eröffnungsbeitrag'}</strong><time dateTime={post.createdAt}>{portalDateTime(post.createdAt, timeZone)}</time></div>
            <p>{post.body}</p>
          </li>)}</ol>
          {!selected.posts.length && <p>Dieses Thema enthält noch keine Beiträge.</p>}
          {selected.status !== 'Open' ? <p>Dieses Thema ist geschlossen.</p> : answering ? <form className="member-exchange-form" onSubmit={(event) => void addPost(event, selected)}>
            <label className="dt-field"><span className="dt-field__label">Antwort</span><textarea className="dt-input" rows={4} maxLength={4000} value={reply} onChange={(event) => setReply(event.target.value)} autoFocus /></label>
            <div className="profile-actions">
              <button className="dt-btn dt-btn--primary" type="submit" disabled={busy || !reply.trim()}><NavigationIcon name="send" />Antwort senden</button>
              <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setAnswering(false)}><NavigationIcon name="close" />Abbrechen</button>
            </div>
          </form> : <button className="dt-btn dt-btn--primary" type="button" onClick={() => setAnswering(true)}><NavigationIcon name="chat" />Antwort schreiben</button>}
        </> : shown.length ? <ul className="member-exchange-list" aria-label="Themenliste">
          {shown.map((thread) => {
            const activity = lastActivity(thread)
            const replies = thread.posts.filter((post) => !post.isOpeningPost).length
            return <li key={thread.forumThreadId}><button type="button" className="member-exchange-row" onClick={() => openView(forum, thread.forumThreadId)}>
              <NavigationIcon name={thread.status === 'Open' ? 'forum' : 'lock'} />
              <span><strong>{thread.title}</strong><span>{thread.authorName} · {thread.status === 'Open' ? 'Offen' : 'Geschlossen'} · {replies} {replies === 1 ? 'Antwort' : 'Antworten'}</span></span>
              <time dateTime={activity}>Letzte Aktivität: {portalDateTime(activity, timeZone)}</time>
            </button></li>
          })}
        </ul> : <p>In diesem Forum gibt es noch keine Themen.</p>}
    </div>
  </section>
}
