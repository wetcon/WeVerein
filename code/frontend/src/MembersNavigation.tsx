import { useState } from 'react'
import NavigationIcon from './NavigationIcon'
import IntegrationsNavigation, { type IntegrationSection } from './IntegrationsNavigation'

export type MembersSection = 'members' | 'import' | 'exits' | 'admissions' | 'familyGroups' | 'emailLogs'

type Props = {
  active: MembersSection | null
  integrationsActive?: IntegrationSection | null
  permissions: string[]
  onNavigateMembers: () => void
  onNavigateSection?: (section: MembersSection) => void
  onNavigateIntegrations?: (section: IntegrationSection) => void
}

/** Zeigt den Modulbereich Mitglieder mit seinen berechtigten Menüeinträgen und ein- und ausblendbarem Untermenü. */
export default function MembersNavigation({ active, integrationsActive = null, permissions, onNavigateMembers, onNavigateSection, onNavigateIntegrations }: Props) {
  const canRead = permissions.includes('members.read')
  const canReadIntegrations = permissions.includes('administration.read') || permissions.includes('administration.write')
  const canEvaluateFamilyGroups = canRead && permissions.includes('administration.read')
  const canWrite = permissions.includes('members.write')
  const canPreviewDfbNet = permissions.includes('administration.read') && canWrite &&
    permissions.includes('finance.read') && permissions.includes('finance.write')
  const [expanded, setExpanded] = useState(active !== null || integrationsActive !== null)
  if (!canRead && !canReadIntegrations) return null

  /** Öffnet einen Mitgliederbereich oder navigiert von einer anderen Seite mit passendem Abschnitt dorthin. */
  function navigate(section: MembersSection) {
    if (section === 'members') {
      if (onNavigateSection) onNavigateSection('members')
      else onNavigateMembers()
      return
    }
    if (onNavigateSection) onNavigateSection(section)
    else window.location.assign(`/?bereich=mitglieder&mitgliederabschnitt=${section}`)
  }

  /** Klappt das Untermenü auf der Mitgliederseite ein und aus; von anderen Seiten führt der Klick zur Mitgliederliste. */
  function handleParentClick() {
    if (active === 'members' || !canRead) {
      setExpanded((value) => !value)
      return
    }
    setExpanded(true)
    navigate('members')
  }

  /** Erstellt einen Menüeintrag im Mitglieder-Untermenü mit aktivem Zustand. */
  function item(section: MembersSection, label: string, icon: Parameters<typeof NavigationIcon>[0]['name']) {
    const isActive = active === section
    return (
      <button key={section} className={`dt-nav__item ${isActive ? 'is-active' : ''}`} type="button"
        aria-current={isActive ? 'page' : undefined} onClick={() => navigate(section)}>
        <NavigationIcon name={icon} />{label}
      </button>
    )
  }

  return <>
    <button className={`dt-nav__item ${active === 'members' ? 'is-active' : expanded ? 'is-parent' : ''}`} type="button"
      aria-current={active === 'members' ? 'page' : undefined} aria-expanded={expanded} aria-controls="members-subnav"
      onClick={handleParentClick}>
      <NavigationIcon name="members" />Mitglieder
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="members-subnav" className="admin-subnav" aria-label="Mitglieder-Unterpunkte">
      {canRead && <>
        {canWrite && canPreviewDfbNet && item('import', 'Import', 'import')}
        {item('exits', 'Austritte', 'exits')}
        {item('admissions', 'Aufnahmen', 'members')}
        {canEvaluateFamilyGroups && item('familyGroups', 'Familiengruppen', 'groups')}
        {item('emailLogs', 'Email Logs', 'email')}
      </>}
      {canReadIntegrations && <IntegrationsNavigation active={integrationsActive} permissions={permissions}
        onNavigate={(section) => onNavigateIntegrations
          ? onNavigateIntegrations(section)
          : window.location.assign(`/?bereich=online-aufnahme&abschnitt=${section}`)} />}
    </div>}
  </>
}
