import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  Bar, BarChart, CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis,
} from 'recharts'
import AppSidebar from './AppSidebar'
import NavigationIcon from './NavigationIcon'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'
import { requestTypeLabels } from './memberRequestLabels'

type DashboardValue = { name: string; value: number | null }
type DashboardChange = { time: string; label: string }
type DashboardTask = { taskId: string; title: string; dueAt: string | null }
type DashboardEvent = { eventId: string; title: string; startsAt: string; locationName: string | null }
type DashboardMemberRequest = { memberRequestId: string; memberId: string; memberName: string; requestType: string; submittedAt: string }
type DashboardData = {
  asOf: string
  timeZone: string
  widgets: string[]
  defaults: string[]
  available: string[]
  errors: string[]
  activeMembers: number | null
  formerMembers: number | null
  upcomingEvents: number | null
  overdueTasks: number | null
  entries: number | null
  exits: number | null
  invitations: number | null
  issues: number | null
  openAdmissionRequests: number | null
  openMemberRequests: DashboardMemberRequest[] | null
  history: DashboardValue[] | null
  groups: DashboardValue[] | null
  contributions: DashboardValue[] | null
  changes: DashboardChange[] | null
  overdueTaskList: DashboardTask[] | null
  upcomingEventList: DashboardEvent[] | null
}

type DashboardPageProps = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canWriteMembers: boolean
  canReadMembers: boolean
  canReadAdministration: boolean
  canReadContacts: boolean
  canReadAudit: boolean
  permissions: string[]
  busy: boolean
  onLogout: () => void
  onNavigateMembers: (create?: boolean) => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateTasks: () => void
  onOpenTask: (taskId: string) => void
  onOpenEvent: (eventId: string) => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
}

const widgetLabels: Record<string, string> = {
  activeMembers: 'Mitglieder',
  entries: 'Neueintritte',
  exits: 'Austritte',
  history: 'Mitgliederentwicklung',
  groups: 'Abteilungen',
  changes: 'Aktuelle Änderungen',
  attention: 'Handlungsbedarf',
  formerMembers: 'Ehemalige Mitglieder',
  upcomingEvents: 'Anstehende Termine',
  overdueTasks: 'Überfällige Aufgaben',
  contributions: 'Beiträge',
}
const statWidgets = new Set(['activeMembers', 'entries', 'exits', 'formerMembers'])

/** Formatiert eine Zahl gemäß deutscher Schreibweise. */
function formatNumber(value: number | null | undefined) {
  return value == null ? '–' : new Intl.NumberFormat('de-DE').format(value)
}

/** Formatiert ein reines Datum ohne Zeitzonenverschiebung als deutsches Datum. */
function formatDate(value: string | null) {
  if (!value) return 'Keine Fälligkeit'
  const [year, month, day] = value.split('-')
  return year && month && day ? `${day}.${month}.${year}` : value
}

/** Lädt die freigegebenen Dashboard-Daten ohne veraltete Werte bei einem Fehler stehen zu lassen. */
async function loadDashboard() {
  const response = await fetch('/api/dashboard', { cache: 'no-store' })
  if (!response.ok) throw new Error('Die Dashboard-Daten konnten nicht geladen werden.')
  return await response.json() as DashboardData
}

/** Zeigt die persönliche Vereinsübersicht mit Kennzahlen, Diagrammen und Handlungsbedarf. */
export default function DashboardPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canWriteMembers, canReadMembers,
  canReadAudit, permissions, busy, onLogout, onNavigateMembers, onNavigateContacts, onNavigateCommunication,
  onNavigateEvents, onNavigateMeetings, onNavigateTasks, onOpenTask, onOpenEvent, onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: DashboardPageProps) {
  const [data, setData] = useState<DashboardData | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [customizing, setCustomizing] = useState(false)
  const [draftOrder, setDraftOrder] = useState<string[]>([])
  const [enabled, setEnabled] = useState<string[]>([])
  const [saving, setSaving] = useState(false)
  const [customError, setCustomError] = useState('')

  /** Ruft den aktuellen Datenstand ab und meldet Abruffehler sichtbar. */
  const refresh = useCallback(async (showLoading = true) => {
    if (showLoading) setLoading(true)
    setError('')
    try {
      setData(await loadDashboard())
    } catch (cause) {
      setData(null)
      setError(cause instanceof Error ? cause.message : 'Die Dashboard-Daten konnten nicht geladen werden.')
    } finally {
      if (showLoading) setLoading(false)
    }
  }, [])

  useEffect(() => {
    let active = true
    loadDashboard().then((result) => { if (active) setData(result) })
      .catch((cause: unknown) => { if (active) setError(cause instanceof Error ? cause.message : 'Die Dashboard-Daten konnten nicht geladen werden.') })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [])

  const formatTime = (value: string) => {
    try {
      return new Intl.DateTimeFormat('de-DE', {
        dateStyle: 'medium', timeStyle: 'short', timeZone: data?.timeZone,
      }).format(new Date(value))
    } catch {
      return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
    }
  }

  /** Öffnet die Widget-Auswahl mit allen aktuell berechtigten Bausteinen. */
  function openCustomize() {
    if (!data) return
    const order = [...data.widgets, ...data.available.filter((key) => !data.widgets.includes(key))]
    setDraftOrder(order)
    setEnabled(data.widgets)
    setCustomError('')
    setCustomizing(true)
  }

  /** Speichert die persönliche Auswahl und Reihenfolge. */
  async function saveWidgets(next: string[]) {
    setSaving(true)
    setCustomError('')
    try {
      const response = await fetch('/api/dashboard/preferences', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ widgets: next }),
      })
      if (!response.ok) throw new Error('Die Dashboard-Einstellungen konnten nicht gespeichert werden.')
      setCustomizing(false)
      await refresh()
    } catch (cause) {
      setCustomError(cause instanceof Error ? cause.message : 'Die Dashboard-Einstellungen konnten nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Verschiebt ein Widget in der Entwurfsreihenfolge um eine Position. */
  function moveWidget(index: number, offset: number) {
    const target = index + offset
    if (target < 0 || target >= draftOrder.length) return
    setDraftOrder((current) => {
      const next = [...current]
      ;[next[index], next[target]] = [next[target], next[index]]
      return next
    })
  }

  const monthLabel = data ? new Intl.DateTimeFormat('de-DE', { month: 'long', year: 'numeric', timeZone: data.timeZone }).format(new Date(data.asOf)) : ''
  const previousMonth = data?.history && data.history.length > 1 ? data.history[data.history.length - 2]?.value : null
  const memberDifference = data?.activeMembers != null && previousMonth != null
    ? data.activeMembers - previousMonth
    : null

  const visibleWidgets = useMemo(() => data?.widgets ?? [], [data?.widgets])
  const hasErrors = (key: string) => Boolean(data?.errors.includes(key))

  /** Zeigt einen fehlgeschlagenen Widget-Abruf mit eigener Wiederholungsmöglichkeit. */
  function widgetError(key: string) {
    return <div className="dashboard-widget-error" role="alert">
      <p>Die Daten konnten nicht geladen werden.</p>
      {hasErrors(key) && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void refresh()}>Erneut versuchen</button>}
    </div>
  }

  /** Rendert die drei Standardkennzahlen mit Kontext und Vergleich. */
  function renderStat(key: string) {
    if (key === 'activeMembers') {
      const differenceText = memberDifference == null ? 'Kein Vergleich verfügbar'
        : memberDifference > 0 ? `+${formatNumber(memberDifference)} gegenüber Vormonat`
          : memberDifference < 0 ? `${formatNumber(memberDifference)} gegenüber Vormonat` : '0 gegenüber Vormonat'
      return <section className="dt-card dt-stat" key={key}>
        <p className="dt-stat__label">Mitglieder</p>
        <p className="dt-stat__value">{formatNumber(data?.activeMembers)}</p>
        <p className="dt-stat__sub">{differenceText}</p>
      </section>
    }
    if (key === 'entries') {
      return <section className="dt-card dt-stat" key={key}>
        <p className="dt-stat__label">Neueintritte</p>
        <p className="dt-stat__value">{formatNumber(data?.entries)}</p>
        <p className="dt-stat__sub">{monthLabel}</p>
      </section>
    }
    if (key === 'exits') {
      return <section className="dt-card dt-stat" key={key}>
        <p className="dt-stat__label">Austritte</p>
        <p className="dt-stat__value">{formatNumber(data?.exits)}</p>
        <p className="dt-stat__sub">{monthLabel}</p>
      </section>
    }
    const labels: Record<string, [string, number | null | undefined]> = {
      formerMembers: ['Ehemalige Mitglieder', data?.formerMembers],
    }
    const [label, value] = labels[key] ?? [widgetLabels[key], null]
    return <section className="dt-card dt-stat" key={key}>
      <p className="dt-stat__label">{label}</p>
      <p className="dt-stat__value">{formatNumber(value)}</p>
      <p className="dt-stat__sub">Aktueller Stand</p>
    </section>
  }

  /** Zeigt eine Zeitreihe als Liniendiagramm und zusätzlich als zugängliche Werteliste. */
  function renderHistory() {
    const rows = (data?.history ?? []).map((item) => ({ name: item.name, value: item.value }))
    const hasValues = rows.some((item) => item.value != null)
    return <section className="dt-card dashboard-chart" key="history">
      <h2>Mitgliederentwicklung</h2>
      {!hasValues ? <p className="dt-muted">Keine Entwicklungsdaten verfügbar.</p> : <>
        <div className="dashboard-chart__canvas" aria-hidden="true">
          <ResponsiveContainer width="100%" height={230}>
            <LineChart data={rows} margin={{ top: 8, right: 12, bottom: 0, left: -18 }}>
              <CartesianGrid stroke="#e0e0e0" vertical={false} />
              <XAxis dataKey="name" tick={{ fontSize: 11, fill: '#555555' }} interval="preserveStartEnd" />
              <YAxis tick={{ fontSize: 11, fill: '#555555' }} allowDecimals={false} />
              <Tooltip contentStyle={{ borderRadius: 6, border: '1px solid #e0e0e0', boxShadow: 'none' }} />
              <Line type="monotone" dataKey="value" name="Aktive Mitglieder" stroke="#7cb342" strokeWidth={2} dot={{ r: 2 }} connectNulls={false} isAnimationActive={false} />
            </LineChart>
          </ResponsiveContainer>
        </div>
        <ul className="dashboard-data-list" aria-label="Aktive Mitglieder je Monat">
          {rows.map((row) => <li key={row.name}><span>{row.name}</span><span className="dt-cell-mono">{row.value == null ? '–' : formatNumber(row.value)}</span></li>)}
        </ul>
      </>}
    </section>
  }

  /** Zeigt Gruppen- oder Beitragszuordnungen als horizontales Balkendiagramm mit zugänglicher Werteliste. */
  function renderGroups(key: 'groups' | 'contributions') {
    const source = key === 'groups' ? data?.groups : data?.contributions
    const title = key === 'groups' ? 'Abteilungen' : 'Beiträge'
    const rows = (source ?? []).map((item) => ({ name: item.name, value: item.value ?? 0 }))
    const total = rows.reduce((sum, row) => sum + row.value, 0)
    return <section className="dt-card dashboard-chart" key={key}>
      <h2>{title}</h2>
      {rows.length === 0 || total === 0 ? <p className="dt-muted">{key === 'groups' ? 'Keine Gruppenzuordnungen vorhanden.' : 'Keine Beitragszuordnungen vorhanden.'}</p> : <>
        <p className="dt-muted dashboard-chart__note">
          {key === 'groups' ? 'Aktive Mitglieder je Gruppe' : 'Aktive Zuordnungen je Beitragsgruppe'}
        </p>
        <div className="dashboard-bars" aria-hidden="true">
          <ResponsiveContainer width="100%" height={Math.max(220, rows.length * 34 + 40)}>
            <BarChart data={rows} layout="vertical" margin={{ top: 4, right: 24, bottom: 4, left: 8 }}>
              <CartesianGrid stroke="#e0e0e0" horizontal={false} />
              <XAxis type="number" allowDecimals={false} tick={{ fontSize: 11, fill: '#555555' }} />
              <YAxis type="category" dataKey="name" width={140} tick={{ fontSize: 11, fill: '#555555' }} />
              <Tooltip contentStyle={{ borderRadius: 6, border: '1px solid #e0e0e0', boxShadow: 'none' }} />
              <Bar dataKey="value" name={key === 'groups' ? 'Aktive Mitglieder' : 'Aktive Zuordnungen'} fill="#7cb342" radius={[0, 4, 4, 0]} barSize={16} isAnimationActive={false} />
            </BarChart>
          </ResponsiveContainer>
        </div>
        <ul className="dashboard-data-list" aria-label={`${title} mit Anzahl`}>
          {rows.map((row) => <li key={row.name}><span>{row.name}</span><span className="dt-cell-mono">{formatNumber(row.value)}</span></li>)}
        </ul>
      </>}
    </section>
  }

  /** Zeigt überfällige Aufgaben mit direkter Navigation zur einzelnen Aufgabe und zur Aufgabenliste. */
  function renderOverdueTasks() {
    const items = data?.overdueTaskList ?? []
    return <section className="dt-card dashboard-list dashboard-agenda-card" key="overdueTasks">
      <h2>Überfällige Aufgaben</h2>
      <p className="dashboard-widget-count"><strong>{formatNumber(data?.overdueTasks)}</strong> überfällig</p>
      {items.length === 0 ? <p className="dt-muted">Keine überfälligen Aufgaben.</p> : <ul className="dashboard-agenda" aria-label="Überfällige Aufgaben">
        {items.map((item) => <li key={item.taskId}>
          <button className="dashboard-agenda__item" type="button" onClick={() => onOpenTask(item.taskId)}>
            <span>{item.title}</span>
            <time className="dt-cell-mono" dateTime={item.dueAt ?? undefined}>{formatDate(item.dueAt)}</time>
          </button>
        </li>)}
      </ul>}
      <button className="dt-btn dt-btn--secondary" type="button" onClick={onNavigateTasks}>Aufgaben öffnen</button>
    </section>
  }

  /** Zeigt anstehende Termine mit direkter Navigation zum einzelnen Termin und zur Terminliste. */
  function renderUpcomingEvents() {
    const items = data?.upcomingEventList ?? []
    return <section className="dt-card dashboard-list dashboard-agenda-card" key="upcomingEvents">
      <h2>Anstehende Termine</h2>
      <p className="dashboard-widget-count"><strong>{formatNumber(data?.upcomingEvents)}</strong> anstehend</p>
      {items.length === 0 ? <p className="dt-muted">Keine anstehenden Termine.</p> : <ul className="dashboard-agenda" aria-label="Anstehende Termine">
        {items.map((item) => <li key={item.eventId}>
          <button className="dashboard-agenda__item" type="button" onClick={() => onOpenEvent(item.eventId)}>
            <span>{item.title}{item.locationName ? ` · ${item.locationName}` : ''}</span>
            <time className="dt-cell-mono" dateTime={item.startsAt}>{formatTime(item.startsAt)}</time>
          </button>
        </li>)}
      </ul>}
      <button className="dt-btn dt-btn--secondary" type="button" onClick={onNavigateEvents}>Termine öffnen</button>
    </section>
  }

  /** Zeigt die jüngsten Änderungen ohne Feldwerte mit Verweis auf das vollständige Protokoll. */
  function renderChanges() {
    const changes = data?.changes ?? []
    return <section className="dt-card dashboard-list" key="changes">
      <h2>Aktuelle Änderungen</h2>
      {changes.length === 0 ? <p className="dt-muted">Keine aktuellen Änderungen vorhanden.</p> : <ul className="dashboard-changes">
        {changes.map((change, index) => <li key={`${change.time}-${index}`}><span>{change.label}</span><time className="dt-cell-mono" dateTime={change.time}>{formatTime(change.time)}</time></li>)}
      </ul>}
      {canReadAudit && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onNavigateAdministration('audit')}>Änderungsprotokoll öffnen</button>}
    </section>
  }

  /** Zeigt Aufnahme- und Mitgliedsanträge, Datenqualitätsbefunde und Einladungen mit direkten Arbeitsverweisen. */
  function renderAttention() {
    const issues = data?.issues
    const invitations = data?.invitations
    const hasIssues = canReadMembers && issues != null
    const hasInvitations = invitations != null
    const requests = canReadMembers ? data?.openMemberRequests : null
    const admissions = canReadMembers ? data?.openAdmissionRequests : null
    const hasOpenAdmissions = admissions != null && admissions > 0
    if (!hasIssues && !hasInvitations && !requests && admissions == null) return null
    const allZero = (!hasIssues || issues === 0) && (!hasInvitations || invitations === 0) && !requests?.length && !hasOpenAdmissions
    return <section className="dt-card dashboard-list" key="attention">
      <h2>Handlungsbedarf</h2>
      {allZero ? <p className="dt-muted">Keine offenen Vorgänge.</p> : <>
        {hasOpenAdmissions && <div className="dashboard-attention">
          <p>Offene Aufnahmeanträge: <strong>{formatNumber(admissions)}</strong></p>
          <a className="dt-btn dt-btn--secondary" href="/?bereich=mitglieder&amp;mitgliederabschnitt=admissions">Aufnahmen öffnen</a>
        </div>}
        {!!requests?.length && <section aria-labelledby="dashboard-open-requests">
          <h3 id="dashboard-open-requests">Offene Mitgliedsanträge: {formatNumber(requests.length)}</h3>
          <ul className="dashboard-agenda dashboard-requests">
            {requests.map((request) => <li key={request.memberRequestId}>
              <a className="dashboard-agenda__item" href={`/?${new URLSearchParams({ bereich: 'mitglieder', mitglied: request.memberId, antrag: request.memberRequestId })}`}>
                <NavigationIcon name="audit" />
                <span><strong>{request.memberName}</strong> · {requestTypeLabels[request.requestType] ?? request.requestType}</span>
                <time className="dt-cell-mono" dateTime={request.submittedAt}>{formatTime(request.submittedAt)}</time>
              </a>
            </li>)}
          </ul>
        </section>}
        {hasIssues && <div className="dashboard-attention">
          <p><strong>{formatNumber(issues)}</strong> offene Datenqualitätsbefunde</p>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onNavigateAdministration('quality')}>Daten prüfen</button>
        </div>}
        {hasInvitations && <div className="dashboard-attention">
          <p><strong>{formatNumber(invitations)}</strong> offene Einladungen</p>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onNavigateAdministration('administrators')}>Einladungen prüfen</button>
        </div>}
      </>}
    </section>
  }

  /** Rendert ein einzelnes Widget gemäß seiner Datenart und seines Fehlerzustands. */
  function renderWidget(key: string) {
    if (hasErrors(key)) return <section className="dt-card dashboard-widget-error-card" key={key}><h2>{widgetLabels[key] ?? key}</h2>{widgetError(key)}</section>
    if (key === 'overdueTasks') return renderOverdueTasks()
    if (key === 'upcomingEvents') return renderUpcomingEvents()
    if (statWidgets.has(key)) return renderStat(key)
    if (key === 'history') return renderHistory()
    if (key === 'groups' || key === 'contributions') return renderGroups(key)
    if (key === 'changes') return renderChanges()
    if (key === 'attention') return renderAttention()
    return null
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
      dashboard
      onNavigateMembers={() => onNavigateMembers()}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateTasks={onNavigateTasks}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div>
          <p className="dt-kicker">Übersicht</p>
          <h1>Willkommen beim {organizationName}<span className="dt-dot">.</span></h1>
        </div>
        {canWriteMembers && <button className="dt-btn dt-btn--primary" type="button" onClick={() => onNavigateMembers(true)}>Mitglied anlegen</button>}
      </header>
      <div className="dt-content">
        <div className="dashboard-toolbar">
          <div>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={openCustomize} disabled={!data}>Dashboard anpassen</button>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void refresh()} disabled={loading}>{loading ? 'Aktualisiere' : 'Aktualisieren'}</button>
          </div>
          {data && <p className="dt-muted dashboard-asof">Datenstand: {formatTime(data.asOf)}</p>}
        </div>
        {loading && !data && <p role="status">Dashboard wird geladen.</p>}
        {error && <div className="dt-card dashboard-error" role="alert">
          <p>{error}</p>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void refresh()}>Erneut versuchen</button>
        </div>}
        {data && !error && <>
          {data.widgets.length === 0 && <div className="dt-card dashboard-empty">
            <p>{data.available.length === 0 ? 'Für dieses Konto sind keine Dashboard-Inhalte verfügbar.' : 'Alle Widgets sind ausgeblendet. Über „Dashboard anpassen“ können Sie Inhalte einblenden.'}</p>
          </div>}
          <div className="dashboard-grid">{visibleWidgets.map((key) => renderWidget(key))}</div>
          {visibleWidgets.includes('attention') && data.errors.length > 0 && !visibleWidgets.some((key) => hasErrors(key)) && <p role="alert" className="dt-error">Einige Dashboard-Daten konnten nicht geladen werden.</p>}
        </>}
      </div>
    </main>
    {customizing && <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) setCustomizing(false) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="dashboard-customize-title">
        <header className="dt-modal__head">
          <div><p className="dt-kicker">Übersicht</p><h2 id="dashboard-customize-title">Dashboard anpassen<span className="dt-dot">.</span></h2></div>
          <button className="dt-modal__close" type="button" aria-label="Dialog schließen" onClick={() => setCustomizing(false)}>Schließen</button>
        </header>
        <div className="dt-modal__body">
          <p className="dt-muted">Wählen Sie sichtbare Widgets und ihre Reihenfolge.</p>
          {draftOrder.length === 0 && <p className="dt-muted">Für dieses Konto sind keine Dashboard-Inhalte verfügbar.</p>}
          <ul className="dashboard-customize-list">
            {draftOrder.map((key, index) => <li key={key}>
              <label className="dt-check"><input type="checkbox" checked={enabled.includes(key)} onChange={(event) => setEnabled((current) => event.target.checked ? [...current, key] : current.filter((item) => item !== key))} />{widgetLabels[key] ?? key}</label>
              <span className="dashboard-customize-arrows">
                <button className="dt-iconbtn" type="button" aria-label={`${widgetLabels[key] ?? key} nach oben`} disabled={index === 0} onClick={() => moveWidget(index, -1)}><NavigationIcon name="asc" /></button>
                <button className="dt-iconbtn" type="button" aria-label={`${widgetLabels[key] ?? key} nach unten`} disabled={index === draftOrder.length - 1} onClick={() => moveWidget(index, 1)}><NavigationIcon name="desc" /></button>
              </span>
            </li>)}
          </ul>
          {customError && <p className="dt-error" role="alert">{customError}</p>}
        </div>
        <div className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" disabled={saving || !data} onClick={() => void saveWidgets(data?.defaults ?? [])}>Standard wiederherstellen</button>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setCustomizing(false)}>Abbrechen</button>
          <button className="dt-btn dt-btn--primary" type="button" disabled={saving} onClick={() => void saveWidgets(draftOrder.filter((key) => enabled.includes(key)))}>{saving ? 'Speichern läuft' : 'Speichern'}</button>
        </div>
      </section>
    </div>}
  </div>
}
