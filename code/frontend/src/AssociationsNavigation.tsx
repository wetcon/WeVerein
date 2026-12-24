import { useState } from 'react'
import BlsvExportDialog from './BlsvExportDialog'
import NavigationIcon from './NavigationIcon'

type Props = {
  permissions: string[]
}

/** Liest aus der Adresse, ob die BLSV-Zuordnungsseite geöffnet ist. */
function assignmentActiveFromLocation() {
  const area = new URLSearchParams(window.location.search).get('bereich')
  return area === 'verbaende' || area === 'associations'
}

/** Zeigt den Modulbereich Verbände mit BLSV-Exportdialog und Zuordnungsseite an. */
export default function AssociationsNavigation({ permissions }: Props) {
  const canReadMembers = permissions.includes('members.read')
  const canReadAdministration = permissions.includes('administration.read')
  const canOpenAssignment = canReadMembers && canReadAdministration
  const active = assignmentActiveFromLocation()
  const [expanded, setExpanded] = useState(active)
  const [blsvExpanded, setBlsvExpanded] = useState(active)
  const [exportOpen, setExportOpen] = useState(false)
  if (!canReadMembers) return null

  /** Öffnet die Seite zur BLSV-Zuordnung oder markiert sie als aktuellen Bereich. */
  function openAssignment() {
    if (active) return
    window.location.assign('/?bereich=verbaende')
  }

  return <>
    <button className={`dt-nav__item ${expanded ? 'is-parent' : ''}`} type="button" aria-expanded={expanded}
      aria-controls="associations-subnav" onClick={() => setExpanded((value) => !value)}>
      <NavigationIcon name="associations" />Verbände
      <span className="dt-nav__chevron" aria-hidden="true" />
    </button>
    {expanded && <div id="associations-subnav" className="admin-subnav" aria-label="Verbände">
      <button className={`dt-nav__item ${blsvExpanded ? 'is-parent' : ''}`} type="button" aria-expanded={blsvExpanded}
        aria-controls="associations-blsv-subnav" onClick={() => setBlsvExpanded((value) => !value)}>
        <NavigationIcon name="groups" />BLSV
        <span className="dt-nav__chevron" aria-hidden="true" />
      </button>
      {blsvExpanded && <div id="associations-blsv-subnav" className="admin-subnav" aria-label="BLSV">
        <button className="dt-nav__item" type="button" onClick={() => setExportOpen(true)}>
          <NavigationIcon name="upload" />Export
        </button>
        {canOpenAssignment && <button className={`dt-nav__item ${active ? 'is-active' : ''}`} type="button"
          aria-current={active ? 'page' : undefined} onClick={openAssignment}>
          <NavigationIcon name="associations" />Zuordnen der Gruppen auf Basis der Liste
        </button>}
      </div>}
    </div>}
    {exportOpen && <BlsvExportDialog onClose={() => setExportOpen(false)}
      onOpenMember={(memberId) => {
        setExportOpen(false)
        window.location.assign(`/?bereich=mitglieder&mitglied=${encodeURIComponent(memberId)}`)
      }} />}
  </>
}
