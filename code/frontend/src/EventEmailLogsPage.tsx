import AppSidebar from './AppSidebar'
import EmailLogsPanel from './EmailLogsPanel'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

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
  onNavigateEmailLogs: () => void
  onOpenEvent: (eventId: string) => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
}

/** Zeigt die schreibgeschützten Email Logs der Termineinladungen. */
export default function EventEmailLogsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateEmailLogs, onOpenEvent, onNavigateContributions, onNavigateContributionRuns, onNavigateGroups,
  onNavigateAdministration,
}: Props) {
  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      meetingsActive="emailLogs"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateEmailLogs={onNavigateEmailLogs}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Termine, Sitzungen und Aufgaben</p><h1>Email Logs<span className="dt-dot">.</span></h1></div>
      </header>
      <div className="dt-content">
        <EmailLogsPanel module="events" canRead={permissions.includes('meetings.read')}
          onOpenRelated={(type, id) => { if (type === 'Event') onOpenEvent(id) }} />
      </div>
    </main>
  </div>
}
