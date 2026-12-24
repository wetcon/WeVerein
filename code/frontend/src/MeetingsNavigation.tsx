import { useState } from 'react'
import NavigationIcon from './NavigationIcon'

export type MeetingsSection = 'events' | 'meetings' | 'videoMeetings' | 'emailLogs' | 'tasks'

type Props = {
  active: MeetingsSection | null
  permissions: string[]
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateTasks?: () => void
  onNavigateVideoMeetings?: () => void
  onNavigateEmailLogs?: () => void
}

/** Zeigt den Modulbereich Termine, Sitzungen und Aufgaben mit seinen berechtigten Menüeinträgen. */
export default function MeetingsNavigation({ active, permissions, onNavigateEvents, onNavigateMeetings, onNavigateTasks, onNavigateVideoMeetings, onNavigateEmailLogs }: Props) {
  const canReadMeetings = permissions.includes('meetings.read')
  const canReadTasks = permissions.includes('tasks.read')
  const [expanded, setExpanded] = useState(active !== null)
  if (!canReadMeetings && !canReadTasks) return null

  /** Erstellt einen Menüeintrag der Termin-, Sitzungs- und Aufgabenavigation. */
  function item(key: MeetingsSection, label: string, icon: Parameters<typeof NavigationIcon>[0]['name'], onClick: () => void) {
    const isActive = active === key
    return <button key={key} className={`dt-nav__item ${isActive ? 'is-active' : ''}`} type="button"
      aria-current={isActive ? 'page' : undefined} onClick={onClick}>
      <NavigationIcon name={icon} />{label}
    </button>
  }

  return <>
    <button className={`dt-nav__item ${expanded ? 'is-parent' : ''}`} type="button" aria-expanded={expanded}
      aria-controls="meetings-subnav" onClick={() => setExpanded((value) => !value)}>
      <NavigationIcon name="calendar" />Termine, Sitzungen und Aufgaben
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="meetings-subnav" className="admin-subnav" aria-label="Termine, Sitzungen und Aufgaben">
      {canReadMeetings && item('events', 'Termine', 'calendar', onNavigateEvents)}
      {canReadMeetings && item('meetings', 'Sitzungen & Protokolle', 'meetings', onNavigateMeetings)}
      {canReadTasks && item('tasks', 'Aufgaben', 'tasks', onNavigateTasks ?? (() => window.location.assign('/?bereich=aufgaben')))}
      {canReadMeetings && item('videoMeetings', 'Videomeeting', 'meetings', onNavigateVideoMeetings ?? (() => window.location.assign('/?bereich=videomeeting')))}
      {canReadMeetings && item('emailLogs', 'Email Logs', 'email', onNavigateEmailLogs ?? (() => window.location.assign('/?bereich=termin-email-logs')))}
    </div>}
  </>
}
