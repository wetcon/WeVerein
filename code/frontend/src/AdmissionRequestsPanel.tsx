import { useEffect, useState } from 'react'

type AdmissionRequest = {
  admissionRequestId: string
  admissionFormId: string | null
  admissionFormName: string | null
  targetGroupId: string | null
  targetGroupName: string | null
  departmentIds?: string[] | null
  departmentNames?: string[] | null
  memberData: Record<string, string | null>
  submittedAt: string
  status: string
  reviewedBy: string | null
  reviewedByName: string | null
  reviewedAt: string | null
  decisionNote: string | null
  memberId: string | null
}

type ContributionGroupOption = {
  contributionGroupId: string
  name: string
  scope: 'Main' | 'Group'
  isActive: boolean
  annualAmount: number | null
}

const fieldLabels: Record<string, string> = {
  firstName: 'Vorname', lastName: 'Nachname', companyName: 'Firma', birthDate: 'Geburtsdatum',
  primaryEmail: 'E-Mail-Adresse', phone: 'Telefon', mobile: 'Mobil', street: 'Straße', city: 'Ort',
  postalCode: 'Postleitzahl', freeText: 'Freitext', iban: 'IBAN', accountHolder: 'Kontoinhaber', bic: 'BIC',
  sepaMandateConsent: 'SEPA-Mandat', contributionConsent: 'Beitrag bestätigt',
}

const hiddenKeys = new Set(['departmentId', 'departmentIds'])

const statusLabels: Record<string, string> = { Open: 'Offen', Approved: 'Angenommen', Rejected: 'Abgelehnt' }

/** Formatiert einen Zeitpunkt in deutscher Datums- und Zeitdarstellung. */
function formatDateTime(value: string | null) {
  return value ? new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value)) : '–'
}

/** Kennzeichnet inaktive oder unvollständige Beitragsgruppen in der Auswahl. */
function contributionOptionLabel(contribution: ContributionGroupOption) {
  const flags = [
    contribution.isActive ? null : 'inaktiv',
    contribution.annualAmount === null ? 'unvollständig' : null,
  ].filter(Boolean)
  return flags.length > 0 ? `${contribution.name} (${flags.join(', ')})` : contribution.name
}

/** Zeigt eingegangene Online-Aufnahmeanträge und ermöglicht die Entscheidung durch die Mitgliederverwaltung. */
export default function AdmissionRequestsPanel({ canWrite, onOpenMember }: {
  canWrite: boolean
  onOpenMember?: (memberId: string) => void
}) {
  const [requests, setRequests] = useState<AdmissionRequest[]>([])
  const [mainContributions, setMainContributions] = useState<ContributionGroupOption[]>([])
  const [selectedMainContributions, setSelectedMainContributions] = useState<Record<string, string>>({})
  const [contributionsLoading, setContributionsLoading] = useState(true)
  const [contributionsError, setContributionsError] = useState('')
  const [status, setStatus] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  /** Lädt die Aufnahmeanträge mit dem gewählten Statusfilter. */
  async function load(nextStatus = status) {
    setLoading(true)
    try {
      const query = nextStatus ? `?status=${encodeURIComponent(nextStatus)}` : ''
      const response = await fetch(`/api/admission-requests${query}`, { cache: 'no-store' })
      if (!response.ok) throw new Error(await readError(response, 'Aufnahmeanträge konnten nicht geladen werden.'))
      setRequests(await response.json() as AdmissionRequest[])
      setError('')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Aufnahmeanträge konnten nicht geladen werden.')
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => { void load('') }, [])

  useEffect(() => {
    let active = true
    fetch('/api/contributions/groups', { cache: 'no-store' })
      .then(async (response) => {
        if (!response.ok) throw new Error('Beitragsgruppen konnten nicht geladen werden.')
        return await response.json() as ContributionGroupOption[]
      })
      .then((groups) => {
        if (!active) return
        setMainContributions(groups.filter((group) => group.scope === 'Main'))
        setContributionsError('')
      })
      .catch(() => {
        if (!active) return
        setMainContributions([])
        setContributionsError('Beitragsgruppen konnten nicht geladen werden.')
      })
      .finally(() => { if (active) setContributionsLoading(false) })
    return () => { active = false }
  }, [])

  /** Entscheidet einen offenen Aufnahmeantrag und lädt die Liste neu. */
  async function decide(request: AdmissionRequest, decision: 'approve' | 'reject') {
    const mainContributionGroupId = selectedMainContributions[request.admissionRequestId] ?? ''
    if (decision === 'approve' && !mainContributionGroupId) {
      setNotice('')
      setError('Bitte wählen Sie den Beitrag für den Hauptverein.')
      return
    }
    setBusy(true); setError(''); setNotice('')
    try {
      const response = await fetch(`/api/admission-requests/${encodeURIComponent(request.admissionRequestId)}/${decision}`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          note: null,
          entryDate: null,
          mainContributionGroupId: decision === 'approve' ? mainContributionGroupId : null,
        }),
      })
      if (!response.ok) throw new Error(await readError(response, 'Der Aufnahmeantrag konnte nicht entschieden werden.'))
      setNotice(decision === 'approve' ? 'Der Aufnahmeantrag wurde angenommen.' : 'Der Aufnahmeantrag wurde abgelehnt.')
      await load()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Aufnahmeantrag konnte nicht entschieden werden.')
    } finally {
      setBusy(false)
    }
  }

  if (loading && requests.length === 0) return <p role="status">Aufnahmeanträge werden geladen.</p>
  return <>
    {notice && <p className="dt-success" role="status">{notice}</p>}
    {error && <p className="dt-error" role="alert">{error}</p>}
    <section className="dt-card" aria-label="Aufnahmeanträge filtern">
      <label className="dt-field"><span className="dt-field__label">Status</span>
        <select className="dt-select" aria-label="Status filtern" value={status} onChange={(event) => { setStatus(event.target.value); void load(event.target.value) }}>
          <option value="">Alle</option><option value="Open">Offen</option><option value="Approved">Angenommen</option><option value="Rejected">Abgelehnt</option>
        </select>
      </label>
    </section>
    <section className="dt-tablecard" aria-label="Aufnahmeanträge">
      <div className="dt-tablecard__head"><span>{requests.length} Anträge</span></div>
      {loading ? <p role="status">Aufnahmeanträge werden geladen.</p> : <div className="dt-table-scroll"><table className="dt-table">
        <thead><tr><th>Eingang</th><th>Antrag</th><th>Daten</th><th>Status</th><th>Aktionen</th></tr></thead>
        <tbody>
          {requests.length === 0 && <tr><td colSpan={5}>Keine Aufnahmeanträge gefunden.</td></tr>}
          {requests.map((request) => {
            const departmentNames = request.departmentNames?.length
              ? request.departmentNames
              : request.targetGroupName ? [request.targetGroupName] : []
            return <tr key={request.admissionRequestId}>
            <td>{formatDateTime(request.submittedAt)}</td>
            <td>{request.admissionFormName ?? 'Aufnahmeantrag'}{departmentNames.length > 0 && <><br /><span className="dt-muted">Abteilungen: {departmentNames.join(', ')}</span></>}</td>
            <td>
              {Object.entries(request.memberData)
                .filter(([key, value]) => value && !hiddenKeys.has(key))
                .map(([key, value]) => <div key={key}>
                  <span className="dt-muted">{fieldLabels[key] ?? key}:</span>{' '}
                  {value === 'true' ? 'Ja' : value === 'false' ? 'Nein' : value}
                </div>)}
            </td>
            <td><span className={`dt-badge ${request.status === 'Approved' ? 'dt-badge--green' : request.status === 'Open' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{statusLabels[request.status] ?? request.status}</span>
              {request.reviewedByName && <div className="dt-muted">{request.reviewedByName} · {formatDateTime(request.reviewedAt)}</div>}
              {request.decisionNote && <div className="dt-muted">{request.decisionNote}</div>}
            </td>
            <td>
              {canWrite && request.status === 'Open' && <div className="admission-decision">
                <label className="dt-field"><span className="dt-field__label">Beitrag Hauptverein</span>
                  <select className="dt-select" value={selectedMainContributions[request.admissionRequestId] ?? ''}
                    disabled={busy}
                    onChange={(event) => setSelectedMainContributions((current) => ({
                      ...current, [request.admissionRequestId]: event.target.value,
                    }))}>
                    <option value="">Bitte wählen</option>
                    {mainContributions.map((contribution) => <option key={contribution.contributionGroupId}
                      value={contribution.contributionGroupId}>{contributionOptionLabel(contribution)}</option>)}
                  </select>
                </label>
                {contributionsError && <span className="dt-error" role="alert">{contributionsError}</span>}
                {!contributionsLoading && !contributionsError && mainContributions.length === 0 &&
                  <span className="dt-muted">Keine Beitragsgruppe für den Hauptverein vorhanden.</span>}
                <div className="member-table-actions">
                  <button className="dt-btn dt-btn--primary" type="button"
                    disabled={busy || !selectedMainContributions[request.admissionRequestId]}
                    onClick={() => void decide(request, 'approve')}>Antrag annehmen</button>
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void decide(request, 'reject')}>Antrag ablehnen</button>
                </div>
              </div>}
              {request.memberId && onOpenMember && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenMember(request.memberId!)}>Mitglied öffnen</button>}
            </td>
          </tr>})}
        </tbody>
      </table></div>}
    </section>
  </>
}

/** Liest eine Fehlerantwort als lesbare Meldung. */
async function readError(response: Response, fallback: string) {
  try {
    const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
    return Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? fallback
  } catch { return fallback }
}
