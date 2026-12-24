import { useState } from 'react'
import NavigationIcon from './NavigationIcon'

type FinanceNavigationProps = {
  /** Markiert den aktuell geöffneten Finanzbereich. */
  active?: 'contributionRuns' | null
  /** Berechtigungen der Sitzung steuern die Sichtbarkeit des Finanzbereichs. */
  permissions: string[]
  /** Öffnet die Beitragsläufe für SEPA-Lastschriften. */
  onNavigateContributionRuns: () => void
}

/** Zeigt den Modulbereich Buchhaltung und Finanzen mit ein- und ausblendbarem Untermenü an. */
export default function FinanceNavigation({
  active = null,
  permissions,
  onNavigateContributionRuns,
}: FinanceNavigationProps) {
  const isActive = active === 'contributionRuns'
  const [expanded, setExpanded] = useState(isActive)
  if (!permissions.includes('finance.read')) return null
  return (
    <>
      <button
        className={`dt-nav__item ${expanded ? 'is-parent' : ''}`}
        type="button"
        aria-expanded={expanded}
        aria-controls="finance-subnav"
        onClick={() => setExpanded((value) => !value)}
      >
        <NavigationIcon name="finance" />Buchhaltung und Finanzen
        <span className="dt-nav__chevron" aria-hidden="true" />
      </button>
      {expanded && (
        <div id="finance-subnav" className="admin-subnav" aria-label="Buchhaltung und Finanzen">
          <button
            className={`dt-nav__item ${isActive ? 'is-active' : ''}`}
            type="button"
            aria-current={isActive ? 'page' : undefined}
            onClick={onNavigateContributionRuns}
          >
            <NavigationIcon name="contributions" />Beitragslauf für SEPA-Lastschriften
          </button>
        </div>
      )}
    </>
  )
}
