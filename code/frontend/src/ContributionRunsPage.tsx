import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type AgeTier = { ageFrom: number; ageTo: number | null; annualAmount: number }
type Claim = {
  contributionClaimId: string
  memberId: string
  memberName: string
  contributionGroupId: string
  contributionGroupName: string
  contributionYear: number
  payerMemberId: string | null
  externalPayerId: string | null
  payerName: string
  amount: number
  currency: string
  status: string
  requiresApproval: boolean
  ageTier: AgeTier | null
  includedInRun: boolean
  skipReason: string | null
  failureReason: string | null
  hint: string | null
}
type TransactionClaim = { contributionClaimId: string; memberName: string; contributionGroupName: string; amount: number; currency: string }
type Transaction = {
  payerMemberId: string | null
  externalPayerId: string | null
  payerName: string
  mandateReference: string
  maskedIban: string
  amount: number
  currency: string
  claims: TransactionClaim[]
}
type PreNotification = {
  contributionRunPreNotificationId: string
  payerMemberId: string | null
  externalPayerId: string | null
  payerName: string
  recipientEmail: string | null
  status: string
  occurredAt: string
  errorReason: string | null
}
type PaymentFile = { paymentFileId: string; paymentType: string; contributionRunId: string | null; transactionCount: number; totalAmount: number; createdAt: string; status: string }
type RunGroup = { groupId: string; name: string; isMainGroup: boolean; isActive: boolean }
type Run = {
  contributionRunId: string
  groupId: string | null
  groupName: string
  isMainGroup: boolean
  contributionYear: number
  groupingMode: string
  status: string
  plannedCollectionDate: string | null
  preNotificationLeadDays: number
  createdAt: string
  totalAmount: number
  includedClaimCount: number
  skippedClaimCount: number
  hintClaimCount: number
  claims: Claim[]
  transactions: Transaction[]
  preNotifications: PreNotification[]
  exportBlockers: string[]
  paymentFile: PaymentFile | null
}
type RunSummary = {
  contributionRunId: string
  groupId: string | null
  groupName: string
  isMainGroup: boolean
  contributionYear: number
  groupingMode: string
  status: string
  plannedCollectionDate: string | null
  preNotificationLeadDays: number
  createdAt: string
  totalAmount: number
  includedClaimCount: number
  skippedClaimCount: number
  hintClaimCount: number
  hasPaymentFile: boolean
}
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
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
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
}
type Dialog = 'export' | 'collection' | 'return' | 'deleteRun' | null
type DeleteRunTarget = { contributionRunId: string; contributionYear: number; groupName: string }
type ClaimColumnFilter = {
  member: string
  contributionGroup: string
  amount: string
  ageTier: string
  payer: string
  status: string
  note: string
}

const emptyClaimFilter: ClaimColumnFilter = {
  member: '',
  contributionGroup: '',
  amount: '',
  ageTier: '',
  payer: '',
  status: '',
  note: '',
}

const groupingLabels: Record<string, string> = {
  PerPayer: 'Je zahlendem Mitglied zusammengefasst',
  PerClaim: 'Je Mitglied und Beitragsgruppe einzeln',
}
const statusLabels: Record<string, string> = {
  Draft: 'Vorbereitet',
  Exported: 'Datei erstellt',
  Collected: 'Einzug bestätigt',
  Open: 'Offen',
  Included: 'In Datei aufgenommen',
  Paid: 'Bezahlt',
  Failed: 'Fehlgeschlagen',
}
const preNotificationLabels: Record<string, string> = { Sent: 'Gesendet', Failed: 'Fehlgeschlagen' }

/** Liest eine verständliche Fehlermeldung aus einer API-Antwort. */
async function errorMessage(response: Response) {
  const fallback = `Die Anfrage ist fehlgeschlagen (${response.status}).`
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length) return String(errors[0])
    }
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') return body.title
  } catch {
    return fallback
  }
  return fallback
}

/** Sendet eine JSON-Anfrage und liefert die Antwort oder eine verständliche Fehlermeldung. */
async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, {
    credentials: 'same-origin',
    ...init,
    headers: { ...(init?.body ? { 'Content-Type': 'application/json' } : {}), ...(init?.headers ?? {}) },
  })
  if (!response.ok) throw new Error(await errorMessage(response))
  return response.status === 204 ? undefined as T : await response.json() as T
}

/** Formatiert Beträge im Gebietsschema der Organisation. */
function money(value: number, currency = 'EUR') {
  return new Intl.NumberFormat('de-DE', { style: 'currency', currency }).format(value)
}

/** Formatiert ein optionales ISO-Datum in deutscher Schreibweise. */
function displayDate(value: string | null) {
  if (!value) return '–'
  return new Intl.DateTimeFormat('de-DE').format(new Date(`${value}T00:00:00`))
}

/** Formatiert einen Zeitpunkt in deutscher Schreibweise. */
function displayDateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
}

/** Normalisiert Filter- und Suchtexte für die Spaltenfilter. */
function normalizeFilterText(value: string) {
  return value.trim().toLocaleLowerCase('de-DE')
}

/** Liefert die angezeigte Statusbezeichnung einer Beitragsforderung im aktuellen Lauf. */
function claimStatusLabel(claim: Claim, run: Run) {
  if (run.status === 'Draft' && claim.includedInRun) return 'Enthalten'
  if (claim.hint) return 'Hinweis'
  return statusLabels[claim.status] ?? claim.status
}

/** Formatiert eine Altersstufe für die Vorschau. */
function ageTierLabel(tier: AgeTier | null) {
  if (!tier) return '–'
  const range = tier.ageTo === null ? `ab ${tier.ageFrom} Jahren` : `${tier.ageFrom}–${tier.ageTo} Jahre`
  return `${range} (${money(tier.annualAmount)})`
}

/** Stellt Lastschriften mit Zahler, Mandat, Bankverbindung und enthaltenen Forderungen tabellarisch dar. */
function TransactionTable({ transactions }: { transactions: Transaction[] }) {
  return (
    <div className="dt-table-scroll">
      <table className="dt-table">
        <thead><tr><th>Zahler</th><th>Mandat</th><th>Bankverbindung</th><th>Betrag</th><th>Enthaltene Forderungen</th></tr></thead>
        <tbody>
          {transactions.map((transaction, index) => (
            <tr key={`${transaction.payerMemberId ?? transaction.externalPayerId ?? index}`}>
              <td>{transaction.payerName}</td>
              <td>{transaction.mandateReference || '–'}</td>
              <td>{transaction.maskedIban}</td>
              <td>{money(transaction.amount, transaction.currency)}</td>
              <td>
                <ul>
                  {transaction.claims.map((claim) => (
                    <li key={claim.contributionClaimId}>{claim.memberName} – {claim.contributionGroupName}: {money(claim.amount, claim.currency)}</li>
                  ))}
                </ul>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** Stellt die Beitragsläufe für SEPA-Lastschriften mit Vorschau, Vorabinformation und Dateidownload dar. */
function ContributionRunsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canWrite, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings, onNavigateContributions, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [runs, setRuns] = useState<RunSummary[]>([])
  const [groups, setGroups] = useState<RunGroup[]>([])
  const [run, setRun] = useState<Run | null>(null)
  const [loading, setLoading] = useState(true)
  const [working, setWorking] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [selectedGroupId, setSelectedGroupId] = useState('')
  const [year, setYear] = useState(() => String(new Date().getFullYear()))
  const [groupingMode, setGroupingMode] = useState('PerPayer')
  const [plannedDate, setPlannedDate] = useState('')
  const [leadDays, setLeadDays] = useState('14')
  const [editGroupId, setEditGroupId] = useState('')
  const [editGroupingMode, setEditGroupingMode] = useState('PerPayer')
  const [editPlannedDate, setEditPlannedDate] = useState('')
  const [editLeadDays, setEditLeadDays] = useState('14')
  const [dialog, setDialog] = useState<Dialog>(null)
  const [confirmed, setConfirmed] = useState(false)
  const [sendPreNotificationsOnExport, setSendPreNotificationsOnExport] = useState(false)
  const [returnClaim, setReturnClaim] = useState<Claim | null>(null)
  const [returnReason, setReturnReason] = useState('')
  const [deleteTarget, setDeleteTarget] = useState<DeleteRunTarget | null>(null)
  const [claimFilter, setClaimFilter] = useState<ClaimColumnFilter>(emptyClaimFilter)

  /** Lädt die Übersicht der Beitragsläufe. */
  async function loadRuns() {
    try {
      setRuns(await requestJson<RunSummary[]>('/api/contribution-runs'))
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Beitragsläufe konnten nicht geladen werden.')
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => {
    let active = true
    Promise.all([
      requestJson<RunSummary[]>('/api/contribution-runs'),
      requestJson<RunGroup[]>('/api/contribution-runs/groups'),
    ])
      .then(([nextRuns, nextGroups]) => {
        if (!active) return
        setRuns(nextRuns)
        setGroups(nextGroups)
        setSelectedGroupId((current) => current || nextGroups[0]?.groupId || '')
      })
      .catch((cause: unknown) => {
        if (active) setError(cause instanceof Error ? cause.message : 'Beitragsläufe konnten nicht geladen werden.')
      })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [])

  /** Übernimmt die bearbeitbaren Einstellungen eines geöffneten Laufs in das Formular. */
  function syncEditFields(next: Run) {
    setEditGroupId(next.groupId ?? '')
    setEditGroupingMode(next.groupingMode)
    setEditPlannedDate(next.plannedCollectionDate ?? '')
    setEditLeadDays(String(next.preNotificationLeadDays))
  }

  /** Öffnet einen Beitragslauf und lädt seine Vorschau. */
  async function openRun(runId: string) {
    setError('')
    setNotice('')
    setWorking(true)
    try {
      const result = await requestJson<Run>(`/api/contribution-runs/${encodeURIComponent(runId)}`)
      setRun(result)
      syncEditFields(result)
      setClaimFilter(emptyClaimFilter)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Beitragslauf konnte nicht geladen werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Legt einen neuen Beitragslauf an und zeigt die Vorschau. */
  async function prepareRun(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selectedGroupId) {
      setError('Bitte wählen Sie eine Abteilung oder den Hauptverein aus.')
      return
    }
    setError('')
    setNotice('')
    setWorking(true)
    try {
      const result = await requestJson<Run>('/api/contribution-runs', {
        method: 'POST',
        body: JSON.stringify({
          groupId: selectedGroupId,
          contributionYear: Number(year),
          groupingMode,
          plannedCollectionDate: plannedDate || null,
          preNotificationLeadDays: Number(leadDays),
        }),
      })
      setRun(result)
      syncEditFields(result)
      setClaimFilter(emptyClaimFilter)
      setNotice('Der Beitragslauf wurde vorbereitet.')
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Beitragslauf konnte nicht vorbereitet werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Speichert geänderte Einstellungen eines vorbereiteten Laufs. */
  async function saveRunSettings(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!run) return
    setError('')
    setNotice('')
    setWorking(true)
    try {
      const result = await requestJson<Run>(`/api/contribution-runs/${encodeURIComponent(run.contributionRunId)}`, {
        method: 'PATCH',
        body: JSON.stringify({
          groupId: editGroupId || null,
          groupingMode: editGroupingMode,
          plannedCollectionDate: editPlannedDate || null,
          preNotificationLeadDays: Number(editLeadDays),
        }),
      })
      setRun(result)
      syncEditFields(result)
      setNotice('Die Einstellungen des Beitragslaufs wurden gespeichert.')
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Einstellungen konnten nicht gespeichert werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Versendet die Vorabinformation an alle Zahlenden und zeigt das Protokoll an. */
  async function sendPreNotifications() {
    if (!run) return
    setError('')
    setNotice('')
    setWorking(true)
    try {
      const result = await requestJson<Run>(
        `/api/contribution-runs/${encodeURIComponent(run.contributionRunId)}/pre-notifications`,
        { method: 'POST' },
      )
      setRun(result)
      setNotice('Die Vorabinformationen wurden an Mitglieder mit E-Mail-Adresse versendet und protokolliert.')
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Vorabinformationen konnten nicht versendet werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Öffnet die Bestätigung für die Lastschriftdatei oder den manuellen Einzug. */
  function openDialog(next: Exclude<Dialog, null>) {
    setConfirmed(false)
    setSendPreNotificationsOnExport(false)
    setDialog(next)
    setError('')
    setNotice('')
  }

  /** Öffnet die Bestätigung zum Löschen eines vorbereiteten Beitragslaufs. */
  function openDeleteDialog(target: DeleteRunTarget) {
    setError('')
    setNotice('')
    setDeleteTarget(target)
    setDialog('deleteRun')
  }

  /** Löscht einen vorbereiteten Beitragslauf nach Bestätigung. */
  async function deleteRun() {
    if (!deleteTarget) return
    setError('')
    setWorking(true)
    try {
      await requestJson<void>(`/api/contribution-runs/${encodeURIComponent(deleteTarget.contributionRunId)}`, {
        method: 'DELETE',
      })
      if (run?.contributionRunId === deleteTarget.contributionRunId) setRun(null)
      setDialog(null)
      setDeleteTarget(null)
      setNotice('Der Beitragslauf wurde gelöscht.')
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Beitragslauf konnte nicht gelöscht werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Erzeugt nach ausdrücklicher Bestätigung die SEPA-Lastschriftdatei und versendet optional zuvor die Vorabinformation. */
  async function exportRun() {
    if (!run) return
    setError('')
    setWorking(true)
    let notificationNote = ''
    try {
      if (sendPreNotificationsOnExport) {
        try {
          const notified = await requestJson<Run>(
            `/api/contribution-runs/${encodeURIComponent(run.contributionRunId)}/pre-notifications`,
            { method: 'POST' },
          )
          const failed = notified.preNotifications.filter((item) => item.status !== 'Sent').length
          notificationNote = failed > 0
            ? ` Die Vorabinformation enthält ${failed} fehlgeschlagene Sendungen.`
            : ' Die Vorabinformationen wurden an Mitglieder mit E-Mail-Adresse versendet.'
        } catch (cause) {
          notificationNote = cause instanceof Error
            ? ` Die Vorabinformation konnte nicht versendet werden: ${cause.message}`
            : ' Die Vorabinformation konnte nicht versendet werden.'
        }
      }
      const result = await requestJson<Run>(`/api/contribution-runs/${encodeURIComponent(run.contributionRunId)}/export`, {
        method: 'POST',
        body: JSON.stringify({ confirmed: true, confirmFailedPreNotifications: false }),
      })
      setRun(result)
      syncEditFields(result)
      setDialog(null)
      setNotice(`Die Lastschriftdatei wurde erstellt und kann heruntergeladen werden.${notificationNote}`)
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Lastschriftdatei konnte nicht erzeugt werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Bestätigt den erfolgreichen Einzug und markiert die Forderungen als bezahlt. */
  async function confirmCollection() {
    if (!run) return
    setError('')
    setWorking(true)
    try {
      const result = await requestJson<Run>(
        `/api/contribution-runs/${encodeURIComponent(run.contributionRunId)}/collection-confirmed`,
        { method: 'POST', body: JSON.stringify({ confirmed: true }) },
      )
      setRun(result)
      setDialog(null)
      setNotice('Der erfolgreiche Einzug wurde bestätigt.')
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Einzug konnte nicht bestätigt werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Lädt die erzeugte SEPA-XML-Datei als Browser-Download herunter. */
  async function downloadPaymentFile() {
    if (!run?.paymentFile) return
    setError('')
    try {
      const response = await fetch(`/api/payment-files/${encodeURIComponent(run.paymentFile.paymentFileId)}/download`, {
        credentials: 'same-origin',
      })
      if (!response.ok) throw new Error(await errorMessage(response))
      const blob = await response.blob()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `sep-lastschrift-${run.contributionYear}.xml`
      document.body.appendChild(link)
      link.click()
      link.remove()
      URL.revokeObjectURL(url)
      setNotice('Die Lastschriftdatei wurde heruntergeladen.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Lastschriftdatei konnte nicht heruntergeladen werden.')
    }
  }

  /** Speichert eine Rückgabe mit Grund und öffnet die Forderung erneut nur mit Freigabepflicht. */
  async function submitReturn(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!run || !returnClaim) return
    setError('')
    setWorking(true)
    try {
      const result = await requestJson<Run>(
        `/api/contribution-runs/${encodeURIComponent(run.contributionRunId)}/claims/${encodeURIComponent(returnClaim.contributionClaimId)}/return`,
        { method: 'POST', body: JSON.stringify({ reason: returnReason }) },
      )
      setRun(result)
      setDialog(null)
      setReturnClaim(null)
      setReturnReason('')
      setNotice('Die Rückgabe wurde erfasst. Die Forderung wartet auf eine erneute Freigabe.')
      await loadRuns()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Rückgabe konnte nicht gespeichert werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Gibt einen fehlgeschlagenen Einzug nach Prüfung für einen neuen Beitragslauf frei. */
  async function approveRetry(claim: Claim) {
    setError('')
    setNotice('')
    setWorking(true)
    try {
      await requestJson<void>(`/api/contribution-claims/${encodeURIComponent(claim.contributionClaimId)}/approve-retry`, {
        method: 'POST',
      })
      if (run) await openRun(run.contributionRunId)
      await loadRuns()
      setNotice('Der erneute Einzug der Forderung wurde freigegeben.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Forderung konnte nicht freigegeben werden.')
    } finally {
      setWorking(false)
    }
  }

  const hasFailedPreNotifications = run?.preNotifications.some((item) => item.status !== 'Sent') ?? false
  const hardBlockers = run?.exportBlockers ?? []
  const claimStatusOptions = run
    ? Array.from(new Set(run.claims.map((claim) => claimStatusLabel(claim, run)))).sort((left, right) => left.localeCompare(right, 'de-DE'))
    : []
  const normalizedClaimFilter = {
    member: normalizeFilterText(claimFilter.member),
    contributionGroup: normalizeFilterText(claimFilter.contributionGroup),
    amount: normalizeFilterText(claimFilter.amount),
    ageTier: normalizeFilterText(claimFilter.ageTier),
    payer: normalizeFilterText(claimFilter.payer),
    note: normalizeFilterText(claimFilter.note),
  }
  const filteredClaims = run
    ? run.claims.filter((claim) => {
      if (normalizedClaimFilter.member && !normalizeFilterText(claim.memberName).includes(normalizedClaimFilter.member)) return false
      if (normalizedClaimFilter.contributionGroup && !normalizeFilterText(claim.contributionGroupName).includes(normalizedClaimFilter.contributionGroup)) return false
      if (normalizedClaimFilter.amount &&
          !normalizeFilterText(`${claim.amount} ${money(claim.amount, claim.currency)}`).includes(normalizedClaimFilter.amount)) return false
      if (normalizedClaimFilter.ageTier && !normalizeFilterText(ageTierLabel(claim.ageTier)).includes(normalizedClaimFilter.ageTier)) return false
      if (normalizedClaimFilter.payer && !normalizeFilterText(claim.payerName).includes(normalizedClaimFilter.payer)) return false
      if (claimFilter.status && claimStatusLabel(claim, run) !== claimFilter.status) return false
      if (normalizedClaimFilter.note &&
          !normalizeFilterText(claim.hint ?? claim.skipReason ?? claim.failureReason ?? '–').includes(normalizedClaimFilter.note)) return false
      return true
    })
    : []

  return (
    <div className="dt-app">
      <AppSidebar
        email={email}
        organizationName={organizationName}
        organizationLogoUrl={organizationLogoUrl}
        organizationLogoError={organizationLogoError}
        permissions={permissions}
        busy={busy}
        onLogout={onLogout}
        contributionRunsActive
        onNavigateMembers={onNavigateMembers}
        onNavigateContacts={onNavigateContacts}
        onNavigateCommunication={onNavigateCommunication}
        onNavigateEvents={onNavigateEvents}
        onNavigateMeetings={onNavigateMeetings}
        onNavigateGroups={onNavigateGroups}
        onNavigateAdministration={(section) => onNavigateAdministration(section)}
        onNavigateContributions={onNavigateContributions}
        onNavigateContributionRuns={() => undefined}
      />
      <main className="dt-main">
        <header className="dt-topbar">
          <div>
            <p className="dt-kicker">Buchhaltung und Finanzen</p>
            <h1>Beitragslauf für SEPA-Lastschriften<span className="dt-dot">.</span></h1>
          </div>
        </header>
        <div className="dt-content">
          {notice && <p className="dt-success" role="status">{notice}</p>}
          {error && !dialog && <p className="dt-error" role="alert">{error}</p>}
          {canWrite && (
            <section className="dt-card" aria-labelledby="prepare-run-heading">
              <h2 id="prepare-run-heading">Beitragslauf vorbereiten</h2>
              <form className="dt-form" onSubmit={(event) => void prepareRun(event)}>
                <label className="dt-field">
                  <span className="dt-field__label">Abteilung oder Hauptverein</span>
                  <select className="dt-select" aria-label="Abteilung oder Hauptverein" required value={selectedGroupId} onChange={(event) => setSelectedGroupId(event.target.value)}>
                    <option value="">Bitte auswählen</option>
                    {groups.map((group) => (
                      <option key={group.groupId} value={group.groupId}>
                        {group.name}{!group.isActive ? ' (inaktiv)' : ''}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="dt-field">
                  <span className="dt-field__label">Beitragsjahr</span>
                  <input className="dt-input" type="number" min="2000" max="2200" required value={year} onChange={(event) => setYear(event.target.value)} />
                </label>
                <label className="dt-field">
                  <span className="dt-field__label">Zusammenfassung</span>
                  <select className="dt-select" aria-label="Zusammenfassung" value={groupingMode} onChange={(event) => setGroupingMode(event.target.value)}>
                    <option value="PerPayer">{groupingLabels.PerPayer}</option>
                    <option value="PerClaim">{groupingLabels.PerClaim}</option>
                  </select>
                </label>
                <label className="dt-field">
                  <span className="dt-field__label">Geplantes Einzugsdatum</span>
                  <input className="dt-input" aria-label="Geplantes Einzugsdatum" type="date" value={plannedDate} onChange={(event) => setPlannedDate(event.target.value)} />
                </label>
                <label className="dt-field">
                  <span className="dt-field__label">Vorabfrist in Kalendertagen</span>
                  <input className="dt-input" aria-label="Vorabfrist" type="number" min="0" max="365" required value={leadDays} onChange={(event) => setLeadDays(event.target.value)} />
                </label>
                <div className="admin-form-actions">
                  <button className="dt-btn dt-btn--primary" type="submit" disabled={working}>Beitragslauf vorbereiten</button>
                </div>
              </form>
            </section>
          )}
          <section className="dt-tablecard" aria-label="Beitragsläufe">
            <div className="dt-tablecard__head"><span>Beitragsläufe</span><span>{runs.length} Läufe</span></div>
            {loading ? <p role="status">Beitragsläufe werden geladen.</p> : (
              <div className="dt-table-scroll">
                <table className="dt-table">
                  <thead>
                    <tr><th>Jahr</th><th>Bereich</th><th>Zusammenfassung</th><th>Status</th><th>Einzugsdatum</th><th>Summe</th><th>Forderungen</th><th>Aktion</th></tr>
                  </thead>
                  <tbody>
                    {runs.map((item) => (
                      <tr key={item.contributionRunId}>
                        <td>{item.contributionYear}</td>
                        <td>{item.groupName}</td>
                        <td>{groupingLabels[item.groupingMode] ?? item.groupingMode}</td>
                        <td>{statusLabels[item.status] ?? item.status}</td>
                        <td>{displayDate(item.plannedCollectionDate)}</td>
                        <td>{money(item.totalAmount)}</td>
                        <td>{item.includedClaimCount} enthalten, {item.skippedClaimCount} übersprungen{item.hintClaimCount > 0 ? `, ${item.hintClaimCount} Hinweise` : ''}</td>
                        <td className="admin-actions">
                          <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => void openRun(item.contributionRunId)}>Öffnen</button>
                          {canWrite && item.status === 'Draft' && (
                            <button className="dt-btn dt-btn--danger" type="button" disabled={working} onClick={() => openDeleteDialog({ contributionRunId: item.contributionRunId, contributionYear: item.contributionYear, groupName: item.groupName })}>Löschen</button>
                          )}
                        </td>
                      </tr>
                    ))}
                    {runs.length === 0 && <tr><td colSpan={8}>Noch keine Beitragsläufe vorhanden.</td></tr>}
                  </tbody>
                </table>
              </div>
            )}
          </section>
          {run && (
            <section className="dt-card" aria-label={`Beitragslauf ${run.contributionYear}`}>
              <div className="dt-tablecard__head">
                <h2>Beitragslauf {run.contributionYear}</h2>
                <span>{statusLabels[run.status] ?? run.status}</span>
              </div>
              <p>
                Bereich: {run.groupName}. {run.includedClaimCount} enthaltene Forderungen in {run.transactions.length} Lastschriften,
                Gesamtsumme {money(run.totalAmount)}; {run.skippedClaimCount} übersprungen{run.hintClaimCount > 0 ? `, ${run.hintClaimCount} Hinweise` : ''}.
              </p>
              <p className="dt-muted">Die Vorabinformation ist optional. Die Lastschriftdatei kann auch ohne Vorabinformation erzeugt werden.</p>
              {run.status === 'Draft' && canWrite && (
                <form className="dt-form" onSubmit={(event) => void saveRunSettings(event)}>
                  <label className="dt-field">
                    <span className="dt-field__label">Abteilung oder Hauptverein ändern</span>
                    <select className="dt-select" aria-label="Abteilung oder Hauptverein ändern" value={editGroupId} onChange={(event) => setEditGroupId(event.target.value)}>
                      <option value="">Bitte auswählen</option>
                      {groups.map((group) => (
                        <option key={group.groupId} value={group.groupId}>
                          {group.name}{!group.isActive ? ' (inaktiv)' : ''}
                        </option>
                      ))}
                    </select>
                  </label>
                  <label className="dt-field">
                    <span className="dt-field__label">Zusammenfassung ändern</span>
                    <select className="dt-select" aria-label="Zusammenfassung ändern" value={editGroupingMode} onChange={(event) => setEditGroupingMode(event.target.value)}>
                      <option value="PerPayer">{groupingLabels.PerPayer}</option>
                      <option value="PerClaim">{groupingLabels.PerClaim}</option>
                    </select>
                  </label>
                  <label className="dt-field">
                    <span className="dt-field__label">Einzugsdatum ändern</span>
                    <input className="dt-input" aria-label="Einzugsdatum ändern" type="date" value={editPlannedDate} onChange={(event) => setEditPlannedDate(event.target.value)} />
                  </label>
                  <label className="dt-field">
                    <span className="dt-field__label">Vorabfrist ändern</span>
                    <input className="dt-input" aria-label="Vorabfrist ändern" type="number" min="0" max="365" required value={editLeadDays} onChange={(event) => setEditLeadDays(event.target.value)} />
                  </label>
                  <div className="admin-form-actions">
                    <button className="dt-btn dt-btn--secondary" type="submit" disabled={working}>Einstellungen speichern</button>
                  </div>
                </form>
              )}
              <div className="admin-form-actions">
                {run.status === 'Draft' && canWrite && (
                  <>
                    <button className="dt-btn dt-btn--secondary" type="button" disabled={working || run.transactions.length === 0} onClick={() => void sendPreNotifications()}>Vorabinformation senden</button>
                    <button className="dt-btn dt-btn--primary" type="button" disabled={working || run.transactions.length === 0 || hardBlockers.length > 0} onClick={() => openDialog('export')}>Lastschriftdatei erzeugen</button>
                  </>
                )}
                {run.paymentFile && <button className="dt-btn dt-btn--primary" type="button" onClick={() => void downloadPaymentFile()}>Lastschriftdatei herunterladen</button>}
                {run.status === 'Exported' && canWrite && <button className="dt-btn dt-btn--primary" type="button" disabled={working} onClick={() => openDialog('collection')}>Einzug bestätigen</button>}
                {run.status === 'Draft' && canWrite && (
                  <button className="dt-btn dt-btn--danger" type="button" disabled={working} onClick={() => openDeleteDialog({ contributionRunId: run.contributionRunId, contributionYear: run.contributionYear, groupName: run.groupName })}>Beitragslauf löschen</button>
                )}
              </div>
              {run.exportBlockers.length > 0 && run.status === 'Draft' && (
                <section aria-label="Hinweise zum Export">
                  <h3>Hinweise zum Export</h3>
                  <ul>{run.exportBlockers.map((item) => <li key={item}>{item}</li>)}</ul>
                </section>
              )}
              {run.transactions.length > 0 && run.status !== 'Collected' && (
                <section aria-label="Geplante Lastschriften">
                  <h3>Geplante Lastschriften</h3>
                  <TransactionTable transactions={run.transactions} />
                </section>
              )}
              {run.preNotifications.length > 0 && (
                <section aria-label="Vorabinformationen">
                  <h3>Vorabinformationen</h3>
                  <div className="dt-table-scroll">
                    <table className="dt-table">
                      <thead><tr><th>Zahler</th><th>E-Mail</th><th>Status</th><th>Zeitpunkt</th><th>Fehlergrund</th></tr></thead>
                      <tbody>
                        {run.preNotifications.map((item) => (
                          <tr key={item.contributionRunPreNotificationId}>
                            <td>{item.payerName}</td>
                            <td>{item.recipientEmail ?? '–'}</td>
                            <td>{preNotificationLabels[item.status] ?? item.status}</td>
                            <td>{displayDateTime(item.occurredAt)}</td>
                            <td>{item.errorReason ?? '–'}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </section>
              )}
              <section aria-label="Beitragsforderungen">
                <h3>Beitragsforderungen <span className="dt-muted">({filteredClaims.length} von {run.claims.length})</span></h3>
                <div className="dt-table-scroll">
                  <table className="dt-table">
                    <thead>
                      <tr><th>Mitglied</th><th>Beitragsgruppe</th><th>Betrag</th><th>Altersstufe</th><th>Zahler</th><th>Status</th><th>Hinweis</th><th>Aktion</th></tr>
                      <tr className="member-filter-row">
                        <th><input className="dt-input member-column-filter" type="search" aria-label="Mitglied filtern" placeholder="Filtern…" value={claimFilter.member} onChange={(event) => setClaimFilter({ ...claimFilter, member: event.target.value })} /></th>
                        <th><input className="dt-input member-column-filter" type="search" aria-label="Beitragsgruppe filtern" placeholder="Filtern…" value={claimFilter.contributionGroup} onChange={(event) => setClaimFilter({ ...claimFilter, contributionGroup: event.target.value })} /></th>
                        <th><input className="dt-input member-column-filter" type="search" aria-label="Betrag filtern" placeholder="Filtern…" value={claimFilter.amount} onChange={(event) => setClaimFilter({ ...claimFilter, amount: event.target.value })} /></th>
                        <th><input className="dt-input member-column-filter" type="search" aria-label="Altersstufe filtern" placeholder="Filtern…" value={claimFilter.ageTier} onChange={(event) => setClaimFilter({ ...claimFilter, ageTier: event.target.value })} /></th>
                        <th><input className="dt-input member-column-filter" type="search" aria-label="Zahler filtern" placeholder="Filtern…" value={claimFilter.payer} onChange={(event) => setClaimFilter({ ...claimFilter, payer: event.target.value })} /></th>
                        <th>
                          <select className="dt-input member-column-filter" aria-label="Status filtern" value={claimFilter.status} onChange={(event) => setClaimFilter({ ...claimFilter, status: event.target.value })}>
                            <option value="">Alle</option>
                            {claimStatusOptions.map((status) => <option key={status} value={status}>{status}</option>)}
                          </select>
                        </th>
                        <th><input className="dt-input member-column-filter" type="search" aria-label="Hinweis filtern" placeholder="Filtern…" value={claimFilter.note} onChange={(event) => setClaimFilter({ ...claimFilter, note: event.target.value })} /></th>
                        <th />
                      </tr>
                    </thead>
                    <tbody>
                      {filteredClaims.map((claim) => (
                        <tr key={claim.contributionClaimId}>
                          <td>{claim.memberName}</td>
                          <td>{claim.contributionGroupName}</td>
                          <td>{money(claim.amount, claim.currency)}</td>
                          <td>{ageTierLabel(claim.ageTier)}</td>
                          <td>{claim.payerName}</td>
                          <td>{claimStatusLabel(claim, run)}</td>
                          <td>{claim.hint ?? claim.skipReason ?? claim.failureReason ?? '–'}</td>
                          <td>
                            {canWrite && claim.status === 'Failed' && claim.requiresApproval && (
                              <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => void approveRetry(claim)}>Erneuten Einzug freigeben</button>
                            )}
                            {canWrite && run.status !== 'Draft' && (claim.status === 'Included' || claim.status === 'Paid') && (
                              <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => { setError(''); setNotice(''); setReturnClaim(claim); setReturnReason(''); setDialog('return') }}>Rückgabe erfassen</button>
                            )}
                          </td>
                        </tr>
                      ))}
                      {run.claims.length === 0 && <tr><td colSpan={8}>Keine Beitragsforderungen vorhanden.</td></tr>}
                      {run.claims.length > 0 && filteredClaims.length === 0 && <tr><td colSpan={8}>Keine Beitragsforderungen für die Filter gefunden.</td></tr>}
                    </tbody>
                  </table>
                </div>
              </section>
              {run.transactions.length > 0 && run.status === 'Collected' && (
                <details className="contribution-run-debit-list">
                  <summary className="dt-btn dt-btn--secondary">Lastschriftenliste</summary>
                  <TransactionTable transactions={run.transactions} />
                </details>
              )}
            </section>
          )}
        </div>
      </main>
      {dialog === 'export' && run && (
        <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget && !working) setDialog(null) }}>
          <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="export-run-title">
            <div className="dt-modal__head"><h2 id="export-run-title">Lastschriftdatei erzeugen<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" disabled={working} onClick={() => setDialog(null)}>Schließen</button></div>
            <div className="dt-modal__body">
              <p>{run.includedClaimCount} Forderungen werden in {run.transactions.length} Lastschriften mit insgesamt {money(run.totalAmount)} erzeugt. Die Datei wird nicht direkt an eine Bank übermittelt.</p>
              {hasFailedPreNotifications && <p className="dt-muted">Bereits versendete Vorabinformationen enthalten Fehler; der Export bleibt unabhängig davon möglich.</p>}
              <label className="dt-check"><input type="checkbox" aria-label="Vorabinformation vor dem Export an alle Mitglieder mit E-Mail-Adresse senden" checked={sendPreNotificationsOnExport} onChange={(event) => setSendPreNotificationsOnExport(event.target.checked)} />Vorabinformation vor dem Export an alle Mitglieder mit E-Mail-Adresse senden (optional)</label>
              <label className="dt-check"><input type="checkbox" aria-label="Lastschriftdatei ausdrücklich bestätigen" checked={confirmed} onChange={(event) => setConfirmed(event.target.checked)} />Lastschriftdatei nach Prüfung der Vorschau ausdrücklich erzeugen</label>
              {error && <p className="dt-error" role="alert">{error}</p>}
              <div className="dt-modal__foot">
                <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setDialog(null)}>Abbrechen</button>
                <button className="dt-btn dt-btn--primary" type="button" disabled={working || !confirmed} onClick={() => void exportRun()}>Erzeugen</button>
              </div>
            </div>
          </section>
        </div>
      )}
      {dialog === 'collection' && run && (
        <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget && !working) setDialog(null) }}>
          <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="collection-run-title">
            <div className="dt-modal__head"><h2 id="collection-run-title">Einzug bestätigen<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" disabled={working} onClick={() => setDialog(null)}>Schließen</button></div>
            <div className="dt-modal__body">
              <p>Bestätigen Sie den erfolgreichen Einzug von {run.includedClaimCount} Forderungen mit {money(run.totalAmount)} nach Prüfung in Ihrer Banking-Software.</p>
              <label className="dt-check"><input type="checkbox" aria-label="Erfolgreichen Einzug ausdrücklich bestätigen" checked={confirmed} onChange={(event) => setConfirmed(event.target.checked)} />Erfolgreichen Einzug ausdrücklich bestätigen</label>
              {error && <p className="dt-error" role="alert">{error}</p>}
              <div className="dt-modal__foot">
                <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setDialog(null)}>Abbrechen</button>
                <button className="dt-btn dt-btn--primary" type="button" disabled={working || !confirmed} onClick={() => void confirmCollection()}>Einzug bestätigen</button>
              </div>
            </div>
          </section>
        </div>
      )}
      {dialog === 'deleteRun' && deleteTarget && (
        <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget && !working) setDialog(null) }}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-run-title">
            <div className="dt-modal__head"><h2 id="delete-run-title">Beitragslauf löschen<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" disabled={working} onClick={() => setDialog(null)}>Schließen</button></div>
            <div className="dt-modal__body">
              <p>Der vorbereitete Beitragslauf {deleteTarget.contributionYear} für {deleteTarget.groupName} wird gelöscht. Die zugehörigen offenen Beitragsforderungen werden ebenfalls entfernt; historische Zahlungen und Stornierungen bleiben erhalten.</p>
              {error && <p className="dt-error" role="alert">{error}</p>}
              <div className="dt-modal__foot">
                <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setDialog(null)}>Abbrechen</button>
                <button className="dt-btn dt-btn--danger" type="button" disabled={working} onClick={() => void deleteRun()}>Endgültig löschen</button>
              </div>
            </div>
          </section>
        </div>
      )}
      {dialog === 'return' && returnClaim && (
        <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget && !working) setDialog(null) }}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="return-claim-title">
            <div className="dt-modal__head"><h2 id="return-claim-title">Rückgabe erfassen<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" disabled={working} onClick={() => setDialog(null)}>Schließen</button></div>
            <form onSubmit={(event) => void submitReturn(event)}>
              <div className="dt-modal__body">
                <p>{returnClaim.memberName} – {returnClaim.contributionGroupName}: {money(returnClaim.amount, returnClaim.currency)}</p>
                <label className="dt-field"><span className="dt-field__label">Grund der Rückgabe</span><input className="dt-input" required maxLength={500} value={returnReason} onChange={(event) => setReturnReason(event.target.value)} /></label>
                {error && <p className="dt-error" role="alert">{error}</p>}
                <div className="dt-modal__foot">
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setDialog(null)}>Abbrechen</button>
                  <button className="dt-btn dt-btn--primary" type="submit" disabled={working || !returnReason.trim()}>Rückgabe speichern</button>
                </div>
              </div>
            </form>
          </section>
        </div>
      )}
    </div>
  )
}

export default ContributionRunsPage
