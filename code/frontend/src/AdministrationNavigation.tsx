import { useState } from 'react'
import NavigationIcon from './NavigationIcon'
import type { OperationsSection } from './OperationsPage'

export type AdministrationSection = 'organization' | 'administrators' | 'roles' | 'groups' | 'customFields' | OperationsSection
export type AdministrationTarget = AdministrationSection | 'contributions' | 'honors'

type AdministrationNavigationProps = {
  /** Markiert den aktuell geöffneten Bereich innerhalb der Administration. */
  active?: AdministrationTarget | null
  /** Berechtigungen der angemeldeten Sitzung steuern die sichtbaren Menüeinträge. */
  permissions: string[]
  /** Wechselt zu einem Abschnitt der Administrationsseite. */
  onSelectSection: (section: AdministrationSection) => void
  /** Öffnet die Beitragsverwaltung. */
  onNavigateContributions: () => void
  /** Öffnet die Katalogverwaltung der Ehrungen. */
  onNavigateHonors?: () => void
}

/** Zeigt unter „Administration“ auf jeder Seite dieselben berechtigten Menüeinträge und blendet sie ein oder aus. */
export default function AdministrationNavigation({
  active,
  permissions,
  onSelectSection,
  onNavigateContributions,
  onNavigateHonors,
}: AdministrationNavigationProps) {
  const canReadAdministration = permissions.includes('administration.read')
  const canReadMembers = permissions.includes('members.read')
  const canReadAudit = permissions.includes('audit.read')
  const canReadNotifications = permissions.includes('notifications.read')
  const hasEntries = canReadAdministration || canReadMembers || canReadAudit || canReadNotifications
  const [expanded, setExpanded] = useState(active != null)

  /** Erstellt einen admininternen Menüeintrag mit aktivem Zustand. */
  function renderSection(section: AdministrationSection, label: string, icon: Parameters<typeof NavigationIcon>[0]['name']) {
    const isActive = active === section
    return (
      <button
        key={section}
        className={`dt-nav__item ${isActive ? 'is-active' : ''}`}
        type="button"
        aria-current={isActive ? 'page' : undefined}
        onClick={() => onSelectSection(section)}
      >
        <NavigationIcon name={icon} />{label}
      </button>
    )
  }

  if (!hasEntries) return null
  return (
    <>
      <button
        className={`dt-nav__item ${expanded ? 'is-parent' : ''}`}
        type="button"
        aria-expanded={expanded}
        aria-controls="administration-subnav"
        onClick={() => setExpanded((value) => !value)}
      >
        <NavigationIcon name="administration" />Administration
        <span className="dt-nav__chevron" aria-hidden="true" />
      </button>
      {expanded && (
        <div id="administration-subnav" className="admin-subnav" aria-label="Administrationsbereiche">
          {canReadAdministration && <>
            {renderSection('organization', 'Vereinsdaten', 'organization')}
            {renderSection('administrators', 'Administrierende', 'administrators')}
            {renderSection('roles', 'Rollen', 'roles')}
            {renderSection('groups', 'Gruppen', 'groups')}
            {renderSection('customFields', 'Individuelle Felder', 'customFields')}
          </>}
          {canReadMembers && <>
            <button
              className={`dt-nav__item ${active === 'contributions' ? 'is-active' : ''}`}
              type="button"
              aria-current={active === 'contributions' ? 'page' : undefined}
              onClick={onNavigateContributions}
            >
              <NavigationIcon name="contributions" />Beiträge
            </button>
            <button
              className={`dt-nav__item ${active === 'honors' ? 'is-active' : ''}`}
              type="button"
              aria-current={active === 'honors' ? 'page' : undefined}
              onClick={onNavigateHonors ?? (() => window.location.assign('/?bereich=ehrungen'))}
            >
              <NavigationIcon name="honors" />Ehrungen
            </button>
          </>}
          {canReadAudit && <>
            {renderSection('audit', 'Änderungsprotokoll', 'audit')}
            {renderSection('login', 'Anmeldeprotokoll', 'login')}
          </>}
          {(canReadAdministration || canReadNotifications) && renderSection('notifications', 'Benachrichtigungen', 'notifications')}
          {canReadAdministration && renderSection('recycle', 'Papierkorb', 'recycle')}
          {canReadAdministration && canReadMembers && renderSection('quality', 'Datenqualität', 'quality')}
        </div>
      )}
    </>
  )
}
