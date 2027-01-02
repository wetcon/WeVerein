import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import './App.css'
import AdministrationPage from './AdministrationPage'
import AppVersion from './AppVersion'
import type { AdministrationSection } from './AdministrationNavigation'
import BlsvAssignmentPage from './BlsvAssignmentPage'
import MemberStatisticsPage from './MemberStatisticsPage'
import MembersPage from './MembersPage'
import ContactsPage from './ContactsPage'
import EmailCommunicationPage from './EmailCommunicationPage'
import type { CommunicationSection } from './CommunicationNavigation'
import ContributionsPage from './ContributionsPage'
import ContributionRunsPage from './ContributionRunsPage'
import HonorsPage from './HonorsPage'
import DashboardPage from './DashboardPage'
import EventsPage from './EventsPage'
import GroupsPage from './GroupsPage'
import MeetingsPage from './MeetingsPage'
import PollsPage from './PollsPage'
import VideoMeetingsPage from './VideoMeetingsPage'
import ChatAdminPage from './ChatAdminPage'
import TasksPage from './TasksPage'
import FilesPage from './FilesPage'
import EventEmailLogsPage from './EventEmailLogsPage'
import IntegrationsPage from './IntegrationsPage'
import type { IntegrationSection } from './IntegrationsNavigation'
import PublicAdmissionPage from './PublicAdmissionPage'
import CoursesPage from './CoursesPage'
import PublicCoursesPage from './PublicCoursesPage'
import LoginOrganization from './LoginOrganization'
import PasswordReset from './PasswordReset'
import { MemberPortal } from './MemberAccess'
import MembershipCardVerificationPage from './MembershipCard'
import AppHeader from './AppHeader'
import BrandWordmark from './BrandWordmark'

type Session = {
  email: string
  permissions: string[]
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
}
type View =
  | { kind: 'loading' }
  | { kind: 'signedOut' }
  | { kind: 'signedIn'; session: Session }
  | { kind: 'error' }
type ActivePage = 'dashboard' | 'members' | 'administration' | 'contacts' | 'communications' | 'events' | 'eventEmailLogs' | 'meetings' | 'polls' | 'videoMeetings' | 'tasks' | 'chat' | 'files' | 'integrations' | 'contributions' | 'contributionRuns' | 'honors' | 'groups' | 'courses' | 'associations' | 'statistics'

/** Ermittelt die aktuelle Hauptseite aus dem Bereichsparameter der URL. */
function pageFromLocation(): ActivePage {
  const target = new URLSearchParams(window.location.search).get('bereich')
  return target === 'mitglieder' || target === 'members' ? 'members'
    : target === 'administration' ? 'administration'
      : target === 'adressen' || target === 'contacts' ? 'contacts'
        : target === 'kommunikation' || target === 'communications' ? 'communications'
          : target === 'termine' || target === 'events' ? 'events'
            : target === 'termin-email-logs' || target === 'event-email-logs' ? 'eventEmailLogs'
            : target === 'sitzungen' || target === 'meetings' ? 'meetings'
              : target === 'abstimmungen' || target === 'polls' ? 'polls'
                : target === 'videomeeting' || target === 'video-meetings' || target === 'videoMeetings' ? 'videoMeetings'
                  : target === 'chat' ? 'chat'
              : target === 'aufgaben' || target === 'tasks' ? 'tasks'
                : target === 'dateien' || target === 'files' ? 'files'
              : target === 'online-aufnahme' || target === 'integrationen' || target === 'integrations' ? 'integrations'
          : target === 'beitraege' || target === 'contributions' ? 'contributions'
            : target === 'sepa-laeufe' || target === 'contribution-runs' ? 'contributionRuns'
              : target === 'ehrungen' || target === 'honors' ? 'honors'
              : target === 'kurse' || target === 'courses' ? 'courses'
              : target === 'verbaende' || target === 'associations' ? 'associations'
              : target === 'mitgliederstatistiken' || target === 'statistics' ? 'statistics'
              : target === 'gruppen' || target === 'groups' ? 'groups' : 'dashboard'
}

/** Liest den angefragten Kommunikationsabschnitt aus der URL. */
function communicationSectionFromLocation(): CommunicationSection {
  const value = new URLSearchParams(window.location.search).get('abschnitt')
  return value === 'templates' || value === 'automations' || value === 'emailLogs' ? value : 'campaigns'
}

/** Liest den angefragten Abschnitt der Online-Aufnahme aus der URL. */
function integrationSectionFromLocation(): IntegrationSection {
  const value = new URLSearchParams(window.location.search).get('abschnitt')
  return value === 'emailLogs' ? value : 'admissionForm'
}

/** Lädt das organisationsgebundene Logo der angemeldeten Sitzung. */
async function loadOrganizationLogo(): Promise<{ url: string | null; error: string }> {
  try {
    const response = await fetch('/api/organization/logo', { cache: 'no-store' })
    if (response.status === 204) return { url: null, error: '' }
    if (!response.ok) throw new Error(`Logoabruf fehlgeschlagen (${response.status}).`)
    const image = await response.blob()
    if (!image.type.startsWith('image/')) throw new Error('Die Logoantwort ist kein Bild.')
    return { url: URL.createObjectURL(image), error: '' }
  } catch {
    return { url: null, error: 'Das Vereinslogo konnte nicht geladen werden.' }
  }
}

async function readApiError(response: Response) {
  const fallback = `Die Anfrage ist fehlgeschlagen (${response.status}).`
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') {
      return body.title
    }
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length > 0) return String(errors[0])
    }
  } catch {
    return fallback
  }
  return fallback
}

function AdministrationPasswordResetPage({ token, requested }: { token: string | null; requested: boolean }) {
  return <main className="dt-centered">
    <section className="dt-card dt-access-card" aria-labelledby="password-reset-title">
      <PasswordReset area="administration" token={token} requested={requested} onDone={() => window.location.assign('/')} />
      <AppVersion />
    </section>
  </main>
}

function InvitationAcceptancePage({ token }: { token: string }) {
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [error, setError] = useState('')
  const [accepted, setAccepted] = useState(false)
  const [busy, setBusy] = useState(false)

  async function acceptInvitation(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    if (password !== confirmation) {
      setError('Die Passwörter stimmen nicht überein.')
      return
    }
    setBusy(true)
    try {
      const response = await fetch('/api/administrators/invitations/accept', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ token, password }),
      })
      if (response.status === 404) throw new Error('Die Einladung ist ungültig oder abgelaufen.')
      if (!response.ok) throw new Error(await readApiError(response))
      setAccepted(true)
      setPassword('')
      setConfirmation('')
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Die Einladung konnte nicht angenommen werden.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <main className="dt-centered">
      <section className="dt-card dt-access-card" aria-labelledby="invitation-title">
        <p className="dt-brand"><BrandWordmark /></p>
        <p className="dt-kicker">Administration</p>
        <h1 id="invitation-title">{accepted ? 'Konto aktiviert' : 'Einladung annehmen'}<span className="dt-dot">.</span></h1>
        {accepted
          ? <><p>Ihr Administrationskonto ist aktiv. Sie können sich jetzt anmelden.</p><a className="dt-btn dt-btn--primary" href="/">Zur Anmeldung</a></>
          : <form className="dt-form" onSubmit={acceptInvitation}>
            <p>Legen Sie ein Passwort für Ihr Administrationskonto fest.</p>
            <label className="dt-field"><span className="dt-field__label">Passwort</span><input className="dt-input" type="password" autoComplete="new-password" minLength={12} required value={password} onChange={(event) => setPassword(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Passwort bestätigen</span><input className="dt-input" type="password" autoComplete="new-password" minLength={12} required value={confirmation} onChange={(event) => setConfirmation(event.target.value)} /></label>
            {error && <p className="dt-error" role="alert">{error}</p>}
            <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}>{busy ? 'Konto wird aktiviert' : 'Einladung annehmen'}</button>
          </form>}
      </section>
    </main>
  )
}

/** Prüft die Administrationssitzung und lädt deren Vereinskennung. */
async function loadSession(): Promise<View> {
  const response = await fetch('/api/auth/session', { cache: 'no-store' })
  if (response.status === 401) return { kind: 'signedOut' }
  if (response.status === 403) {
    const logout = await fetch('/api/auth/logout', { method: 'POST' })
    if (!logout.ok && logout.status !== 401) throw new Error('Sitzung konnte nicht beendet werden.')
    return { kind: 'signedOut' }
  }
  if (!response.ok) throw new Error('Sitzung konnte nicht geprüft werden.')
  const session: unknown = await response.json()
  if (!session ||
      typeof session !== 'object' ||
      !('email' in session) ||
      typeof session.email !== 'string' ||
      !('permissions' in session) ||
      !Array.isArray(session.permissions) ||
      !session.permissions.every((permission) => typeof permission === 'string') ||
      !('organizationName' in session) ||
      typeof session.organizationName !== 'string') {
    throw new Error('Ungültige Sitzungsantwort.')
  }
  const logo = await loadOrganizationLogo()
  return {
    kind: 'signedIn',
    session: {
      email: session.email,
      permissions: session.permissions,
      organizationName: session.organizationName,
      organizationLogoUrl: logo.url,
      organizationLogoError: logo.error,
    },
  }
}

/** Stellt die Anmeldung und Navigation der Vereinsverwaltung bereit. */
function AdministrationApp() {
  const [view, setView] = useState<View>({ kind: 'loading' })
  const [activePage, setActivePage] = useState<ActivePage>(pageFromLocation)
  const [initialMemberId, setInitialMemberId] = useState<string | null>(() =>
    new URLSearchParams(window.location.search).get('mitglied'))
  const [initialTaskId, setInitialTaskId] = useState<string | null>(() =>
    new URLSearchParams(window.location.search).get('aufgabe'))
  const [initialEventId, setInitialEventId] = useState<string | null>(() =>
    new URLSearchParams(window.location.search).get('termin'))
  const [initialMeetingId, setInitialMeetingId] = useState<string | null>(() =>
    new URLSearchParams(window.location.search).get('sitzung'))
  const [createMemberOnOpen, setCreateMemberOnOpen] = useState(false)
  const [communicationSection, setCommunicationSection] = useState<CommunicationSection>(communicationSectionFromLocation)
  const [initialCampaignMemberIds, setInitialCampaignMemberIds] = useState<string[] | null>(null)
  const [integrationSection, setIntegrationSection] = useState<IntegrationSection>(integrationSectionFromLocation)
  const [initialAdminSection, setInitialAdminSection] = useState<AdministrationSection | undefined>(undefined)
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [rememberMe, setRememberMe] = useState(false)
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => () => {
    if (view.kind === 'signedIn' && view.session.organizationLogoUrl) {
      URL.revokeObjectURL(view.session.organizationLogoUrl)
    }
  }, [view])

  useEffect(() => {
    const syncFromLocation = () => {
      setActivePage(pageFromLocation())
      setInitialMemberId(new URLSearchParams(window.location.search).get('mitglied'))
      setInitialTaskId(new URLSearchParams(window.location.search).get('aufgabe'))
      setInitialEventId(new URLSearchParams(window.location.search).get('termin'))
      setInitialMeetingId(new URLSearchParams(window.location.search).get('sitzung'))
      setCommunicationSection(communicationSectionFromLocation())
      setInitialCampaignMemberIds(null)
      setIntegrationSection(integrationSectionFromLocation())
      setCreateMemberOnOpen(false)
      setInitialAdminSection(undefined)
    }
    window.addEventListener('popstate', syncFromLocation)
    return () => window.removeEventListener('popstate', syncFromLocation)
  }, [])

  useEffect(() => {
    let active = true
    loadSession()
      .then((result) => {
        if (active) {
          setView(result)
        } else if (result.kind === 'signedIn' && result.session.organizationLogoUrl) {
          URL.revokeObjectURL(result.session.organizationLogoUrl)
        }
      })
      .catch(() => { if (active) setView({ kind: 'error' }) })
    return () => { active = false }
  }, [])

  async function retrySession() {
    setView({ kind: 'loading' })
    try {
      setView(await loadSession())
    } catch {
      setView({ kind: 'error' })
    }
  }

  /** Lädt nach einer Logoänderung das aktuelle Bild der Sitzung neu. */
  async function reloadOrganizationLogo() {
    const logo = await loadOrganizationLogo()
    setView((current) => {
      if (current.kind !== 'signedIn') {
        if (logo.url) URL.revokeObjectURL(logo.url)
        return current
      }
      return {
        ...current,
        session: {
          ...current.session,
          organizationLogoUrl: logo.url,
          organizationLogoError: logo.error,
        },
      }
    })
  }

  async function login(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setMessage('')
    try {
      const response = await fetch('/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, password, rememberMe }),
      })
      if (response.status === 401) {
        setMessage('Anmeldung fehlgeschlagen. Prüfen Sie Ihre Zugangsdaten.')
        return
      }
      if (!response.ok) throw new Error('Anmeldung fehlgeschlagen.')
      setPassword('')
      const session = await loadSession()
      if (session.kind !== 'signedIn') throw new Error('Sitzung konnte nicht hergestellt werden.')
      setView(session)
    } catch {
      setMessage('Die Anmeldung ist derzeit nicht möglich. Bitte versuchen Sie es erneut.')
    } finally {
      setBusy(false)
    }
  }

  async function logout() {
    setBusy(true)
    setMessage('')
    try {
      const response = await fetch('/api/auth/logout', { method: 'POST' })
      if (!response.ok && response.status !== 401) {
        throw new Error('Abmeldung fehlgeschlagen.')
      }
      setPassword('')
      setView({ kind: 'signedOut' })
    } catch {
      setMessage('Die Abmeldung ist derzeit nicht möglich. Bitte versuchen Sie es erneut.')
    } finally {
      setBusy(false)
    }
  }

  if (view.kind === 'loading') {
    return <main className="dt-centered"><p role="status">Sitzung wird geprüft.</p></main>
  }

  if (view.kind === 'error') {
    return (
      <main className="dt-centered">
        <section className="dt-card dt-access-card">
          <p className="dt-kicker">Verbindung</p>
          <h1>Verbindung nicht verfügbar<span className="dt-dot">.</span></h1>
          <p role="alert">Die Sitzung konnte nicht geprüft werden. Prüfen Sie die Verbindung und versuchen Sie es erneut.</p>
          <button className="dt-btn dt-btn--primary" type="button" onClick={retrySession}>Erneut versuchen</button>
        </section>
      </main>
    )
  }

  if (view.kind === 'signedOut') {
    return (
      <main className="dt-centered">
        <section className="dt-card dt-access-card" aria-labelledby="login-title">
          <LoginOrganization />
          <p className="dt-kicker">Administration</p>
          <h1 id="login-title">Anmelden<span className="dt-dot">.</span></h1>
          <p>Melden Sie sich mit Ihrem Administrationskonto an.</p>
          <form className="dt-form" onSubmit={login}>
            <label className="dt-field">
              <span className="dt-field__label">E-Mail-Adresse</span>
              <input className="dt-input" type="email" autoComplete="username" required value={email} onChange={(event) => setEmail(event.target.value)} />
            </label>
            <label className="dt-field">
              <span className="dt-field__label">Passwort</span>
              <input className="dt-input" type="password" autoComplete="current-password" required value={password} onChange={(event) => setPassword(event.target.value)} />
            </label>
            <a className="login-link" href="/?passwort-vergessen=1">Passwort vergessen?</a>
            <label className="dt-check">
              <input type="checkbox" checked={rememberMe} onChange={(event) => setRememberMe(event.target.checked)} />
              Angemeldet bleiben
            </label>
            {message && <p className="dt-error" role="alert">{message}</p>}
            <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}>
              {busy ? 'Anmeldung läuft' : 'Anmelden'}
            </button>
          </form>
          <AppVersion />
        </section>
      </main>
    )
  }

  /** Wechselt das Ziel und hält es als berechtigtes Sprungziel für die Anmeldung fest. */
  const navigate = (page: ActivePage, options?: { memberId?: string; taskId?: string; eventId?: string; meetingId?: string; create?: boolean; section?: AdministrationSection; communicationSection?: CommunicationSection; campaignMemberIds?: string[]; integrationSection?: IntegrationSection; push?: boolean }) => {
    setActivePage(page)
    setInitialMemberId(options?.memberId ?? null)
    setInitialTaskId(options?.taskId ?? null)
    setInitialEventId(options?.eventId ?? null)
    setInitialMeetingId(options?.meetingId ?? null)
    setCreateMemberOnOpen(options?.create ?? false)
    setInitialAdminSection(options?.section)
    if (options?.communicationSection) setCommunicationSection(options.communicationSection)
    setInitialCampaignMemberIds(options?.campaignMemberIds ?? null)
    if (options?.integrationSection) setIntegrationSection(options.integrationSection)
    const url = new URL(window.location.href)
    if (page === 'dashboard') url.searchParams.delete('bereich')
    else url.searchParams.set('bereich', page === 'members' ? 'mitglieder' : page === 'contacts' ? 'adressen' : page === 'communications' ? 'kommunikation' : page === 'events' ? 'termine' : page === 'eventEmailLogs' ? 'termin-email-logs' : page === 'meetings' ? 'sitzungen' : page === 'polls' ? 'abstimmungen' : page === 'videoMeetings' ? 'videomeeting' : page === 'chat' ? 'chat' : page === 'tasks' ? 'aufgaben' : page === 'files' ? 'dateien' : page === 'integrations' ? 'online-aufnahme' : page === 'contributions' ? 'beitraege' : page === 'contributionRuns' ? 'sepa-laeufe' : page === 'honors' ? 'ehrungen' : page === 'groups' ? 'gruppen' : page === 'associations' ? 'verbaende' : page === 'statistics' ? 'mitgliederstatistiken' : 'administration')
    if (page === 'communications') url.searchParams.set('abschnitt', options?.communicationSection ?? communicationSection)
    else if (page === 'integrations') url.searchParams.set('abschnitt', options?.integrationSection ?? integrationSection)
    else url.searchParams.delete('abschnitt')
    if (page !== 'members') url.searchParams.delete('mitgliederabschnitt')
    if (page === 'members' && options?.memberId) url.searchParams.set('mitglied', options.memberId)
    else url.searchParams.delete('mitglied')
    url.searchParams.delete('antrag')
    url.searchParams.delete('ordner')
    if (page === 'tasks' && options?.taskId) url.searchParams.set('aufgabe', options.taskId)
    else url.searchParams.delete('aufgabe')
    if (page === 'events' && options?.eventId) url.searchParams.set('termin', options.eventId)
    else url.searchParams.delete('termin')
    if (page === 'meetings' && options?.meetingId) url.searchParams.set('sitzung', options.meetingId)
    else url.searchParams.delete('sitzung')
    if (options?.push) window.history.pushState(null, '', url)
    else window.history.replaceState(null, '', url)
  }

  const canReadMembers = view.session.permissions.includes('members.read')
  const canReadContacts = view.session.permissions.includes('contacts.read')
  const canReadCommunications = view.session.permissions.includes('communications.read')
  const canReadMeetings = view.session.permissions.includes('meetings.read')
  const canReadTasks = view.session.permissions.includes('tasks.read')
  const canReadFiles = view.session.permissions.includes('files.read')
  const canReadAdministration = view.session.permissions.includes('administration.read')
  const canAccessAdministration = canReadAdministration ||
    view.session.permissions.includes('audit.read') || view.session.permissions.includes('notifications.read')
  if (activePage === 'dashboard') {
    return <DashboardPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canWriteMembers={view.session.permissions.includes('members.write')}
      canReadMembers={canReadMembers}
      canReadAdministration={canAccessAdministration}
      canReadContacts={canReadContacts}
      canReadAudit={view.session.permissions.includes('audit.read')}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={(create) => navigate('members', { create })}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateTasks={() => navigate('tasks')}
      onOpenTask={(taskId) => navigate('tasks', { taskId, push: true })}
      onOpenEvent={(eventId) => navigate('events', { eventId, push: true })}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'courses') {
    return <CoursesPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
    />
  }

  if (activePage === 'associations' && canReadMembers && canReadAdministration) {
    return <BlsvAssignmentPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'statistics' && canReadMembers) {
    return <MemberStatisticsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'groups' && canReadMembers) {
    return <GroupsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canWrite={view.session.permissions.includes('members.write')}
      canReadContacts={canReadContacts}
      canReadAdministration={canAccessAdministration}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
      onOpenMember={(id) => navigate('members', { memberId: id, push: true })}
    />
  }

  if (activePage === 'events' && canReadMeetings) {
    return <EventsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      initialEventId={initialEventId}
      canRead={canReadMeetings}
      canWrite={view.session.permissions.includes('meetings.write')}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'eventEmailLogs' && canReadMeetings) {
    return <EventEmailLogsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateEmailLogs={() => navigate('eventEmailLogs')}
      onOpenEvent={(eventId) => navigate('events', { eventId, push: true })}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'meetings' && canReadMeetings) {
    return <MeetingsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canRead={canReadMeetings}
      canWrite={view.session.permissions.includes('meetings.write')}
      permissions={view.session.permissions}
      busy={busy}
      meetingId={initialMeetingId}
      onSelectMeeting={(meetingId) => navigate('meetings', { meetingId, push: true })}
      onBackToList={() => navigate('meetings')}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'polls' && canReadMeetings) {
    return <PollsPage email={view.session.email} organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl} organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions} busy={busy} onLogout={() => void logout()} />
  }

  if (activePage === 'videoMeetings' && canReadMeetings) {
    return <VideoMeetingsPage email={view.session.email} organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl} organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions} busy={busy} onLogout={() => void logout()} />
  }

  if (activePage === 'chat' && (canReadTasks || view.session.permissions.includes('members.write'))) {
    return <ChatAdminPage email={view.session.email} organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl} organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions} busy={busy} onLogout={() => void logout()} />
  }

  if (activePage === 'tasks' && canReadTasks) {
    return <TasksPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      initialTaskId={initialTaskId}
      canRead={canReadTasks}
      canWrite={view.session.permissions.includes('tasks.write')}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'files' && canReadFiles) {
    return <FilesPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canRead={canReadFiles}
      canWrite={view.session.permissions.includes('files.write')}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'integrations' && canReadAdministration) {
    return <IntegrationsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      permissions={view.session.permissions}
      busy={busy}
      initialSection={integrationSection}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateTasks={() => navigate('tasks')}
      onNavigateFiles={() => navigate('files')}
      onNavigateIntegrations={(section) => navigate('integrations', { integrationSection: section })}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onOpenAdmissions={() => window.location.assign('/?bereich=mitglieder&mitgliederabschnitt=admissions')}
    />
  }

  const showContacts = activePage === 'contacts' && canReadContacts ||
    activePage !== 'members' && activePage !== 'administration' && !canReadMembers && !canAccessAdministration && canReadContacts
  const showAdministration = !showContacts && (activePage === 'administration' && canAccessAdministration ||
    activePage !== 'members' && !canReadMembers && canAccessAdministration)

  if (activePage === 'honors' && canReadMembers) {
    return <HonorsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canWrite={view.session.permissions.includes('members.write')}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'contributions' && canReadMembers) {
    return <ContributionsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canWrite={view.session.permissions.includes('members.write')}
      canReadContacts={canReadContacts}
      canReadAdministration={canAccessAdministration}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'communications' && canReadCommunications) {
    return <EmailCommunicationPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      initialSection={communicationSection}
      initialCampaignMemberIds={initialCampaignMemberIds}
      canRead={canReadCommunications}
      canWrite={view.session.permissions.includes('communications.write')}
      canReadContacts={canReadContacts}
      canReadMembers={canReadMembers}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (activePage === 'contributionRuns' && view.session.permissions.includes('finance.read')) {
    return <ContributionRunsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canWrite={view.session.permissions.includes('finance.write')}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
    />
  }

  if (showContacts) {
    return <ContactsPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canWrite={view.session.permissions.includes('contacts.write')}
      canReadMembers={canReadMembers}
      canReadAdministration={canAccessAdministration}
      permissions={view.session.permissions}
      busy={busy}
      onLogout={() => void logout()}
      onNavigateMembers={() => navigate('members')}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
      onNavigateAdministration={(section) => navigate('administration', { section })}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onOpenMember={(id) => navigate('members', { memberId: id, push: true })}
    />
  }

  if (showAdministration) {
    return (
      <AdministrationPage
        initialSection={initialAdminSection}
        email={view.session.email}
        organizationName={view.session.organizationName}
        organizationLogoUrl={view.session.organizationLogoUrl}
        organizationLogoError={view.session.organizationLogoError}
        onOrganizationLogoChanged={reloadOrganizationLogo}
        canReadMembers={canReadMembers}
        canReadAdministration={canReadAdministration}
        canWrite={view.session.permissions.includes('administration.write')}
        permissions={view.session.permissions}
        busy={busy}
        onLogout={() => void logout()}
        onNavigateMembers={() => navigate('members')}
        onNavigateContacts={() => navigate('contacts')}
        onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
        onNavigateEvents={() => navigate('events')}
        onNavigateMeetings={() => navigate('meetings')}
        onNavigateContributions={() => navigate('contributions')}
        onNavigateContributionRuns={() => navigate('contributionRuns')}
        onNavigateGroups={() => navigate('groups')}
        onOpenMember={(id) => navigate('members', { memberId: id, push: true })}
      />
    )
  }

  return (
    <MembersPage
      email={view.session.email}
      organizationName={view.session.organizationName}
      organizationLogoUrl={view.session.organizationLogoUrl}
      organizationLogoError={view.session.organizationLogoError}
      canRead={canReadMembers}
      canWrite={view.session.permissions.includes('members.write')}
      canDeleteMember={canReadAdministration && view.session.permissions.includes('administration.write') && view.session.permissions.includes('members.write')}
      canPreviewDfbNet={canReadMembers && canReadAdministration && view.session.permissions.includes('members.write') &&
        view.session.permissions.includes('finance.read') && view.session.permissions.includes('finance.write')}
      canReadAdministration={canAccessAdministration}
      canReadAdministrationData={canReadAdministration}
      canReadContacts={canReadContacts}
      canReadFinance={view.session.permissions.includes('finance.read')}
      permissions={view.session.permissions}
      initialMemberId={initialMemberId}
      initialRequestId={initialMemberId ? new URLSearchParams(window.location.search).get('antrag') : null}
      createOnOpen={createMemberOnOpen}
      busy={busy}
      onLogout={() => void logout()}
      onOpenMember={(memberId) => navigate('members', { memberId, push: true })}
      onCloseMember={() => navigate('members')}
      onComposeMemberEmail={(memberIds) => navigate('communications', { communicationSection: 'campaigns', campaignMemberIds: memberIds, push: true })}
      onNavigateAdministration={(section) => navigate('administration', { section })}
      onNavigateContacts={() => navigate('contacts')}
      onNavigateCommunication={(section) => navigate('communications', { communicationSection: section })}
      onNavigateEvents={() => navigate('events')}
      onNavigateMeetings={() => navigate('meetings')}
      onNavigateContributions={() => navigate('contributions')}
      onNavigateContributionRuns={() => navigate('contributionRuns')}
      onNavigateGroups={() => navigate('groups')}
    />
  )
}

/** Öffnet die zur Adresse passende Anwendung mit den Kopfaktionen ihres Bereichs. */
export default function App() {
  const [address, setAddress] = useState(() => window.location.href)
  useEffect(() => {
    /** Erkennt Bereichs- und Einladungslinks, die nur den Verlauf oder das Fragment ändern. */
    const update = () => setAddress(window.location.href)
    window.addEventListener('popstate', update)
    window.addEventListener('hashchange', update)
    return () => {
      window.removeEventListener('popstate', update)
      window.removeEventListener('hashchange', update)
    }
  }, [])
  const url = new URL(address)
  const search = url.searchParams
  const hash = new URLSearchParams(url.hash.slice(1))
  const publicAdmissionFormId = search.get('aufnahme')
  const publicCoursesOrganizationId = search.get('kurse')
  const courseConfirmationToken = search.get('kursbestaetigung')
  const memberInvitation = hash.get('mitgliedseinladung')
  const invitationToken = search.get('invitation')
  const passwordResetToken = search.get('passwort-zuruecksetzen')
  const passwordResetRequested = search.get('passwort-vergessen') === '1'
  if (publicAdmissionFormId) return <PublicAdmissionPage formId={publicAdmissionFormId} />
  if (courseConfirmationToken) return <PublicCoursesPage confirmationToken={courseConfirmationToken} />
  if (publicCoursesOrganizationId) return <PublicCoursesPage organizationId={publicCoursesOrganizationId}
    category={search.get('kategorie')} courseId={search.get('kurs')} />
  if (search.has('mitgliederbereich') || memberInvitation !== null) return <MemberPortal token={memberInvitation}
    resetToken={passwordResetToken} resetRequested={passwordResetRequested} />
  const cardVerification = /^\/ausweis\/([^/]+)\/?$/.exec(url.pathname)
  if (cardVerification) return <MembershipCardVerificationPage token={decodeURIComponent(cardVerification[1])} />

  return <div className="administration-app">
    <AppHeader area="administration" />
    {passwordResetToken !== null || passwordResetRequested
      ? <AdministrationPasswordResetPage token={passwordResetToken} requested={passwordResetRequested} />
      : invitationToken ? <InvitationAcceptancePage token={invitationToken} /> : <AdministrationApp />}
  </div>
}
