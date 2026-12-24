import { useEffect, useState } from 'react'
import type { FormEvent, KeyboardEvent as ReactKeyboardEvent } from 'react'

export type OperationsSection = 'audit' | 'login' | 'notifications' | 'recycle' | 'quality'

type Audit = { auditEntryId: string; actorId: string; action: string; entityType: string; entityId: string; occurredAt: string; changeSummary: string }
type Login = { loginEntryId: string; email: string; occurredAt: string; result: string; ipAddress: string | null; device: string | null }
type Notification = { notificationLogId: string; recipientId: string; channel: string; status: string; createdAt: string; relatedEntityType: string | null; relatedEntityId: string | null }
type Recycle = { recycleBinEntryId: string; entityType: string; entityId: string; deletedAt: string; deletedBy: string }
type Finding = { findingId: string; entityType: string; entityId: string; code: string; description: string; isResolved: boolean; currentEmail: string | null; memberName: string | null; entityAvailable: boolean }
type Page<T> = { items: T[]; totalCount: number; page: number; pageSize: number }
type Administrator = { administratorId: string; email: string }
type Group = { groupId: string; name: string }
type Confirmation = { kind: 'restore' | 'delete'; entry: Recycle } | { kind: 'correct'; finding: Finding }

type LoginArea = 'administration' | 'members'

const loginAreas: { id: LoginArea; label: string }[] = [
  { id: 'administration', label: 'Vereinsverwaltung' },
  { id: 'members', label: 'Mitgliederbereich' },
]

type Props = {
  section: OperationsSection
  canWrite: boolean
  canReadMembers: boolean
  canWriteMembers: boolean
  administrators: Administrator[]
  groups: Group[]
  onOpenMember: (id: string) => void
  onOpenGroup: (id: string) => void
  onOpenAdministrator: (id: string) => void
  onDataChanged: () => Promise<void>
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    const body: unknown = await response.json().catch(() => null)
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') message = body.title
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length) message = String(errors[0])
    }
    throw new Error(message)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

function dateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
}

function entityLabel(value: string) {
  return value === 'Member' ? 'Mitglied' : value === 'Group' ? 'Gruppe' : value === 'Administrator' ? 'Administrationskonto' : value
}

function OperationsPage({ section, canWrite, canReadMembers, canWriteMembers, administrators, groups, onOpenMember, onOpenGroup, onOpenAdministrator, onDataChanged }: Props) {
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [entityType, setEntityType] = useState('')
  const [action, setAction] = useState('')
  const [result, setResult] = useState('')
  const [loginArea, setLoginArea] = useState<LoginArea>('administration')
  const [channel, setChannel] = useState('')
  const [status, setStatus] = useState('')
  const [query, setQuery] = useState('')
  const [page, setPage] = useState(1)
  const [version, setVersion] = useState(0)
  const [data, setData] = useState<Page<Audit | Login | Notification> | Recycle[] | Finding[] | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [confirmation, setConfirmation] = useState<Confirmation | null>(null)
  const [newEmail, setNewEmail] = useState('')
  const [saving, setSaving] = useState(false)
  const [validMemberIds, setValidMemberIds] = useState<string[]>([])

  useEffect(() => {
    let active = true
    const endpoint = section === 'audit' ? '/api/audit-entries' : section === 'login' ? `/api/login-entries${loginArea === 'members' ? '/members' : ''}` :
      section === 'notifications' ? '/api/notification-logs' : section === 'recycle' ? '/api/recycle-bin' : '/api/data-quality/findings'
    const suffix = section === 'audit' || section === 'login' || section === 'notifications'
      ? `?${query}${query ? '&' : ''}page=${page}&pageSize=25` : ''
    request<Page<Audit | Login | Notification> | Recycle[] | Finding[]>(endpoint + suffix)
      .then(async (response) => {
        let valid: string[] = []
        if (section === 'notifications' && canReadMembers && !Array.isArray(response)) {
          const ids = [...new Set((response.items as Notification[]).filter((item) => item.relatedEntityType === 'Member' && item.relatedEntityId).map((item) => item.relatedEntityId!))]
          valid = (await Promise.all(ids.map(async (id) => {
            const result = await fetch(`/api/members/${encodeURIComponent(id)}`)
            if (result.status === 404 || result.status === 403) return null
            if (!result.ok) throw new Error('Verknüpfte Mitglieder konnten nicht geprüft werden.')
            return id
          }))).filter((id): id is string => id !== null)
        }
        if (active) { setData(response); setValidMemberIds(valid); setError('') }
      })
      .catch((cause: unknown) => { if (active) { setData(null); setError(cause instanceof Error ? cause.message : 'Daten konnten nicht geladen werden.') } })
    return () => { active = false }
  }, [section, loginArea, query, page, version, canReadMembers])

  useEffect(() => {
    if (!confirmation) return
    function escape(event: KeyboardEvent) { if (event.key === 'Escape' && !saving) setConfirmation(null) }
    window.addEventListener('keydown', escape)
    return () => window.removeEventListener('keydown', escape)
  }, [confirmation, saving])

  /** Wechselt das Anmeldeprotokoll und behält die gesetzten Filter bei. */
  function openLoginArea(area: LoginArea) {
    if (area === loginArea) return
    setLoginArea(area)
    setPage(1)
    setData(null)
    setError('')
  }

  /** Wechselt den Tab per Pfeiltaste und führt den Fokus mit. */
  function moveLoginArea(event: ReactKeyboardEvent<HTMLButtonElement>) {
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return
    event.preventDefault()
    const next = loginArea === 'administration' ? 'members' : 'administration'
    openLoginArea(next)
    document.getElementById(`login-tab-${next}`)?.focus()
  }

  function filter(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const params = new URLSearchParams()
    if (from) params.set('from', new Date(`${from}T00:00:00`).toISOString())
    if (to) params.set('to', new Date(`${to}T23:59:59.999`).toISOString())
    if (section === 'audit') { if (entityType.trim()) params.set('entityType', entityType.trim()); if (action.trim()) params.set('action', action.trim()) }
    if (section === 'login' && result) params.set('result', result)
    if (section === 'notifications') { if (channel) params.set('channel', channel); if (status) params.set('status', status) }
    setPage(1)
    setQuery(params.toString())
    setVersion((value) => value + 1)
  }

  async function confirmAction(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!confirmation) return
    setSaving(true)
    setError('')
    try {
      if (confirmation.kind === 'correct') {
        await request<void>('/api/data-quality/correct-duplicate-email', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ memberId: confirmation.finding.entityId, expectedEmail: confirmation.finding.currentEmail, newEmail, confirmed: true }),
        })
        setNotice('Die E-Mail-Adresse wurde korrigiert.')
      } else {
        const entry = confirmation.entry
        const url = confirmation.kind === 'restore'
          ? `/api/recycle-bin/${encodeURIComponent(entry.entityType)}/${entry.entityId}/restore`
          : `/api/recycle-bin/${entry.recycleBinEntryId}/permanent`
        const restored = await request<{ warnings: string[] } | undefined>(url, confirmation.kind === 'restore' ? { method: 'POST' } : {
          method: 'DELETE', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmed: true }),
        })
        await onDataChanged()
        setNotice(confirmation.kind === 'restore' ? ['Der Datensatz wurde wiederhergestellt.', ...(restored?.warnings ?? [])].join(' ') : 'Der Datensatz wurde endgültig gelöscht.')
      }
      setConfirmation(null)
      setVersion((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Änderung konnte nicht ausgeführt werden.')
    } finally { setSaving(false) }
  }

  function actor(id: string) { return administrators.find((item) => item.administratorId === id)?.email ?? id }
  const paged = data && !Array.isArray(data) ? data : null
  return <>
    {notice && <p className="dt-success" role="status">{notice}</p>}
    {error && !confirmation && <p className="dt-error" role="alert">{error}</p>}
    {section === 'login' && <div className="profile-tabs login-tabs" role="tablist" aria-label="Anmeldeprotokolle">
      {loginAreas.map((area) => <button key={area.id} id={`login-tab-${area.id}`} className="profile-tab" type="button" role="tab"
        aria-selected={loginArea === area.id} aria-controls="login-panel" tabIndex={loginArea === area.id ? 0 : -1}
        onClick={() => openLoginArea(area.id)} onKeyDown={moveLoginArea}>{area.label}</button>)}
    </div>}
    {(section === 'audit' || section === 'login' || section === 'notifications') && <form className="dt-card dt-form admin-form" onSubmit={filter}>
      <label className="dt-field"><span className="dt-field__label">Von</span><input className="dt-input" type="date" value={from} onChange={(event) => setFrom(event.target.value)} /></label>
      <label className="dt-field"><span className="dt-field__label">Bis</span><input className="dt-input" type="date" value={to} onChange={(event) => setTo(event.target.value)} /></label>
      {section === 'audit' && <>
        <label className="dt-field"><span className="dt-field__label">Objektart</span><input className="dt-input" value={entityType} onChange={(event) => setEntityType(event.target.value)} /></label>
        <label className="dt-field"><span className="dt-field__label">Aktion</span><input className="dt-input" value={action} onChange={(event) => setAction(event.target.value)} /></label>
      </>}
      {section === 'login' && <label className="dt-field"><span className="dt-field__label">Ergebnis</span><select className="dt-input" value={result} onChange={(event) => setResult(event.target.value)}><option value="">Alle</option><option value="Succeeded">Erfolgreich</option><option value="Failed">Fehlgeschlagen</option></select></label>}
      {section === 'notifications' && <>
        <label className="dt-field"><span className="dt-field__label">Kanal</span><select className="dt-input" value={channel} onChange={(event) => setChannel(event.target.value)}><option value="">Alle</option><option value="Email">E-Mail</option><option value="Push">Push</option><option value="InApp">In-App</option></select></label>
        <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-input" value={status} onChange={(event) => setStatus(event.target.value)}><option value="">Alle</option><option value="Queued">Wartend</option><option value="Sent">Gesendet</option><option value="Delivered">Zugestellt</option><option value="Failed">Fehlgeschlagen</option></select></label>
      </>}
      <div className="admin-form-actions"><button className="dt-btn dt-btn--secondary" type="submit">Filter anwenden</button></div>
    </form>}
    <div {...(section === 'login' && { id: 'login-panel', role: 'tabpanel', 'aria-labelledby': `login-tab-${loginArea}` })}>
    {!data && !error && <p role="status">Daten werden geladen.</p>}
    {data && <div className="dt-tablecard"><div className="dt-tablecard__head">{Array.isArray(data) ? `${data.length} Einträge` : `${data.totalCount} Einträge`}</div><div className="dt-table-scroll"><table className="dt-table">
      {section === 'audit' && paged && <><thead><tr><th>Zeitpunkt</th><th>Akteur</th><th>Aktion</th><th>Objektart</th><th>Objekt</th><th>Änderung</th></tr></thead><tbody>{(paged.items as Audit[]).map((item) => <tr key={item.auditEntryId}><td>{dateTime(item.occurredAt)}</td><td>{actor(item.actorId)}</td><td>{item.action}</td><td>{item.entityType}</td><td>{item.entityId}</td><td>{item.changeSummary}</td></tr>)}</tbody></>}
      {section === 'login' && paged && <><thead><tr><th>Zeitpunkt</th><th>Konto</th><th>Ergebnis</th><th>IP-Adresse</th><th>Gerät</th></tr></thead><tbody>{(paged.items as Login[]).map((item) => <tr key={item.loginEntryId}><td>{dateTime(item.occurredAt)}</td><td>{item.email}</td><td>{item.result === 'Succeeded' ? 'Erfolgreich' : 'Fehlgeschlagen'}</td><td>{item.ipAddress || 'Nicht verfügbar'}</td><td>{item.device || 'Nicht verfügbar'}</td></tr>)}</tbody></>}
      {section === 'notifications' && paged && <><thead><tr><th>Zeitpunkt</th><th>Empfänger</th><th>Kanal</th><th>Status</th><th>Vorgang</th></tr></thead><tbody>{(paged.items as Notification[]).map((item) => <tr key={item.notificationLogId}><td>{dateTime(item.createdAt)}</td><td>{actor(item.recipientId)}</td><td>{item.channel}</td><td>{item.status === 'Failed' ? 'Fehlgeschlagen' : item.status}</td><td>{item.relatedEntityType === 'Member' && item.relatedEntityId && validMemberIds.includes(item.relatedEntityId) ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenMember(item.relatedEntityId!)}>Mitglied öffnen</button> : item.relatedEntityType === 'Group' && item.relatedEntityId && groups.some((group) => group.groupId === item.relatedEntityId) ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenGroup(item.relatedEntityId!)}>Gruppe öffnen</button> : item.relatedEntityType === 'Administrator' && item.relatedEntityId && administrators.some((account) => account.administratorId === item.relatedEntityId) ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenAdministrator(item.relatedEntityId!)}>Konto öffnen</button> : 'Nicht verfügbar'}</td></tr>)}</tbody></>}
      {section === 'recycle' && Array.isArray(data) && <><thead><tr><th>Datensatzart</th><th>Datensatz</th><th>Gelöscht am</th><th>Gelöscht von</th><th>Aktionen</th></tr></thead><tbody>{(data as Recycle[]).map((item) => <tr key={item.recycleBinEntryId}><td>{entityLabel(item.entityType)}</td><td>{item.entityId}</td><td>{dateTime(item.deletedAt)}</td><td>{actor(item.deletedBy)}</td><td>{canWrite && (item.entityType !== 'Member' || canWriteMembers) && <div className="admin-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setConfirmation({ kind: 'restore', entry: item })}>Wiederherstellen</button><button className="dt-btn dt-btn--danger" type="button" onClick={() => setConfirmation({ kind: 'delete', entry: item })}>Endgültig löschen</button></div>}</td></tr>)}</tbody></>}
      {section === 'quality' && Array.isArray(data) && <><thead><tr><th>Datensatzart</th><th>Datensatz</th><th>Feststellung</th><th>Status</th><th>Aktionen</th></tr></thead><tbody>{(data as Finding[]).map((item) => <tr key={item.findingId}><td>{entityLabel(item.entityType)}</td><td>{canReadMembers && item.entityAvailable ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenMember(item.entityId)}>{item.memberName || item.entityId}</button> : item.memberName || item.entityId}</td><td>{item.code === 'DuplicateEmail' ? item.isResolved ? 'E-Mail-Dublette behoben' : `Doppelte E-Mail-Adresse: ${item.currentEmail ?? 'nicht mehr vorhanden'}` : item.description}</td><td>{item.isResolved ? 'Gelöst' : 'Offen'}</td><td>{item.code === 'DuplicateEmail' && !item.isResolved && item.currentEmail && canWrite && canWriteMembers && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setNewEmail(''); setConfirmation({ kind: 'correct', finding: item }) }}>E-Mail korrigieren</button>}</td></tr>)}</tbody></>}
    </table></div>{paged && <div className="member-pagination"><button className="dt-btn dt-btn--secondary" type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Vorherige Seite</button><span>Seite {page}</span><button className="dt-btn dt-btn--secondary" type="button" disabled={page * paged.pageSize >= paged.totalCount} onClick={() => setPage(page + 1)}>Nächste Seite</button></div>}</div>}
    </div>
    {confirmation && <div className="dt-backdrop" onClick={() => { if (!saving) setConfirmation(null) }}><div className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="operation-title" onClick={(event) => event.stopPropagation()}>
      <form onSubmit={confirmAction}><div className="dt-modal__head"><h2 id="operation-title">{confirmation.kind === 'restore' ? 'Wiederherstellen' : confirmation.kind === 'delete' ? 'Endgültig löschen' : 'E-Mail korrigieren'}</h2></div>
        <div className="dt-modal__body">{confirmation.kind === 'correct' ? <><p>Mitglied: {confirmation.finding.memberName || confirmation.finding.entityId}<br />Bisherige E-Mail: {confirmation.finding.currentEmail}</p><label className="dt-field"><span className="dt-field__label">Neue E-Mail-Adresse</span><input className="dt-input" type="email" required maxLength={320} value={newEmail} onChange={(event) => setNewEmail(event.target.value)} /></label><p>Beide Mitgliedsdatensätze bleiben erhalten.</p></> : <p>{confirmation.entry.entityType}: {confirmation.entry.entityId}{confirmation.kind === 'delete' && ' wird mit seinen Zuordnungen unwiderruflich gelöscht.'}</p>}{error && <p className="dt-error" role="alert">{error}</p>}</div>
        <div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setConfirmation(null)}>Abbrechen</button><button className={`dt-btn ${confirmation.kind === 'delete' ? 'dt-btn--danger' : 'dt-btn--primary'}`} type="submit" disabled={saving}>{confirmation.kind === 'restore' ? 'Wiederherstellung bestätigen' : confirmation.kind === 'delete' ? 'Löschung bestätigen' : 'Korrektur bestätigen'}</button></div>
      </form></div></div>}
  </>
}

export default OperationsPage
