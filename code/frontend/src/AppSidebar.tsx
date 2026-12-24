import AdministrationNavigation, { type AdministrationSection } from './AdministrationNavigation'
import AssociationsNavigation from './AssociationsNavigation'
import CommunicationNavigation, { type CommunicationSection } from './CommunicationNavigation'
import CoursesNavigation from './CoursesNavigation'
import FinanceNavigation from './FinanceNavigation'
import MeetingsNavigation, { type MeetingsSection } from './MeetingsNavigation'
import MembersNavigation, { type MembersSection } from './MembersNavigation'
import FilesNavigation, { type FilesSection } from './FilesNavigation'
import type { IntegrationSection } from './IntegrationsNavigation'
import NavigationIcon from './NavigationIcon'
import OrganizationBrand from './OrganizationBrand'
import Sidebar, { Navigation } from './Sidebar'

type AppSidebarProps = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  permissions: string[]
  busy: boolean
  onLogout: () => void
  dashboard?: boolean
  memberSection?: MembersSection | null
  onNavigateMemberSection?: (section: MembersSection) => void
  communicationActive?: 'contacts' | CommunicationSection | null
  meetingsActive?: MeetingsSection | null
  filesActive?: FilesSection | null
  integrationsActive?: IntegrationSection | null
  groupsActive?: boolean
  onNavigateIntegrations?: (section: IntegrationSection) => void
  administrationSection?: AdministrationSection | 'contributions' | null
  contributionRunsActive?: boolean
  onNavigateMembers: () => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateEmailLogs?: () => void
  onNavigateTasks?: () => void
  onNavigateChat?: () => void
  onNavigatePolls?: () => void
  onNavigateVideoMeetings?: () => void
  onNavigateFiles?: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section: AdministrationSection) => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
}

/** Zeigt auf allen Seiten dieselbe Seitenleiste mit einheitlicher Bereichsstruktur, Kontomenü und verbreiterbarer Breite. */
export default function AppSidebar({
  email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout,
  dashboard = false, memberSection = null, onNavigateMemberSection, communicationActive = null, meetingsActive = null, filesActive = null, integrationsActive = null, groupsActive = false, onNavigateIntegrations,
  administrationSection = null, contributionRunsActive = false,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings, onNavigatePolls, onNavigateVideoMeetings, onNavigateEmailLogs, onNavigateTasks, onNavigateChat,
  onNavigateFiles, onNavigateGroups, onNavigateAdministration, onNavigateContributions, onNavigateContributionRuns,
}: AppSidebarProps) {
  const canReadMembers = permissions.includes('members.read')
  const statisticsActive = ['mitgliederstatistiken', 'statistics'].includes(
    new URLSearchParams(window.location.search).get('bereich') ?? '')
  return <Sidebar>
    <OrganizationBrand organizationName={organizationName} organizationLogoUrl={organizationLogoUrl} organizationLogoError={organizationLogoError} />
    <Navigation dashboard={dashboard}>
      <p className="dt-sidebar__label dt-nav__label">Bereiche</p>
      <MembersNavigation
        active={memberSection}
        integrationsActive={integrationsActive}
        permissions={permissions}
        onNavigateMembers={onNavigateMembers}
        onNavigateSection={onNavigateMemberSection}
        onNavigateIntegrations={onNavigateIntegrations}
      />
      <CommunicationNavigation
        active={communicationActive}
        permissions={permissions}
        onNavigateContacts={onNavigateContacts}
        onNavigateCommunication={onNavigateCommunication}
      />
      <MeetingsNavigation
        active={meetingsActive}
        permissions={permissions}
        onNavigateEvents={onNavigateEvents}
        onNavigateMeetings={onNavigateMeetings}
        onNavigateTasks={onNavigateTasks}
        onNavigateVideoMeetings={onNavigateVideoMeetings}
        onNavigateEmailLogs={onNavigateEmailLogs}
      />
      <CoursesNavigation permissions={permissions} />
      <FilesNavigation
        active={filesActive}
        permissions={permissions}
        onNavigateFiles={onNavigateFiles ?? (() => window.location.assign('/?bereich=dateien'))}
        onNavigateChat={onNavigateChat}
        onNavigatePolls={onNavigatePolls}
      />
      {canReadMembers && <button className={`dt-nav__item ${groupsActive ? 'is-active' : ''}`} type="button" aria-current={groupsActive ? 'page' : undefined} onClick={onNavigateGroups}><NavigationIcon name="groups" />Gruppen/Abteilungen</button>}
      {canReadMembers && <button className={`dt-nav__item ${statisticsActive ? 'is-active' : ''}`} type="button" aria-current={statisticsActive ? 'page' : undefined} onClick={() => window.location.assign('/?bereich=mitgliederstatistiken')}><NavigationIcon name="statistics" />Mitgliederstatistiken</button>}
      <FinanceNavigation
        active={contributionRunsActive ? 'contributionRuns' : null}
        permissions={permissions}
        onNavigateContributionRuns={onNavigateContributionRuns}
      />
      <AssociationsNavigation permissions={permissions} />
      <AdministrationNavigation
        active={administrationSection}
        permissions={permissions}
        onSelectSection={onNavigateAdministration}
        onNavigateContributions={onNavigateContributions}
      />
    </Navigation>
    <div className="dt-sidebar__account">
      <div><span className="dt-sidebar__label">Angemeldet als</span><span>{email}</span></div>
      <button className="dt-btn dt-btn--secondary" type="button" onClick={onLogout} disabled={busy}>{busy ? 'Abmeldung läuft' : 'Abmelden'}</button>
    </div>
  </Sidebar>
}
