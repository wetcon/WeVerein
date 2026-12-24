import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'

type EmailLog = {
  emailLogId: string
  recipient: string
  subject: string
  sentAt: string
  status: string
  module: string
  relatedEntityType: string | null
  relatedEntityId: string | null
  body: string | null
  errorMessage: string | null
}

type EmailLogList = { items: EmailLog[]; totalCount: number }

type Props = {
  module: string
  canRead: boolean
  onOpenRelated?: (type: string, id: string, recipient: string) => void
}

/** Formatiert einen ISO-Zeitpunkt in deutscher Datums- und Zeitdarstellung. */
function displayDateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
}

/** Zeigt die schreibgeschützte Email-Logs-Übersicht und Detailansicht eines Moduls. */
export default function EmailLogsPanel({ module, canRead, onOpenRelated }: Props) {
  const [logs, setLogs] = useState<EmailLog[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [recipient, setRecipient] = useState('')
  const [status, setStatus] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [sortDirection, setSortDirection] = useState<'asc' | 'desc'>('desc')
  const [applied, setApplied] = useState({ recipient: '', status: '', from: '', to: '' })
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [detail, setDetail] = useState<EmailLog | null>(null)
  const [detailError, setDetailError] = useState('')

  useEffect(() => {
    if (!canRead) return
    const abort = new AbortController()
    const query = new URLSearchParams({
      module, Page: String(page), PageSize: '25', SortDirection: sortDirection,
    })
    if (applied.recipient.trim()) query.set('Recipient', applied.recipient.trim())
    if (applied.status) query.set('Status', applied.status)
    if (applied.from) query.set('SentAfter', new Date(`${applied.from}T00:00:00`).toISOString())
    if (applied.to) query.set('SentBefore', new Date(`${applied.to}T23:59:59`).toISOString())
    setLoading(true)
    fetch(`/api/email-logs?${query}`, { signal: abort.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error(response.status === 403 ? 'Keine Berechtigung für diese Email Logs.' : `Email Logs konnten nicht geladen werden (${response.status}).`)
        return await response.json() as EmailLogList
      })
      .then((result) => { setLogs(result.items); setTotal(result.totalCount); setError('') })
      .catch((cause: unknown) => { if (!abort.signal.aborted) setError(cause instanceof Error ? cause.message : 'Email Logs konnten nicht geladen werden.') })
      .finally(() => { if (!abort.signal.aborted) setLoading(false) })
    return () => abort.abort()
  }, [module, page, applied, sortDirection, canRead])

  /** Übernimmt die aktuellen Filter und springt auf die erste Seite. */
  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setPage(1)
    setApplied({ recipient, status, from, to })
  }

  /** Lädt die Detailansicht eines Protokolleintrags. */
  async function openDetail(id: string) {
    setDetailError('')
    try {
      const response = await fetch(`/api/email-logs/${encodeURIComponent(id)}`, { cache: 'no-store' })
      if (!response.ok) throw new Error(response.status === 403
        ? 'Keine Berechtigung für diesen Protokolleintrag.'
        : response.status === 404
          ? 'Der Protokolleintrag wurde nicht gefunden.'
          : `Der Protokolleintrag konnte nicht geladen werden (${response.status}).`)
      setDetail(await response.json() as EmailLog)
    } catch (cause) {
      setDetailError(cause instanceof Error ? cause.message : 'Der Protokolleintrag konnte nicht geladen werden.')
    }
  }

  if (!canRead) return <section className="dt-card"><p role="alert">Keine Berechtigung für Email Logs.</p></section>
  const pageCount = Math.max(1, Math.ceil(total / 25))
  return <>
    <section className="dt-card" aria-label="Email Logs filtern">
      <form className="dt-form" onSubmit={applyFilters}>
        <label className="dt-field"><span className="dt-field__label">Empfänger</span><input className="dt-input" aria-label="Empfänger filtern" value={recipient} onChange={(event) => setRecipient(event.target.value)} /></label>
        <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-input" aria-label="Status filtern" value={status} onChange={(event) => setStatus(event.target.value)}>
          <option value="">Alle</option><option value="Queued">In Warteschlange</option><option value="Sent">Gesendet</option><option value="Failed">Fehlgeschlagen</option><option value="Delivered">Zugestellt</option>
        </select></label>
        <label className="dt-field"><span className="dt-field__label">Von</span><input className="dt-input" aria-label="Zeitraum von" type="date" value={from} onChange={(event) => setFrom(event.target.value)} /></label>
        <label className="dt-field"><span className="dt-field__label">Bis</span><input className="dt-input" aria-label="Zeitraum bis" type="date" value={to} onChange={(event) => setTo(event.target.value)} /></label>
        <div className="member-table-actions">
          <button className="dt-btn dt-btn--secondary" type="submit">Filtern</button>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setSortDirection((current) => current === 'desc' ? 'asc' : 'desc')}>
            Sortierung: {sortDirection === 'desc' ? 'neueste zuerst' : 'älteste zuerst'}
          </button>
        </div>
      </form>
    </section>
    {error && <p className="dt-error" role="alert">{error}</p>}
    {detailError && <p className="dt-error" role="alert">{detailError}</p>}
    <section className="dt-tablecard" aria-label="Email Logs">
      <div className="dt-tablecard__head"><span>{total} Versandversuche</span></div>
      {loading ? <p role="status">Email Logs werden geladen.</p> : <div className="dt-table-scroll"><table className="dt-table">
        <thead><tr><th>Empfänger</th><th>Betreff</th><th>Zeitpunkt</th><th>Status</th><th>Aktionen</th></tr></thead>
        <tbody>
          {logs.length === 0 && <tr><td colSpan={5}>Keine Versandprotokolle gefunden.</td></tr>}
          {logs.map((log) => <tr key={log.emailLogId}>
            <td>{log.recipient}</td><td>{log.subject}</td><td>{displayDateTime(log.sentAt)}</td>
            <td><span className={`dt-badge ${log.status === 'Sent' || log.status === 'Delivered' ? 'dt-badge--green' : log.status === 'Failed' ? 'dt-badge--neutral' : 'dt-badge--orange'}`}>{log.status === 'Sent' ? 'Gesendet' : log.status === 'Failed' ? 'Fehlgeschlagen' : log.status === 'Queued' ? 'In Warteschlange' : log.status === 'Delivered' ? 'Zugestellt' : log.status}</span></td>
            <td><button className="dt-btn dt-btn--secondary" type="button" onClick={() => void openDetail(log.emailLogId)}>Details</button></td>
          </tr>)}
        </tbody>
      </table></div>}
      <div className="dt-tablecard__head">
        <button className="dt-btn dt-btn--secondary" type="button" disabled={page <= 1 || loading} onClick={() => setPage((current) => current - 1)}>Zurück</button>
        <span>Seite {page} von {pageCount}</span>
        <button className="dt-btn dt-btn--secondary" type="button" disabled={page * 25 >= total || loading} onClick={() => setPage((current) => current + 1)}>Weiter</button>
      </div>
    </section>
    {detail && <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) setDetail(null) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="email-log-detail-title">
        <header className="dt-modal__head"><h2 id="email-log-detail-title">Protokolleintrag<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" aria-label="Dialog schließen" onClick={() => setDetail(null)}>Schließen</button></header>
        <div className="dt-modal__body">
          <dl className="profile-details">
            <div><dt>Empfänger</dt><dd>{detail.recipient}</dd></div>
            <div><dt>Betreff</dt><dd>{detail.subject}</dd></div>
            <div><dt>Zeitpunkt</dt><dd>{displayDateTime(detail.sentAt)}</dd></div>
            <div><dt>Status</dt><dd>{detail.status}</dd></div>
            {detail.errorMessage && <div><dt>Fehlermeldung</dt><dd>{detail.errorMessage}</dd></div>}
            {detail.relatedEntityType && detail.relatedEntityId && <div><dt>Verknüpftes Objekt</dt><dd>
              {detail.relatedEntityType} · {detail.relatedEntityId}
              {onOpenRelated && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { onOpenRelated(detail.relatedEntityType!, detail.relatedEntityId!, detail.recipient); setDetail(null) }}>Öffnen</button>}
            </dd></div>}
          </dl>
          <details className="email-log-body">
            <summary>Nachrichtentext anzeigen</summary>
            <pre>{detail.body || 'Kein Nachrichtentext gespeichert.'}</pre>
          </details>
        </div>
      </section>
    </div>}
  </>
}
