import { useEffect, useRef, useState } from 'react'

type InvitationFilter = {
  visibleColumns: string[]
  status: string[]
  memberType: string[]
  accessStatus?: string
  groupId?: string
  honorIds?: string[]
  hasNoBankAccount?: boolean
  search: string
}

export type MemberInvitationSelection = {
  filter: InvitationFilter
  selectAll: boolean
  memberIds: string[] | null
  excludedMemberIds: string[] | null
}

type PreviewRecipient = { memberId: string; name: string; email: string }
type PreviewSkipped = { memberId: string; name: string; email: string | null; reason: string }
type Preview = {
  eligibleCount: number
  skippedCount: number
  recipients: PreviewRecipient[]
  skipped: PreviewSkipped[]
}

type BatchCounts = {
  totalCount: number
  pendingCount: number
  sentCount: number
  failedCount: number
  skippedCount: number
}

type Batch = {
  memberInvitationBatchId: string
  status: 'Queued' | 'Running' | 'Completed' | 'PartiallyFailed' | 'Failed'
  createdBy: string
  createdAt: string
  startedAt: string | null
  completedAt: string | null
  retryOfMemberInvitationBatchId: string | null
  counts: BatchCounts
}

type BatchItem = {
  memberId: string
  name: string
  email: string | null
  status: 'Pending' | 'Sent' | 'Failed' | 'Skipped'
  reason: string | null
  errorMessage: string | null
  processedAt: string | null
}

type BatchDetail = { batch: Batch; items: BatchItem[] }

const reasonLabels: Record<string, string> = {
  MemberDeleted: 'Mitglied gelöscht',
  MemberInactive: 'Mitglied ist nicht aktiv',
  InvalidEmail: 'E-Mail-Adresse fehlt oder ist ungültig',
  DuplicateEmail: 'E-Mail-Adresse kommt mehrfach in der Auswahl vor',
  EmailConflict: 'E-Mail-Adresse ist bereits einem anderen Zugang zugeordnet',
  Blocked: 'Zugang ist gesperrt',
  AlreadyActive: 'Zugang ist bereits aktiv',
}

const batchStatusLabels: Record<Batch['status'], string> = {
  Queued: 'In Warteschlange',
  Running: 'Wird verarbeitet',
  Completed: 'Abgeschlossen',
  PartiallyFailed: 'Teilweise fehlgeschlagen',
  Failed: 'Fehlgeschlagen',
}

const itemStatusLabels: Record<BatchItem['status'], string> = {
  Pending: 'Wartet',
  Sent: 'Gesendet',
  Failed: 'Fehlgeschlagen',
  Skipped: 'Übersprungen',
}

/** Liest eine verständliche Fehlermeldung aus einer JSON-Fehlerantwort. */
async function readError(response: Response) {
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length > 0) return String(errors[0])
    }
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') return body.title
  } catch {
    return `Die Anfrage ist fehlgeschlagen (${response.status}).`
  }
  return `Die Anfrage ist fehlgeschlagen (${response.status}).`
}

/** Formatiert einen ISO-Zeitpunkt kurz in deutscher Darstellung. */
function formatTimestamp(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
}

/** Beschreibt einen Lauf mit Status und Ergebniszählern in einer Zeile. */
function batchSummary(batch: Batch) {
  const counts = batch.counts
  return `${counts.totalCount} Mitglieder · ${counts.sentCount} gesendet · ${counts.failedCount} fehlgeschlagen · ${counts.skippedCount} übersprungen`
}

type PanelProps = {
  selection: MemberInvitationSelection | null
  batchId: string | null
  onClose: () => void
  onChanged?: () => void
}

/** Zeigt Vorschau, Bestätigung, Fortschritt und Ergebnis einer Massen-Einladung im Dialoginhalt. */
export function MemberInvitationDialogPanel({ selection, batchId, onClose, onChanged }: PanelProps) {
  const [preview, setPreview] = useState<Preview | null>(null)
  const [activeBatchId, setActiveBatchId] = useState<string | null>(batchId)
  const [detail, setDetail] = useState<BatchDetail | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [loading, setLoading] = useState(true)
  const [retryConfirm, setRetryConfirm] = useState(false)
  const notifiedBatch = useRef<string | null>(null)
  const onChangedRef = useRef(onChanged)

  useEffect(() => {
    onChangedRef.current = onChanged
  }, [onChanged])

  useEffect(() => {
    setActiveBatchId(batchId)
  }, [batchId])

  useEffect(() => {
    if (activeBatchId || !selection) return
    const controller = new AbortController()
    setLoading(true)
    setError('')
    fetch('/api/member-access/invitations/preview', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(selection),
      signal: controller.signal,
    }).then(async (response) => {
      if (!response.ok) throw new Error(await readError(response))
      return await response.json() as Preview
    }).then(setPreview)
      .catch((cause: unknown) => {
        if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Die Vorschau konnte nicht geladen werden.')
      })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [activeBatchId, selection])

  useEffect(() => {
    if (!activeBatchId) return
    let active = true
    let timeout: ReturnType<typeof setTimeout> | null = null
    let controller: AbortController | null = null
    setLoading(true)
    setError('')

    /** Lädt den aktuellen Stand eines Laufs und plant bei laufendem Status die nächste Abfrage. */
    async function loadDetail() {
      controller = new AbortController()
      try {
        const response = await fetch(`/api/member-access/invitation-batches/${encodeURIComponent(activeBatchId!)}`, {
          cache: 'no-store', signal: controller.signal,
        })
        if (!response.ok) throw new Error(await readError(response))
        const next = await response.json() as BatchDetail
        if (!active) return
        setDetail(next)
        setLoading(false)
        if (next.batch.status === 'Queued' || next.batch.status === 'Running') {
          timeout = setTimeout(() => void loadDetail(), 1500)
        } else if (notifiedBatch.current !== next.batch.memberInvitationBatchId) {
          notifiedBatch.current = next.batch.memberInvitationBatchId
          onChangedRef.current?.()
        }
      } catch (cause) {
        if (!active || controller.signal.aborted) return
        setLoading(false)
        setError(cause instanceof Error ? cause.message : 'Der Einladungslauf konnte nicht geladen werden.')
      }
    }

    void loadDetail()
    return () => {
      active = false
      if (timeout) clearTimeout(timeout)
      controller?.abort()
    }
  }, [activeBatchId])

  /** Startet nach Bestätigung den Massenversand für die angezeigte Vorschau. */
  async function startBatch() {
    if (!selection) return
    setBusy(true)
    setError('')
    try {
      const response = await fetch('/api/member-access/invitation-batches', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ ...selection, confirmed: true }),
      })
      if (!response.ok) throw new Error(await readError(response))
      const batch = await response.json() as Batch
      notifiedBatch.current = null
      setActiveBatchId(batch.memberInvitationBatchId)
      setPreview(null)
      onChangedRef.current?.()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Einladungslauf konnte nicht gestartet werden.')
    } finally {
      setBusy(false)
    }
  }

  /** Startet nach ausdrücklicher Bestätigung einen neuen Lauf nur für fehlgeschlagene Empfänger. */
  async function retryFailed() {
    if (!detail) return
    setBusy(true)
    setError('')
    try {
      const response = await fetch(`/api/member-access/invitation-batches/${encodeURIComponent(detail.batch.memberInvitationBatchId)}/retry-failed`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ confirmed: true }),
      })
      if (!response.ok) throw new Error(await readError(response))
      const batch = await response.json() as Batch
      notifiedBatch.current = null
      setRetryConfirm(false)
      setDetail(null)
      setActiveBatchId(batch.memberInvitationBatchId)
      onChangedRef.current?.()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der erneute Versand konnte nicht gestartet werden.')
    } finally {
      setBusy(false)
    }
  }

  if (activeBatchId) {
    const batch = detail?.batch
    const running = batch?.status === 'Queued' || batch?.status === 'Running'
    return <>
      <div className="dt-modal__body">
        {loading && !detail && <p role="status">Einladungslauf wird geladen.</p>}
        {error && <p className="dt-error" role="alert">{error}</p>}
        {batch && <>
          <p><strong>{batchStatusLabels[batch.status]}</strong> · {batchSummary(batch)}</p>
          <p className="dt-muted">Gestartet am {formatTimestamp(batch.createdAt)}{batch.completedAt ? ` · Abgeschlossen am ${formatTimestamp(batch.completedAt)}` : ''}</p>
          {running && <p role="status">Der Versand läuft im Hintergrund. Sie können den Dialog schließen und den Fortschritt später unter „Einladungsläufe anzeigen“ abrufen.</p>}
          {!running && detail && <>
            <h3>Ergebnis je Mitglied</h3>
            <ul className="member-invitation-list">
              {detail.items.map((item) => <li key={item.memberId}>
                <span>
                  <strong>{item.name}</strong>
                  {item.email ? ` · ${item.email}` : ''}
                  {' · '}{itemStatusLabels[item.status]}
                  {item.status === 'Skipped' && item.reason ? ` · ${reasonLabels[item.reason] ?? item.reason}` : ''}
                  {item.status === 'Failed' && item.errorMessage ? ` · ${item.errorMessage}` : ''}
                </span>
              </li>)}
            </ul>
            {batch.counts.failedCount > 0 && (retryConfirm ? <div className="member-invitation-confirm">
              <p>Es werden nur die {batch.counts.failedCount} fehlgeschlagenen Empfänger erneut eingeladen. Bereits erfolgreich eingeladene und übersprungene Mitglieder bleiben unberücksichtigt.</p>
              <div className="dt-modal__foot">
                <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setRetryConfirm(false)}>Abbrechen</button>
                <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void retryFailed()}>Erneut senden ({batch.counts.failedCount})</button>
              </div>
            </div> : <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setRetryConfirm(true)}>Fehlgeschlagene erneut einladen</button>)}
          </>}
        </>}
        <div className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" onClick={onClose}>Schließen</button>
        </div>
      </div>
    </>
  }

  return <div className="dt-modal__body">
    {loading && <p role="status">Vorschau wird geladen.</p>}
    {error && <p className="dt-error" role="alert">{error}</p>}
    {preview && <>
      <p><strong>{preview.eligibleCount} Empfänger</strong> · {preview.skippedCount} übersprungen</p>
      {preview.recipients.length > 0 && <>
        <h3>Empfänger</h3>
        <ul className="member-invitation-list">
          {preview.recipients.map((item) => <li key={item.memberId}>
            <span><strong>{item.name}</strong> · {item.email}</span>
          </li>)}
        </ul>
      </>}
      {preview.skipped.length > 0 && <>
        <h3>Übersprungene Mitglieder</h3>
        <ul className="member-invitation-list">
          {preview.skipped.map((item) => <li key={item.memberId}>
            <span><strong>{item.name}</strong>{item.email ? ` · ${item.email}` : ''} · {reasonLabels[item.reason] ?? item.reason}</span>
          </li>)}
        </ul>
      </>}
      <p className="member-invitation-warning">Bereits eingeladene Mitglieder erhalten einen neuen Link. Ihr bisheriger Link wird dadurch ungültig.</p>
    </>}
    <div className="dt-modal__foot">
      <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={onClose}>Abbrechen</button>
      <button className="dt-btn dt-btn--primary" type="button" disabled={busy || loading || !preview || preview.eligibleCount === 0}
        onClick={() => void startBatch()}>Einladungen senden ({preview?.eligibleCount ?? 0})</button>
    </div>
  </div>
}

/** Zeigt abrufbare Einladungsläufe mit Status und Link zur Ergebnisansicht an. */
export function MemberInvitationRuns({ onOpenBatch }: { onOpenBatch: (batchId: string) => void }) {
  const [open, setOpen] = useState(false)
  const [batches, setBatches] = useState<Batch[]>([])
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  useEffect(() => {
    if (!open) return
    let active = true
    let timeout: ReturnType<typeof setTimeout> | null = null
    let controller: AbortController | null = null

    /** Lädt die Läufe und fragt bei laufenden Läufen regelmäßig nach. */
    async function load() {
      controller = new AbortController()
      setLoading(true)
      try {
        const response = await fetch('/api/member-access/invitation-batches', { cache: 'no-store', signal: controller.signal })
        if (!response.ok) throw new Error(await readError(response))
        const next = await response.json() as Batch[]
        if (!active) return
        setBatches(next)
        setError('')
        if (next.some((item) => item.status === 'Queued' || item.status === 'Running')) {
          timeout = setTimeout(() => void load(), 2000)
        }
      } catch (cause) {
        if (!active || controller.signal.aborted) return
        setError(cause instanceof Error ? cause.message : 'Einladungsläufe konnten nicht geladen werden.')
      } finally {
        if (active) setLoading(false)
      }
    }

    void load()
    return () => {
      active = false
      if (timeout) clearTimeout(timeout)
      controller?.abort()
    }
  }, [open])

  return <details className="member-access-overview" onToggle={(event) => { if (event.target === event.currentTarget) setOpen(event.currentTarget.open) }}>
    <summary>Einladungsläufe anzeigen</summary>
    <div className="member-access-overview__body">
      {loading && batches.length === 0 && <p className="dt-muted" role="status">Einladungsläufe werden geladen.</p>}
      {error && <p className="dt-error" role="alert">{error}</p>}
      {!loading && batches.length === 0 && !error && <p className="dt-muted">Noch keine Einladungsläufe vorhanden.</p>}
      {batches.length > 0 && <ul className="member-access-overview__list">
        {batches.map((batch) => <li key={batch.memberInvitationBatchId}>
          <span>
            {formatTimestamp(batch.createdAt)} · {batchStatusLabels[batch.status]} · {batchSummary(batch)}
            {batch.retryOfMemberInvitationBatchId ? ' · Erneuter Versand' : ''}
          </span>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenBatch(batch.memberInvitationBatchId)}>Ergebnis anzeigen</button>
        </li>)}
      </ul>}
    </div>
  </details>
}
