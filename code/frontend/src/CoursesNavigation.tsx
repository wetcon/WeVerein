import { useEffect, useState } from 'react'
import NavigationIcon from './NavigationIcon'

export type CoursesSection = 'program' | 'participants' | 'runs' | 'emailLogs'

type Props = {
  permissions: string[]
}

/** Liest den aktuell geöffneten Kursabschnitt aus der Adresse. */
function activeSectionFromLocation(): CoursesSection | null {
  const params = new URLSearchParams(window.location.search)
  if (params.get('bereich') !== 'kurse' && params.get('bereich') !== 'courses') return null
  const section = params.get('kursabschnitt')
  return section === 'participants' || section === 'runs' || section === 'emailLogs' ? section : 'program'
}

/** Zeigt den Modulbereich Kurse mit Kursprogramm, Teilnehmern, Kursläufen und Email Logs an. */
export default function CoursesNavigation({ permissions }: Props) {
  const canRead = permissions.includes('courses.read')
  const canWrite = permissions.includes('courses.write')
  const canFinanceRead = permissions.includes('finance.read')
  const canFinanceWrite = permissions.includes('finance.write')
  const canAccessRuns = canRead && (canFinanceRead || canFinanceWrite)
  const [hasAccess, setHasAccess] = useState(canRead || canWrite)
  const [active, setActive] = useState<CoursesSection | null>(activeSectionFromLocation)
  const [expanded, setExpanded] = useState(active != null)

  useEffect(() => {
    const sync = () => setActive(activeSectionFromLocation())
    window.addEventListener('popstate', sync)
    return () => window.removeEventListener('popstate', sync)
  }, [])

  useEffect(() => {
    if (canRead || canWrite) { setHasAccess(true); return }
    let cancelled = false
    fetch('/api/courses/access', { cache: 'no-store' })
      .then(async (response) => {
        if (!response.ok) return { hasAccess: false }
        return await response.json() as { hasAccess: boolean }
      })
      .then((result) => { if (!cancelled) setHasAccess(result.hasAccess === true) })
      .catch(() => { if (!cancelled) setHasAccess(false) })
    return () => { cancelled = true }
  }, [canRead, canWrite])

  if (!hasAccess) return null

  /** Öffnet einen Abschnitt des Kursbereichs im selben Fenster. */
  function open(section: CoursesSection) {
    window.location.assign(`/?bereich=kurse&kursabschnitt=${section}`)
  }

  /** Rendert einen Menüeintrag des Kursbereichs mit aktivem Zustand. */
  function item(section: CoursesSection, label: string, icon: Parameters<typeof NavigationIcon>[0]['name']) {
    const isActive = active === section
    return <button key={section} className={`dt-nav__item ${isActive ? 'is-active' : ''}`} type="button"
      aria-current={isActive ? 'page' : undefined} onClick={() => open(section)}>
      <NavigationIcon name={icon} />{label}
    </button>
  }

  return <>
    <button className={`dt-nav__item ${expanded ? 'is-parent' : ''}`} type="button" aria-expanded={expanded}
      aria-controls="courses-subnav" onClick={() => setExpanded((value) => !value)}>
      <NavigationIcon name="courses" />Kurse
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="courses-subnav" className="admin-subnav" aria-label="Kurse">
      {item('program', 'Kursprogramm', 'courses')}
      {canRead && item('participants', 'Teilnehmer', 'members')}
      {canAccessRuns && item('runs', 'Kursläufe', 'contributions')}
      {canRead && item('emailLogs', 'Email Logs', 'email')}
    </div>}
  </>
}
