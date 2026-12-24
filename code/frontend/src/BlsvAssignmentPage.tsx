import { useEffect, useRef, useState } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type DivisionImport = { importId: string; fileName: string; importedAt: string; rowCount: number }
type DivisionEntry = { entryId: string; sportName: string; associationName: string; divisionCode: string }
type Candidate = { sportName: string; associationName: string; divisionCode: string }
type ReportRow = {
  groupId: string
  groupName: string
  sportDivisionCode: string | null
  status: string
  matchedSportName: string | null
  matchedAssociationName: string | null
  matchedDivisionCode: string | null
  candidates: Candidate[]
  updatedAt: string
}
type Summary = {
  groupCount: number
  alreadyAssigned: number
  autoAssigned: number
  ambiguous: number
  unmatched: number
  manuallyAssigned: number
}
type AssignmentResponse = {
  import: DivisionImport | null
  entries: DivisionEntry[]
  report: ReportRow[]
  summary: Summary
}

type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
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

const statusLabels: Record<string, string> = {
  AlreadyAssigned: 'Bereits zugeordnet',
  AutoAssigned: 'Automatisch zugeordnet',
  Ambiguous: 'Mehrdeutig',
  Unmatched: 'Nicht zugeordnet',
  ManuallyAssigned: 'Manuell zugeordnet',
}

/** Liest eine strukturierte Fehlermeldung des Backends. */
async function readProblem(response: Response, fallback: string) {
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object') {
      if ('detail' in body && typeof body.detail === 'string') return body.detail
      if ('title' in body && typeof body.title === 'string') return body.title
      if ('errors' in body && body.errors && typeof body.errors === 'object') {
        const messages = Object.values(body.errors).flat()
        if (messages.length > 0) return String(messages[0])
      }
    }
  } catch {
    return fallback
  }
  return fallback
}

/** Formatiert einen Zeitpunkt in deutscher Darstellung. */
function displayDateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
}

/** Zeigt Import, automatischen Abgleich und manuelle Zuordnung der BLSV-Zuordnungsliste. */
export default function BlsvAssignmentPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const canWrite = permissions.includes('members.read') && permissions.includes('administration.read') &&
    permissions.includes('administration.write')
  const [assignment, setAssignment] = useState<AssignmentResponse | null>(null)
  const [loading, setLoading] = useState(true)
  const [uploading, setUploading] = useState(false)
  const [savingGroupId, setSavingGroupId] = useState<string | null>(null)
  const [selectedEntries, setSelectedEntries] = useState<Record<string, string>>({})
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const errorRef = useRef<HTMLParagraphElement>(null)

  useEffect(() => {
    if (error) errorRef.current?.scrollIntoView({ block: 'center' })
  }, [error])

  useEffect(() => {
    let active = true
    fetch('/api/associations/blsv/assignment', { cache: 'no-store' })
      .then(async (response) => {
        if (!response.ok) throw new Error(await readProblem(response, 'Die BLSV-Zuordnung konnte nicht geladen werden.'))
        return await response.json() as AssignmentResponse
      })
      .then((result) => { if (active) setAssignment(result) })
      .catch((cause: unknown) => { if (active) setError(cause instanceof Error ? cause.message : 'Die BLSV-Zuordnung konnte nicht geladen werden.') })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [])

  /** Lädt eine ausgewählte CSV-Zuordnungsliste hoch und zeigt das Abgleichergebnis an. */
  async function importCsv(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const input = form.elements.namedItem('file')
    if (!(input instanceof HTMLInputElement) || !input.files?.[0]) {
      setError('Bitte wählen Sie eine CSV-Datei aus.')
      return
    }
    setUploading(true)
    setError('')
    setNotice('')
    try {
      const data = new FormData()
      data.append('file', input.files[0])
      const response = await fetch('/api/associations/blsv/division-list/import', { method: 'POST', body: data })
      if (!response.ok) throw new Error(await readProblem(response, 'Die Zuordnungsliste konnte nicht importiert werden.'))
      const result = await response.json() as AssignmentResponse
      setAssignment(result)
      setSelectedEntries({})
      input.value = ''
      setNotice('Die Zuordnungsliste wurde importiert und mit den aktiven Gruppen abgeglichen.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Zuordnungsliste konnte nicht importiert werden.')
    } finally {
      setUploading(false)
    }
  }

  /** Speichert die ausgewählte Liste für eine offene Gruppe als manuelle Zuordnung. */
  async function assignGroup(group: ReportRow) {
    const entryId = selectedEntries[group.groupId]
    if (!entryId) {
      setError('Bitte wählen Sie einen Eintrag der BLSV-Liste aus.')
      return
    }
    setSavingGroupId(group.groupId)
    setError('')
    setNotice('')
    try {
      const response = await fetch(`/api/associations/blsv/groups/${encodeURIComponent(group.groupId)}/sport-division`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ divisionEntryId: entryId }),
      })
      if (!response.ok) throw new Error(await readProblem(response, 'Die Gruppe konnte nicht zugeordnet werden.'))
      setAssignment(await response.json() as AssignmentResponse)
      setNotice(`Die Gruppe „${group.groupName}“ wurde manuell zugeordnet.`)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Gruppe konnte nicht zugeordnet werden.')
    } finally {
      setSavingGroupId(null)
    }
  }

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={onNavigateAdministration}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div>
          <p className="dt-kicker">Verbände · BLSV</p>
          <h1>Zuordnen der Gruppen<span className="dt-dot">.</span></h1>
        </div>
      </header>
      <div className="dt-content blsv-assignment">
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {error && <p ref={errorRef} className="dt-error" role="alert">{error}</p>}
        <section className="dt-card" aria-label="BLSV-Zuordnungsliste importieren">
          <h2>Zuordnungsliste importieren<span className="dt-dot">.</span></h2>
          <p className="dt-muted">Importieren Sie die BLSV-Zuordnungsliste als Semikolon-getrennte CSV-Datei mit den Spalten
            „Sportart/Disziplin“, „Fachsportart im Sportverband“ und „SFV-Nummer“. Danach gleicht das System die aktiven,
            als für die Verbandsmeldung relevant markierten Gruppen automatisch ab; bestehende Kennzeichen bleiben unverändert.</p>
          <form className="blsv-import-form" onSubmit={(event) => void importCsv(event)}>
            <label className="dt-field">
              <span className="dt-field__label">CSV-Datei</span>
              <input className="dt-input" type="file" name="file" accept=".csv,text/csv" disabled={!canWrite || uploading} />
            </label>
            <button className="dt-btn dt-btn--primary" type="submit" disabled={!canWrite || uploading}>
              {uploading ? 'Import läuft' : 'CSV-Datei importieren'}
            </button>
          </form>
          {!canWrite && <p className="dt-hint">Für Import und manuelle Zuordnung fehlt das Administrationsschreibrecht.</p>}
        </section>

        {loading ? <p role="status">BLSV-Zuordnung wird geladen.</p> : !assignment?.import ? (
          <section className="dt-card" aria-label="Keine Zuordnungsliste">
            <p>Es wurde noch keine BLSV-Zuordnungsliste importiert.</p>
          </section>
        ) : <>
          <section className="dt-card" aria-label="Importübersicht">
            <h2>Import und Zusammenfassung<span className="dt-dot">.</span></h2>
            <dl className="member-profile-summary">
              <div><dt>Datei</dt><dd>{assignment.import.fileName}</dd></div>
              <div><dt>Importiert</dt><dd>{displayDateTime(assignment.import.importedAt)}</dd></div>
              <div><dt>Zeilen</dt><dd>{assignment.import.rowCount}</dd></div>
              <div><dt>Betrachtete Gruppen</dt><dd>{assignment.summary.groupCount}</dd></div>
              <div><dt>Bereits zugeordnet</dt><dd>{assignment.summary.alreadyAssigned}</dd></div>
              <div><dt>Automatisch zugeordnet</dt><dd>{assignment.summary.autoAssigned}</dd></div>
              <div><dt>Mehrdeutig</dt><dd>{assignment.summary.ambiguous}</dd></div>
              <div><dt>Nicht zugeordnet</dt><dd>{assignment.summary.unmatched}</dd></div>
              <div><dt>Manuell zugeordnet</dt><dd>{assignment.summary.manuallyAssigned}</dd></div>
            </dl>
          </section>

          <section className="dt-tablecard" aria-label="Zuordnungsreport">
            <div className="dt-tablecard__head"><span>Zuordnungsreport</span><span>{assignment.report.length} Gruppen</span></div>
            <div className="dt-table-scroll">
              <table className="dt-table blsv-report">
                <thead><tr><th scope="col">Gruppe</th><th scope="col">Kennzeichen</th><th scope="col">Status</th><th scope="col">Treffer</th><th scope="col">Manuelle Zuordnung</th></tr></thead>
                <tbody>
                  {assignment.report.map((row) => {
                    const isOpen = row.status === 'Ambiguous' || row.status === 'Unmatched'
                    return <tr key={row.groupId} className={isOpen ? 'blsv-report__row--open' : undefined}>
                      <th scope="row">{row.groupName}</th>
                      <td className="dt-cell-mono">{row.sportDivisionCode || '–'}</td>
                      <td>
                        <span className={`dt-badge ${row.status === 'Ambiguous' || row.status === 'Unmatched' ? 'blsv-badge--open' : 'dt-badge--green'}`}>
                          {statusLabels[row.status] ?? row.status}
                        </span>
                        {isOpen && <span className="blsv-open-label">Offen</span>}
                      </td>
                      <td>{row.matchedSportName ? <>
                        <strong>{row.matchedSportName}</strong>
                        <span className="dt-muted"> · {row.matchedAssociationName} · SFV {row.matchedDivisionCode}</span>
                      </> : row.candidates.length > 0 ? <ul className="blsv-candidates">
                        {row.candidates.map((candidate) => <li key={`${candidate.sportName}-${candidate.divisionCode}`}>
                          {candidate.sportName} ({candidate.associationName}, SFV {candidate.divisionCode})
                        </li>)}
                      </ul> : <span className="dt-muted">Kein Treffer</span>}</td>
                      <td>{isOpen ? <div className="blsv-manual">
                        <label className="dt-field">
                          <span className="visually-hidden">Eintrag der BLSV-Liste für {row.groupName}</span>
                          <select className="dt-select" aria-label={`Eintrag der BLSV-Liste für ${row.groupName}`}
                            value={selectedEntries[row.groupId] ?? ''}
                            onChange={(event) => setSelectedEntries((current) => ({ ...current, [row.groupId]: event.target.value }))}
                            disabled={!canWrite || savingGroupId === row.groupId}>
                            <option value="">Eintrag auswählen</option>
                            {assignment.entries.map((entry) => <option key={entry.entryId} value={entry.entryId}>
                              {entry.divisionCode} · {entry.sportName} · {entry.associationName}
                            </option>)}
                          </select>
                        </label>
                        <button className="dt-btn dt-btn--secondary" type="button"
                          disabled={!canWrite || savingGroupId === row.groupId || !selectedEntries[row.groupId]}
                          onClick={() => void assignGroup(row)}>
                          {savingGroupId === row.groupId ? 'Wird gespeichert' : 'Zuordnen'}
                        </button>
                      </div> : <span className="dt-muted">–</span>}</td>
                    </tr>
                  })}
                  {assignment.report.length === 0 && <tr><td colSpan={5}>Keine aktiven Gruppen für den Abgleich vorhanden.</td></tr>}
                </tbody>
              </table>
            </div>
          </section>

          <details className="dt-card blsv-entries">
            <summary>Importierte Liste ({assignment.entries.length} Einträge)</summary>
            <div className="dt-table-scroll">
              <table className="dt-table" aria-label="Importierte BLSV-Einträge">
                <thead><tr><th scope="col">SFV-Nummer</th><th scope="col">Sportart/Disziplin</th><th scope="col">Fachsportart im Sportverband</th></tr></thead>
                <tbody>{assignment.entries.map((entry) => <tr key={entry.entryId}>
                  <td className="dt-cell-mono">{entry.divisionCode}</td><td>{entry.sportName}</td><td>{entry.associationName}</td>
                </tr>)}</tbody>
              </table>
            </div>
          </details>
        </>}
      </div>
    </main>
  </div>
}
