import { useState } from 'react'
import NavigationIcon from './NavigationIcon'

export type IntegrationSection = 'admissionForm' | 'emailLogs'

type Props = {
  active: IntegrationSection | null
  permissions: string[]
  onNavigate: (section: IntegrationSection) => void
}

/** Zeigt den Modulbereich Online-Aufnahme mit seinen berechtigten Menüeinträgen. */
export default function IntegrationsNavigation({ active, permissions, onNavigate }: Props) {
  const canRead = permissions.includes('administration.read') || permissions.includes('administration.write')
  const [expanded, setExpanded] = useState(active !== null)
  if (!canRead) return null

  /** Erstellt einen Menüeintrag der Online-Aufnahme mit aktivem Zustand. */
  function item(section: IntegrationSection, label: string, icon: Parameters<typeof NavigationIcon>[0]['name']) {
    const isActive = active === section
    return <button key={section} className={`dt-nav__item ${isActive ? 'is-active' : ''}`} type="button"
      aria-current={isActive ? 'page' : undefined} onClick={() => onNavigate(section)}>
      <NavigationIcon name={icon} />{label}
    </button>
  }

  return <>
    <button className={`dt-nav__item ${expanded ? 'is-parent' : ''}`} type="button" aria-expanded={expanded}
      aria-controls="integrations-subnav" onClick={() => setExpanded((value) => !value)}>
      <NavigationIcon name="integrations" />Online-Aufnahme
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="integrations-subnav" className="admin-subnav" aria-label="Online-Aufnahme">
      {item('admissionForm', 'Aufnahmeformular', 'files')}
      {item('emailLogs', 'Email Logs', 'email')}
    </div>}
  </>
}
