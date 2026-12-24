import { useState } from 'react'
import NavigationIcon from './NavigationIcon'

export type CommunicationSection = 'campaigns' | 'templates' | 'automations' | 'emailLogs'

type Props = {
  active: 'contacts' | CommunicationSection | null
  permissions: string[]
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
}

/** Zeigt den Modulbereich Adressen und Kommunikation mit seinen berechtigten Menüeinträgen. */
export default function CommunicationNavigation({ active, permissions, onNavigateContacts, onNavigateCommunication }: Props) {
  const canReadContacts = permissions.includes('contacts.read')
  const canReadCommunications = permissions.includes('communications.read')
  const [expanded, setExpanded] = useState(active !== null)
  if (!canReadContacts && !canReadCommunications) return null

  /** Erstellt einen Eintrag der Kommunikationsnavigation mit aktivem Zustand. */
  function item(key: 'contacts' | CommunicationSection, label: string, onClick: () => void) {
    const isActive = active === key
    return <button key={key} className={`dt-nav__item ${isActive ? 'is-active' : ''}`} type="button"
      aria-current={isActive ? 'page' : undefined} onClick={onClick}>
      <NavigationIcon name={key === 'contacts' ? 'contacts' : key === 'emailLogs' ? 'login' : key === 'templates' ? 'audit' : 'email'} />{label}
    </button>
  }

  return <>
    <button className={`dt-nav__item ${expanded ? 'is-parent' : ''}`} type="button" aria-expanded={expanded}
      aria-controls="communication-subnav" onClick={() => setExpanded((value) => !value)}>
      <NavigationIcon name="email" />Adressen und Kommunikation
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="communication-subnav" className="admin-subnav" aria-label="Adressen und Kommunikation">
      {canReadContacts && item('contacts', 'Adressen', onNavigateContacts)}
      {canReadCommunications && <>
        {item('campaigns', 'E-Mails & Serienbriefe', () => onNavigateCommunication('campaigns'))}
        {item('templates', 'Vorlagen', () => onNavigateCommunication('templates'))}
        {item('automations', 'Automatisierungen', () => onNavigateCommunication('automations'))}
        {item('emailLogs', 'Email Logs', () => onNavigateCommunication('emailLogs'))}
      </>}
    </div>}
  </>
}
