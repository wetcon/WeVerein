import { useEffect, useState } from 'react'

type ContributionGroup = {
  contributionGroupId: string
  name: string
  annualAmount: number | null
  isActive: boolean
  scope: 'Main' | 'Group'
  isFamilyContribution: boolean
  maxAdults: number | null
  maxPersonsUpTo18: number | null
}

type FamilyGroupViolation = {
  type: 'MaxAdults' | 'MaxPersonsUpTo18' | 'ContributionComposition' | 'MissingFamilyMember'
  actualCount: number
  maxAllowed: number | null
}

type FamilyGroupMember = {
  memberId: string
  name: string
  memberNumber: number | null
  role: 'Payer' | 'Paid'
  hasSelectedContribution: boolean
  contributionGroupNames: string[]
  age: number | null
}

type FamilyGroup = {
  payerMemberId: string
  payerName: string
  payerMemberNumber: number | null
  adultCount: number
  personsUpTo18Count: number
  violations: FamilyGroupViolation[]
  members: FamilyGroupMember[]
}

type FamilyGroupEvaluation = {
  contributionGroupId: string
  contributionGroupName: string
  annualAmount: number | null
  currency: string
  isFamilyContribution: boolean
  maxAdults: number | null
  maxPersonsUpTo18: number | null
  cutoffDate: string
  familyGroups: FamilyGroup[]
}

type Props = {
  onOpenMember: (memberId: string) => void
}

type RuleStatusFilter = 'all' | 'ok' | 'notOk'

/** Liest eine Fehlermeldung aus einer API-Antwort. */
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

/** Führt eine JSON-Anfrage aus und wirft die strukturierte Fehlermeldung des Backends. */
async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) throw new Error(await readError(response))
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Formuliert einen Regelverstoß einer Familiengruppe verständlich. */
function violationText(violation: FamilyGroupViolation) {
  if (violation.type === 'MaxAdults') {
    return `Erwachsene: ${violation.actualCount} Personen, zulässig höchstens ${violation.maxAllowed ?? 0}.`
  }
  if (violation.type === 'MaxPersonsUpTo18') {
    return `Personen bis einschließlich 18 Jahre: ${violation.actualCount}, zulässig höchstens ${violation.maxAllowed ?? 0}.`
  }
  if (violation.type === 'MissingFamilyMember') {
    return 'Zahler ohne weitere Familienmitglieder: Die Familiengruppe enthält nur das zahlende Mitglied.'
  }
  return violation.actualCount === 0
    ? 'Beitragszusammensetzung: Kein Mitglied hat einen Beitrag größer als 0 € (erwartet: genau eines).'
    : `Beitragszusammensetzung: ${violation.actualCount} Mitglieder haben einen Beitrag größer als 0 € (erwartet: genau eines).`
}

/** Zeigt je Mitglied eines Familienbeitrags die eigene Familiengruppe, das Alter und den Regelstatus. */
export default function FamilyGroupsPanel({ onOpenMember }: Props) {
  const [groups, setGroups] = useState<ContributionGroup[]>([])
  const [selectedContributionId, setSelectedContributionId] = useState('')
  const [statusFilter, setStatusFilter] = useState<RuleStatusFilter>('all')
  const [evaluation, setEvaluation] = useState<FamilyGroupEvaluation | null>(null)
  const [loading, setLoading] = useState(true)
  const [evaluationLoading, setEvaluationLoading] = useState(false)
  const [error, setError] = useState('')
  const [evaluationError, setEvaluationError] = useState('')

  useEffect(() => {
    let active = true
    requestJson<ContributionGroup[]>('/api/contributions/groups').then((result) => {
      if (!active) return
      const familyContributions = result.filter((group) => group.isFamilyContribution)
      setGroups(familyContributions)
      const preferred = familyContributions.find((group) => (group.annualAmount ?? 0) > 0) ?? familyContributions[0]
      setSelectedContributionId(preferred?.contributionGroupId ?? '')
    }).catch((cause: unknown) => {
      if (active) setError(cause instanceof Error ? cause.message : 'Familienbeiträge konnten nicht geladen werden.')
    }).finally(() => {
      if (active) setLoading(false)
    })
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!selectedContributionId) {
      setEvaluation(null)
      setEvaluationError('')
      setEvaluationLoading(false)
      return
    }
    let active = true
    setEvaluationLoading(true)
    setEvaluationError('')
    setEvaluation(null)
    requestJson<FamilyGroupEvaluation>(
      `/api/contributions/groups/${encodeURIComponent(selectedContributionId)}/family-groups`,
    ).then((result) => {
      if (active) setEvaluation(result)
    }).catch((cause: unknown) => {
      if (active) setEvaluationError(cause instanceof Error ? cause.message : 'Familiengruppen konnten nicht geladen werden.')
    }).finally(() => {
      if (active) setEvaluationLoading(false)
    })
    return () => { active = false }
  }, [selectedContributionId])

  const allRows = evaluation
    ? evaluation.familyGroups.flatMap((familyGroup) =>
        familyGroup.members
          .filter((member) => member.hasSelectedContribution)
          .map((member) => ({ familyGroup, member })))
    : []
  const rows = allRows.filter(({ familyGroup }) =>
    statusFilter === 'all' ||
    (statusFilter === 'ok' ? familyGroup.violations.length === 0 : familyGroup.violations.length > 0))
  const limitsUnlimited = evaluation?.maxAdults === null && evaluation?.maxPersonsUpTo18 === null

  return (
    <section className="dt-card family-groups" aria-labelledby="family-groups-title">
      <div>
        <h2 id="family-groups-title">Familiengruppen auswerten</h2>
        <p className="dt-muted">Wählen Sie einen Familienbeitrag, um je Mitglied die eigene Familiengruppe, das Alter und mögliche Regelverstöße zu sehen.</p>
      </div>
      {loading && (
        <div className="family-groups__loading" role="status">
          <span>Familienbeiträge werden geladen …</span>
          <progress aria-label="Familienbeiträge werden geladen" />
        </div>
      )}
      {!loading && error && <p className="dt-error" role="alert">{error}</p>}
      {!loading && !error && groups.length === 0 && (
        <p className="dt-hint">Keine Familienbeiträge vorhanden. Kennzeichnen Sie einen Beitrag unter Administration → Beiträge als Familienbeitrag.</p>
      )}
      {!loading && !error && groups.length > 0 && (
        <>
          <div className="family-groups__filters">
            <label className="dt-field">
              <span className="dt-field__label">Familienbeitrag</span>
              <select
                className="dt-select"
                aria-label="Familienbeitrag"
                value={selectedContributionId}
                onChange={(event) => {
                  setSelectedContributionId(event.target.value)
                  setStatusFilter('all')
                }}
              >
                {groups.map((group) => (
                  <option key={group.contributionGroupId} value={group.contributionGroupId}>{group.name}</option>
                ))}
              </select>
            </label>
            <label className="dt-field">
              <span className="dt-field__label">Regelstatus</span>
              <select
                className="dt-select"
                aria-label="Regelstatus"
                value={statusFilter}
                onChange={(event) => setStatusFilter(event.target.value as RuleStatusFilter)}
              >
                <option value="all">Alle</option>
                <option value="ok">OK</option>
                <option value="notOk">Nicht OK</option>
              </select>
            </label>
          </div>
          {evaluationError && <p className="dt-error" role="alert">{evaluationError}</p>}
          {evaluation && (
            <div className="family-groups__limits">
              <p>
                Stichtag: {new Intl.DateTimeFormat('de-DE').format(new Date(`${evaluation.cutoffDate}T00:00:00`))} ·
                Maximal Erwachsene: <strong>{evaluation.maxAdults ?? 'Keine Begrenzung'}</strong> ·
                Maximal Personen bis einschließlich 18 Jahre: <strong>{evaluation.maxPersonsUpTo18 ?? 'Keine Begrenzung'}</strong>
              </p>
              {limitsUnlimited && (
                <p className="dt-hint">Für diesen Familienbeitrag ist keine Begrenzung konfiguriert. Die Beitragszusammensetzung wird weiterhin geprüft.</p>
              )}
            </div>
          )}
          {evaluationLoading && (
            <div className="family-groups__loading" role="status">
              <span>Mitglieder werden geladen …</span>
              <progress aria-label="Mitglieder werden geladen" />
            </div>
          )}
          {!evaluationLoading && evaluation && (
            <div className="dt-table-scroll">
              <table className="dt-table">
                <thead>
                  <tr>
                    <th>Name</th>
                    <th>Mitgliedsnummer</th>
                    <th>Alter</th>
                    <th>Beitragsbezeichnungen</th>
                    <th>Weitere Personen der Familiengruppe</th>
                    <th>Regelstatus</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map(({ familyGroup, member }) => {
                    const others = familyGroup.members.filter((item) => item.memberId !== member.memberId)
                    return (
                      <tr key={`${familyGroup.payerMemberId}-${member.memberId}`}>
                        <td>
                          <a
                            className="member-link"
                            href={`/?bereich=mitglieder&mitglied=${encodeURIComponent(member.memberId)}`}
                            onClick={(event) => {
                              if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
                              event.preventDefault()
                              onOpenMember(member.memberId)
                            }}
                          >{member.name}</a>
                        </td>
                        <td>{member.memberNumber ?? '–'}</td>
                        <td>{member.age ?? '–'}</td>
                        <td>{member.contributionGroupNames.length > 0 ? member.contributionGroupNames.join(', ') : '–'}</td>
                        <td>
                          {others.length > 0 ? (
                            <ul className="family-groups__members">
                              {others.map((other) => (
                                <li key={other.memberId}>
                                  {other.name} (Alter: {other.age ?? 'unbekannt'})
                                  {other.role === 'Payer' ? ' · zahlt' : ' · gezahlt'}
                                  {other.contributionGroupNames.length > 0
                                    ? ` · ${other.contributionGroupNames.join(', ')}`
                                    : ''}
                                </li>
                              ))}
                            </ul>
                          ) : <span className="dt-muted">Keine weiteren Personen</span>}
                        </td>
                        <td>
                          {familyGroup.violations.length > 0 ? (
                            <>
                              <span className="dt-badge dt-badge--error">Nicht OK</span>
                              {familyGroup.violations.map((violation) => (
                                <div className="family-groups__violation" role="note" key={violation.type}>
                                  {violationText(violation)}
                                </div>
                              ))}
                            </>
                          ) : (
                            <>
                              <span className="dt-badge dt-badge--green">OK</span>
                              {limitsUnlimited
                                ? <div className="dt-muted">Keine Begrenzung konfiguriert</div>
                                : <div>Regeln eingehalten</div>}
                            </>
                          )}
                          <div className="family-groups__counts">
                            Erwachsene: {familyGroup.adultCount} · Personen bis einschließlich 18 Jahre: {familyGroup.personsUpTo18Count}
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                  {rows.length === 0 && (
                    <tr><td colSpan={6}>
                      {statusFilter === 'all'
                        ? 'Keine Mitglieder mit diesem Familienbeitrag gefunden.'
                        : 'Keine Mitglieder mit diesem Regelstatus gefunden.'}
                    </td></tr>
                  )}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </section>
  )
}
