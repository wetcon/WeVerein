import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type AgeTier = { ageFrom: number; ageTo: number | null; label: string }
type Template = {
  templateId: string
  name: string
  calculationMethod: string
  includeGenderBreakdown: boolean
  ageTiers: AgeTier[]
  createdAt: string
  updatedAt: string
}
type GroupOption = { groupId: string; name: string; isActive: boolean; isDeleted: boolean }
type GroupSnapshot = { groupId: string; name: string; isActive: boolean; isDeleted: boolean }
type Count = { total: number; male: number; female: number; diverse: number; unspecified: number }
type AgeRow = { ageFrom: number; ageTo: number | null; label: string; total: number; male: number; female: number; diverse: number; unspecified: number }
type ScopeResult = { groupId: string | null; name: string; ageTiers: AgeRow[]; unknownAge: Count; personTotal: number; companyCount: number }
type Result = { scope: string; groupResults: ScopeResult[]; overall: ScopeResult }
type TemplateDefinition = { name: string; calculationMethod: string; includeGenderBreakdown: boolean; ageTiers: AgeTier[] }
type Evaluation = {
  evaluationId: string
  templateId: string | null
  cutoffDate: string
  createdAt: string
  scope: string
  templateDefinition: TemplateDefinition
  groups: GroupSnapshot[]
  result: Result
  dataNotes: string[]
}
type EvaluationSummary = {
  evaluationId: string
  templateId: string | null
  templateName: string
  cutoffDate: string
  createdAt: string
  scope: string
  groups: GroupSnapshot[]
  personTotal: number
  companyCount: number
}
type TierDraft = { ageFrom: string; ageTo: string }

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

const methodLabels: Record<string, string> = {
  CompletedAge: 'Vollendetes Alter am Stichtag',
  YearDifference: 'Stichtagsjahr minus Geburtsjahr',
}
const genderSeries = [
  { key: 'male', name: 'Männlich', color: '#F38A2C' },
  { key: 'female', name: 'Weiblich', color: '#7CB342' },
  { key: 'diverse', name: 'Divers', color: '#E07620' },
  { key: 'unspecified', name: 'Ohne Angabe', color: '#B0B0B0' },
] as const

/** Liefert das heutige Datum als lokalen ISO-Tag für Eingabefelder. */
function localToday() {
  const date = new Date()
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

/** Formatiert ein ISO-Datum in deutscher Darstellung. */
function displayDate(value: string) {
  return new Intl.DateTimeFormat('de-DE').format(new Date(`${value}T00:00:00`))
}

/** Formatiert einen ISO-Zeitpunkt in deutscher Darstellung. */
function displayDateTime(value: string) {
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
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

/** Führt eine JSON-Anfrage aus und wirft die strukturierte Fehlermeldung des Backends. */
async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) throw new Error(await readProblem(response, `Die Anfrage ist fehlgeschlagen (${response.status}).`))
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Formatiert die Standardnummer für die Statistikauswertung. */
function formatNumber(value: number) {
  return new Intl.NumberFormat('de-DE').format(value)
}

/** Zeigt Statistikvorlagen, Auswertungen, Diagramme und CSV-Export der Mitgliederstatistiken. */
export default function MemberStatisticsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const canWrite = permissions.includes('members.read') && permissions.includes('members.write')
  const [templates, setTemplates] = useState<Template[]>([])
  const [evaluations, setEvaluations] = useState<EvaluationSummary[]>([])
  const [groups, setGroups] = useState<GroupOption[]>([])
  const [selectedEvaluation, setSelectedEvaluation] = useState<Evaluation | null>(null)
  const [loading, setLoading] = useState(true)
  const [working, setWorking] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [editingTemplateId, setEditingTemplateId] = useState<string | null>(null)
  const [templateName, setTemplateName] = useState('')
  const [calculationMethod, setCalculationMethod] = useState('CompletedAge')
  const [includeGender, setIncludeGender] = useState(false)
  const [tiers, setTiers] = useState<TierDraft[]>([{ ageFrom: '0', ageTo: '17' }, { ageFrom: '18', ageTo: '' }])
  const [executeTemplateId, setExecuteTemplateId] = useState('')
  const [cutoffDate, setCutoffDate] = useState(localToday())
  const [scope, setScope] = useState<'Club' | 'Groups'>('Club')
  const [selectedGroupIds, setSelectedGroupIds] = useState<string[]>([])
  const [confirmDelete, setConfirmDelete] = useState<{ kind: 'template' | 'evaluation'; id: string; name: string } | null>(null)

  useEffect(() => {
    let active = true
    Promise.all([
      requestJson<Template[]>('/api/member-statistics/templates'),
      requestJson<EvaluationSummary[]>('/api/member-statistics/evaluations'),
      requestJson<GroupOption[]>('/api/member-statistics/groups'),
    ]).then(([nextTemplates, nextEvaluations, nextGroups]) => {
      if (!active) return
      setTemplates(nextTemplates)
      setEvaluations(nextEvaluations)
      setGroups(nextGroups)
      setExecuteTemplateId((current) => current || nextTemplates[0]?.templateId || '')
    }).catch((cause: unknown) => {
      if (active) setError(cause instanceof Error ? cause.message : 'Statistiken konnten nicht geladen werden.')
    }).finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [])

  /** Setzt das Vorlagenformular auf die leeren Standardwerte zurück. */
  function resetTemplateForm() {
    setEditingTemplateId(null)
    setTemplateName('')
    setCalculationMethod('CompletedAge')
    setIncludeGender(false)
    setTiers([{ ageFrom: '0', ageTo: '17' }, { ageFrom: '18', ageTo: '' }])
  }

  /** Füllt das Vorlagenformular mit einer bestehenden Vorlage. */
  function editTemplate(template: Template) {
    setEditingTemplateId(template.templateId)
    setTemplateName(template.name)
    setCalculationMethod(template.calculationMethod)
    setIncludeGender(template.includeGenderBreakdown)
    setTiers(template.ageTiers.map((tier) => ({ ageFrom: String(tier.ageFrom), ageTo: tier.ageTo === null ? '' : String(tier.ageTo) })))
    setError('')
    setNotice('')
  }

  /** Speichert eine neue oder geänderte Statistikvorlage. */
  async function saveTemplate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setWorking(true)
    setError('')
    setNotice('')
    try {
      const payload = {
        name: templateName,
        calculationMethod,
        includeGenderBreakdown: includeGender,
        ageTiers: tiers.map((tier) => ({
          ageFrom: Number(tier.ageFrom),
          ageTo: tier.ageTo.trim() === '' ? null : Number(tier.ageTo),
        })),
      }
      const saved = await requestJson<Template>(
        editingTemplateId ? `/api/member-statistics/templates/${encodeURIComponent(editingTemplateId)}` : '/api/member-statistics/templates',
        { method: editingTemplateId ? 'PATCH' : 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) },
      )
      setTemplates(await requestJson<Template[]>('/api/member-statistics/templates'))
      setExecuteTemplateId((current) => current || saved.templateId)
      setNotice(editingTemplateId ? 'Die Statistikvorlage wurde gespeichert.' : 'Die Statistikvorlage wurde angelegt.')
      resetTemplateForm()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Statistikvorlage konnte nicht gespeichert werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Führt die ausgewählte Vorlage zum Stichtag und Gruppenumfang aus. */
  async function executeEvaluation(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!executeTemplateId) {
      setError('Bitte wählen Sie eine Statistikvorlage aus.')
      return
    }
    if (scope === 'Groups' && selectedGroupIds.length === 0) {
      setError('Bitte wählen Sie mindestens eine Gruppe aus.')
      return
    }
    setWorking(true)
    setError('')
    setNotice('')
    try {
      const result = await requestJson<Evaluation>(
        `/api/member-statistics/templates/${encodeURIComponent(executeTemplateId)}/evaluations`,
        {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ cutoffDate, scope, groupIds: scope === 'Groups' ? selectedGroupIds : [] }),
        },
      )
      setSelectedEvaluation(result)
      setEvaluations(await requestJson<EvaluationSummary[]>('/api/member-statistics/evaluations'))
      setNotice('Die Statistikauswertung wurde erstellt und gespeichert.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Statistik konnte nicht ausgeführt werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Lädt eine gespeicherte Auswertung zur Anzeige. */
  async function openEvaluation(evaluationId: string) {
    setWorking(true)
    setError('')
    try {
      setSelectedEvaluation(await requestJson<Evaluation>(`/api/member-statistics/evaluations/${encodeURIComponent(evaluationId)}`))
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Auswertung konnte nicht geladen werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Lädt die CSV-Datei einer gespeicherten Auswertung herunter. */
  async function downloadCsv(evaluation: EvaluationSummary) {
    setWorking(true)
    setError('')
    try {
      const response = await fetch(`/api/member-statistics/evaluations/${encodeURIComponent(evaluation.evaluationId)}/export`)
      if (!response.ok) throw new Error(await readProblem(response, 'Die CSV-Datei konnte nicht erstellt werden.'))
      const fileName = /filename="?([^";]+)"?/.exec(response.headers.get('Content-Disposition') ?? '')?.[1]
        ?? `mitgliederstatistik-${evaluation.cutoffDate}.csv`
      const url = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = url
      link.download = fileName
      link.click()
      URL.revokeObjectURL(url)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die CSV-Datei konnte nicht erstellt werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Löscht die bestätigte Vorlage oder Auswertung. */
  async function deleteConfirmed() {
    if (!confirmDelete) return
    setWorking(true)
    setError('')
    setNotice('')
    try {
      const resource = confirmDelete.kind === 'template' ? 'templates' : 'evaluations'
      await requestJson<void>(`/api/member-statistics/${resource}/${encodeURIComponent(confirmDelete.id)}`, {
        method: 'DELETE', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmed: true }),
      })
      if (confirmDelete.kind === 'template') {
        setTemplates(await requestJson<Template[]>('/api/member-statistics/templates'))
        if (editingTemplateId === confirmDelete.id) resetTemplateForm()
        setNotice('Die Statistikvorlage wurde gelöscht. Gespeicherte Auswertungen bleiben erhalten.')
      } else {
        setEvaluations(await requestJson<EvaluationSummary[]>('/api/member-statistics/evaluations'))
        if (selectedEvaluation?.evaluationId === confirmDelete.id) setSelectedEvaluation(null)
        setNotice('Die Statistikauswertung wurde gelöscht.')
      }
      if (executeTemplateId === confirmDelete.id) setExecuteTemplateId(templates.find((item) => item.templateId !== confirmDelete.id)?.templateId ?? '')
      setConfirmDelete(null)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Das Löschen ist fehlgeschlagen.')
    } finally {
      setWorking(false)
    }
  }

  /** Ändert die Auswahl einer Gruppe für die Ausführung. */
  function toggleGroup(groupId: string) {
    setSelectedGroupIds((current) => current.includes(groupId) ? current.filter((item) => item !== groupId) : [...current, groupId])
  }

  /** Ändert eine Altersstufe im Vorlagenformular. */
  function updateTier(index: number, field: keyof TierDraft, value: string) {
    setTiers((current) => current.map((tier, tierIndex) => tierIndex === index ? { ...tier, [field]: value } : tier))
  }

  /** Rendert ein Gruppenergebnis mit Tabelle und Balkendiagramm. */
  function renderScopeResult(result: ScopeResult, key: string) {
    const gender = selectedEvaluation?.templateDefinition.includeGenderBreakdown === true
    const chartRows = result.ageTiers.map((tier) => ({
      name: tier.label.replace(' Jahre', ''), total: tier.total,
      male: tier.male, female: tier.female, diverse: tier.diverse, unspecified: tier.unspecified,
    }))
    return <section className="dt-card statistics-scope" key={key} aria-label={`Ergebnis ${result.name}`}>
      <h3>{result.name}</h3>
      <div className="statistics-chart" aria-hidden="true">
        <ResponsiveContainer width="100%" height={240}>
          <BarChart data={chartRows} margin={{ top: 8, right: 12, bottom: 0, left: -18 }}>
            <CartesianGrid stroke="#e0e0e0" vertical={false} />
            <XAxis dataKey="name" tick={{ fontSize: 11, fill: '#555555' }} />
            <YAxis allowDecimals={false} tick={{ fontSize: 11, fill: '#555555' }} />
            <Tooltip isAnimationActive={false} contentStyle={{ borderRadius: 6, border: '1px solid #e0e0e0', boxShadow: 'none' }} />
            {gender && <Legend wrapperStyle={{ fontSize: 12 }} />}
            {gender
              ? genderSeries.map((series) => <Bar key={series.key} dataKey={series.key} name={series.name}
                stackId="gender" fill={series.color} isAnimationActive={false} />)
              : <Bar dataKey="total" name="Personen" fill="#7CB342" isAnimationActive={false} />}
          </BarChart>
        </ResponsiveContainer>
      </div>
      <p className="statistics-unknown">Alter unbekannt: <strong>{formatNumber(result.unknownAge.total)}</strong></p>
      <div className="dt-table-scroll">
        <table className="dt-table" aria-label={`Altersstufen für ${result.name}`}>
          <thead><tr>
            <th scope="col">Altersstufe</th><th scope="col">Gesamt</th>
            {gender && <><th scope="col">Männlich</th><th scope="col">Weiblich</th><th scope="col">Divers</th><th scope="col">Ohne Angabe</th></>}
          </tr></thead>
          <tbody>
            {result.ageTiers.map((tier) => <tr key={tier.label}>
              <th scope="row">{tier.label}</th><td className="dt-cell-mono">{formatNumber(tier.total)}</td>
              {gender && <><td className="dt-cell-mono">{formatNumber(tier.male)}</td><td className="dt-cell-mono">{formatNumber(tier.female)}</td>
                <td className="dt-cell-mono">{formatNumber(tier.diverse)}</td><td className="dt-cell-mono">{formatNumber(tier.unspecified)}</td></>}
            </tr>)}
            <tr>
              <th scope="row">Alter unbekannt</th><td className="dt-cell-mono">{formatNumber(result.unknownAge.total)}</td>
              {gender && <><td className="dt-cell-mono">{formatNumber(result.unknownAge.male)}</td><td className="dt-cell-mono">{formatNumber(result.unknownAge.female)}</td>
                <td className="dt-cell-mono">{formatNumber(result.unknownAge.diverse)}</td><td className="dt-cell-mono">{formatNumber(result.unknownAge.unspecified)}</td></>}
            </tr>
            <tr className="statistics-total-row">
              <th scope="row">Personen gesamt</th><td className="dt-cell-mono">{formatNumber(result.personTotal)}</td>
              {gender && <><td colSpan={4} className="dt-muted">einschließlich Alter unbekannt</td></>}
            </tr>
            <tr>
              <th scope="row">Firmen</th><td className="dt-cell-mono">{formatNumber(result.companyCount)}</td>
              {gender && <td colSpan={4} className="dt-muted">nicht in Altersstufen enthalten</td>}
            </tr>
          </tbody>
        </table>
      </div>
    </section>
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
          <p className="dt-kicker">Mitgliederverwaltung</p>
          <h1>Mitgliederstatistiken<span className="dt-dot">.</span></h1>
        </div>
      </header>
      <div className="dt-content statistics-page">
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {error && !confirmDelete && <p className="dt-error" role="alert">{error}</p>}
        {loading ? <p role="status">Statistiken werden geladen.</p> : <>
          <section className="dt-hint" aria-label="Hinweis zu historischen Daten">
            <p>Historische Auswertungen beruhen auf den heute gespeicherten Zeiträumen und Stammdaten. Endgültig gelöschte
              Mitglieder, Gruppen oder Zuordnungen stehen neuen Berechnungen nicht mehr zur Verfügung; gespeicherte
              Auswertungen bleiben unverändert. Gruppen werden bei jeder Ausführung ausdrücklich gewählt; untergeordnete
              Gruppen werden nicht automatisch einbezogen.</p>
          </section>

          <div className="statistics-grid">
            <section className="dt-card" aria-label="Statistikvorlagen">
              <h2>{editingTemplateId ? 'Statistikvorlage bearbeiten' : 'Statistikvorlage anlegen'}<span className="dt-dot">.</span></h2>
              {canWrite ? <form className="dt-form statistics-template-form" onSubmit={(event) => void saveTemplate(event)}>
                <label className="dt-field"><span className="dt-field__label">Name</span>
                  <input className="dt-input" required maxLength={200} value={templateName} onChange={(event) => setTemplateName(event.target.value)} />
                </label>
                <label className="dt-field"><span className="dt-field__label">Altersberechnung</span>
                  <select className="dt-select" value={calculationMethod} onChange={(event) => setCalculationMethod(event.target.value)}>
                    <option value="CompletedAge">Vollendetes Alter am Stichtag</option>
                    <option value="YearDifference">Stichtagsjahr minus Geburtsjahr</option>
                  </select>
                </label>
                <label className="dt-check"><input type="checkbox" checked={includeGender} onChange={(event) => setIncludeGender(event.target.checked)} />
                  Geschlechteraufschlüsselung (männlich, weiblich, divers, ohne Angabe)
                </label>
                <fieldset className="statistics-tiers">
                  <legend>Altersstufen</legend>
                  <p className="dt-muted">Lückenlos ab 0; die letzte Stufe bleibt nach oben offen („bis“ leer lassen).</p>
                  {tiers.map((tier, index) => <div className="statistics-tier-row" key={index}>
                    <label className="dt-field"><span className="dt-field__label">Von</span>
                      <input className="dt-input" type="number" min={0} required value={tier.ageFrom}
                        onChange={(event) => updateTier(index, 'ageFrom', event.target.value)} />
                    </label>
                    <label className="dt-field"><span className="dt-field__label">Bis</span>
                      <input className="dt-input" type="number" min={0} value={tier.ageTo} placeholder="offen"
                        onChange={(event) => updateTier(index, 'ageTo', event.target.value)} />
                    </label>
                    {tiers.length > 1 && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setTiers((current) => current.filter((_, tierIndex) => tierIndex !== index))}>Entfernen</button>}
                  </div>)}
                  <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setTiers((current) => [...current, { ageFrom: '', ageTo: '' }])}>Altersstufe hinzufügen</button>
                </fieldset>
                <div className="admin-form-actions">
                  <button className="dt-btn dt-btn--primary" type="submit" disabled={working}>{working ? 'Speichert' : editingTemplateId ? 'Vorlage speichern' : 'Vorlage anlegen'}</button>
                  {editingTemplateId && <button className="dt-btn dt-btn--secondary" type="button" onClick={resetTemplateForm}>Abbrechen</button>}
                </div>
              </form> : <p className="dt-muted">Das Pflegen von Statistikvorlagen erfordert Mitgliederschreibrecht.</p>}
              <h3>Gespeicherte Vorlagen</h3>
              {templates.length === 0 ? <p className="dt-muted">Keine Statistikvorlagen vorhanden.</p> : <ul className="statistics-list">
                {templates.map((template) => <li key={template.templateId}>
                  <div><strong>{template.name}</strong>
                    <span className="dt-muted"> · {methodLabels[template.calculationMethod] ?? template.calculationMethod}
                      {template.includeGenderBreakdown ? ' · mit Geschlecht' : ''}</span>
                    <span className="dt-muted"> · {template.ageTiers.map((tier) => tier.label).join(', ')}</span>
                  </div>
                  {canWrite && <div className="admin-form-actions">
                    <button className="dt-btn dt-btn--secondary" type="button" onClick={() => editTemplate(template)}>Bearbeiten</button>
                    <button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setConfirmDelete({ kind: 'template', id: template.templateId, name: template.name }) }}>Löschen</button>
                  </div>}
                </li>)}
              </ul>}
            </section>

            <section className="dt-card" aria-label="Statistik ausführen">
              <h2>Statistik ausführen<span className="dt-dot">.</span></h2>
              {!canWrite ? <p className="dt-muted">Das Ausführen erfordert Mitgliederschreibrecht.</p> : <form className="dt-form" onSubmit={(event) => void executeEvaluation(event)}>
                <label className="dt-field"><span className="dt-field__label">Vorlage</span>
                  <select className="dt-select" required value={executeTemplateId} onChange={(event) => setExecuteTemplateId(event.target.value)}>
                    <option value="">Vorlage auswählen</option>
                    {templates.map((template) => <option key={template.templateId} value={template.templateId}>{template.name}</option>)}
                  </select>
                </label>
                <label className="dt-field"><span className="dt-field__label">Stichtag</span>
                  <input className="dt-input" type="date" required max={localToday()} value={cutoffDate} onChange={(event) => setCutoffDate(event.target.value)} />
                </label>
                <label className="dt-field"><span className="dt-field__label">Umfang</span>
                  <select className="dt-select" value={scope} onChange={(event) => setScope(event.target.value as 'Club' | 'Groups')}>
                    <option value="Club">Gesamtverein</option>
                    <option value="Groups">Ausgewählte Gruppen</option>
                  </select>
                </label>
                {scope === 'Groups' && <fieldset className="statistics-group-picker">
                  <legend>Gruppen auswählen</legend>
                  {groups.length === 0 ? <p className="dt-muted">Keine Gruppen vorhanden.</p> : groups.map((group) => <label className="dt-check" key={group.groupId}>
                    <input type="checkbox" checked={selectedGroupIds.includes(group.groupId)} onChange={() => toggleGroup(group.groupId)} />
                    {group.name}{!group.isActive ? ' (inaktiv)' : ''}{group.isDeleted ? ' (Papierkorb)' : ''}
                  </label>)}
                </fieldset>}
                <button className="dt-btn dt-btn--primary" type="submit" disabled={working || templates.length === 0}>{working ? 'Berechnet' : 'Auswertung erstellen'}</button>
              </form>}
            </section>
          </div>

          <section className="dt-tablecard" aria-label="Gespeicherte Auswertungen">
            <div className="dt-tablecard__head"><span>Gespeicherte Auswertungen</span><span>{evaluations.length} Auswertungen</span></div>
            <div className="dt-table-scroll">
              <table className="dt-table">
                <thead><tr><th scope="col">Vorlage</th><th scope="col">Stichtag</th><th scope="col">Erstellt</th><th scope="col">Umfang</th><th scope="col">Personen</th><th scope="col">Firmen</th><th scope="col">Aktionen</th></tr></thead>
                <tbody>
                  {evaluations.map((evaluation) => <tr key={evaluation.evaluationId}>
                    <th scope="row">{evaluation.templateName}{!evaluation.templateId ? ' (Vorlage gelöscht)' : ''}</th>
                    <td>{displayDate(evaluation.cutoffDate)}</td>
                    <td>{displayDateTime(evaluation.createdAt)}</td>
                    <td>{evaluation.scope === 'Club' ? 'Gesamtverein' : evaluation.groups.map((group) => group.name).join(', ') || 'Gruppen'}</td>
                    <td className="dt-cell-mono">{formatNumber(evaluation.personTotal)}</td>
                    <td className="dt-cell-mono">{formatNumber(evaluation.companyCount)}</td>
                    <td><div className="admin-form-actions">
                      <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => void openEvaluation(evaluation.evaluationId)}>Anzeigen</button>
                      <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => void downloadCsv(evaluation)}>CSV exportieren</button>
                      {canWrite && <button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setConfirmDelete({ kind: 'evaluation', id: evaluation.evaluationId, name: evaluation.templateName }) }}>Löschen</button>}
                    </div></td>
                  </tr>)}
                  {evaluations.length === 0 && <tr><td colSpan={7}>Noch keine Auswertungen gespeichert.</td></tr>}
                </tbody>
              </table>
            </div>
          </section>

          {selectedEvaluation && <section aria-label="Ergebnis der Statistikauswertung" className="statistics-result">
            <div className="dt-card statistics-result__head">
              <h2>{selectedEvaluation.templateDefinition.name} · {displayDate(selectedEvaluation.cutoffDate)}<span className="dt-dot">.</span></h2>
              <dl className="member-profile-summary">
                <div><dt>Stichtag</dt><dd>{displayDate(selectedEvaluation.cutoffDate)}</dd></div>
                <div><dt>Erstellt</dt><dd>{displayDateTime(selectedEvaluation.createdAt)}</dd></div>
                <div><dt>Altersberechnung</dt><dd>{methodLabels[selectedEvaluation.templateDefinition.calculationMethod] ?? selectedEvaluation.templateDefinition.calculationMethod}</dd></div>
                <div><dt>Geschlechteraufschlüsselung</dt><dd>{selectedEvaluation.templateDefinition.includeGenderBreakdown ? 'Ja' : 'Nein'}</dd></div>
                <div><dt>Altersstufen</dt><dd>{selectedEvaluation.templateDefinition.ageTiers.map((tier) => tier.label).join(', ')}</dd></div>
                <div><dt>Umfang</dt><dd>{selectedEvaluation.scope === 'Club' ? 'Gesamtverein' : selectedEvaluation.groups.map((group) => group.name + (group.isDeleted ? ' (Papierkorb)' : '')).join(', ')}</dd></div>
              </dl>
              {selectedEvaluation.dataNotes.length > 0 && <ul className="statistics-notes" aria-label="Datenhinweise">
                {selectedEvaluation.dataNotes.map((note) => <li key={note}>{note}</li>)}
              </ul>}
            </div>
            {selectedEvaluation.result.groupResults.map((result) => renderScopeResult(result, result.groupId ?? result.name))}
            {renderScopeResult(selectedEvaluation.result.overall, 'overall')}
          </section>}
        </>}
      </div>
      {confirmDelete && <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) setConfirmDelete(null) }}>
        <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="statistics-delete-title">
          <header className="dt-modal__head">
            <div><p className="dt-kicker">Bestätigen</p><h2 id="statistics-delete-title">Löschen bestätigen<span className="dt-dot">.</span></h2></div>
            <button className="dt-modal__close" type="button" onClick={() => setConfirmDelete(null)}>Schließen</button>
          </header>
          <div className="dt-modal__body">
            {error && <p className="dt-error" role="alert">{error}</p>}
            <p>{confirmDelete.kind === 'template'
              ? `Möchten Sie die Statistikvorlage „${confirmDelete.name}“ löschen? Gespeicherte Auswertungen bleiben erhalten.`
              : `Möchten Sie die gespeicherte Auswertung „${confirmDelete.name}“ löschen?`}</p>
            <div className="dt-modal__foot">
              <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setConfirmDelete(null)} disabled={working}>Abbrechen</button>
              <button className="dt-btn dt-btn--danger" type="button" onClick={() => void deleteConfirmed()} disabled={working}>{working ? 'Wird gelöscht' : 'Löschen'}</button>
            </div>
          </div>
        </section>
      </div>}
    </main>
  </div>
}
