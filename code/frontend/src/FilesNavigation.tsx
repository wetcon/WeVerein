import { useState } from 'react'
import NavigationIcon from './NavigationIcon'

export type FilesSection = 'files' | 'chat' | 'polls'

type Props = {
  active: FilesSection | null
  permissions: string[]
  onNavigateFiles: () => void
  onNavigateChat?: () => void
  onNavigatePolls?: () => void
}

/** Zeigt den Modulbereich Mitglieder App mit Dateiverwaltung, Chat und Abstimmungen. */
export default function FilesNavigation({ active, permissions, onNavigateFiles, onNavigateChat, onNavigatePolls }: Props) {
  const canReadFiles = permissions.includes('files.read')
  const canOpenChat = permissions.includes('tasks.read') || permissions.includes('members.write')
  const canReadPolls = permissions.includes('meetings.read')
  const [expanded, setExpanded] = useState(active !== null)
  if (!canReadFiles && !canOpenChat && !canReadPolls) return null

  /** Erstellt einen Menüeintrag der Mitglieder App mit aktivem Zustand. */
  function item(key: FilesSection, label: string, icon: Parameters<typeof NavigationIcon>[0]['name'], onClick: () => void) {
    const isActive = active === key
    return <button key={key} className={`dt-nav__item ${isActive ? 'is-active' : ''}`} type="button"
      aria-current={isActive ? 'page' : undefined} onClick={onClick}>
      <NavigationIcon name={icon} />{label}
    </button>
  }

  return <>
    <button className={`dt-nav__item ${expanded ? 'is-parent' : ''}`} type="button" aria-expanded={expanded}
      aria-controls="files-subnav" onClick={() => setExpanded((value) => !value)}>
      <NavigationIcon name="files" />Mitglieder App
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="files-subnav" className="admin-subnav" aria-label="Mitglieder App">
      {canReadFiles && item('files', 'Dateiverwaltung', 'files', onNavigateFiles)}
      {canOpenChat && item('chat', 'Chat', 'chat', onNavigateChat ?? (() => window.location.assign('/?bereich=chat')))}
      {canReadPolls && item('polls', 'Abstimmungen', 'quality', onNavigatePolls ?? (() => window.location.assign('/?bereich=abstimmungen')))}
    </div>}
  </>
}
