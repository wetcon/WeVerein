import type { Ref } from 'react'
import { HELP_URL, MEMBER_APP_HELP_URL } from './help'
import NavigationIcon from './NavigationIcon'
import { InstallAppButton } from './Pwa'

type AppHeaderProps = {
  area: 'member' | 'administration'
  headerRef?: Ref<HTMLElement>
}

/** Zeigt die gemeinsamen Kopfaktionen mit dem Zielbereich und der Installationsaktion. */
export default function AppHeader({ area, headerRef }: AppHeaderProps) {
  const member = area === 'member'
  return <header className={`app-header app-header--${area}`} ref={headerRef} aria-label={member ? 'Kopf der Mitglieder-App' : 'Kopf der Vereinsverwaltung'}>
    <div className="app-header__inner">
      <div className="app-header__actions">
        <a className="dt-btn dt-btn--primary" href={member ? '/' : '/?mitgliederbereich=1'}>
          <NavigationIcon name={member ? 'administration' : 'administrators'} />
          {member ? 'Zur Administration' : 'Zum Mitgliederbereich'}
        </a>
        <InstallAppButton />
        <a className="dt-btn dt-btn--secondary" href={member ? MEMBER_APP_HELP_URL : HELP_URL} target="_blank" rel="noopener noreferrer">
          <NavigationIcon name="help" />Hilfe
        </a>
      </div>
    </div>
  </header>
}
