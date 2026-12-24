import { useEffect, useState } from 'react'
import AppSidebar from './AppSidebar'

type Meeting = {
  meetingId: string
  title: string
  startsAt: string
  endsAt: string
  locationName: string | null
  status: string
  videoMeetingUrl: string | null
}
type MeetingList = { items: Meeting[] }
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  permissions: string[]
  busy: boolean
  onLogout: () => void
}

/** Formatiert einen Zeitpunkt in der Zeitzone der Organisation. */
function formatDateTime(value: string, timeZone: string) {
  try { return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value)) }
  catch { return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)) }
}

/** Zeigt veröffentlichte Sitzungen mit laufendem Termin und hinterlegtem Videomeeting-Verweis. */
export default function VideoMeetingsPage({ email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, onLogout }: Props) {
  const [meetings, setMeetings] = useState<Meeting[]>([])
  const [timeZone, setTimeZone] = useState('UTC')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    setLoading(true)
    fetch('/api/meetings?page=1&pageSize=100', { cache: 'no-store', signal: controller.signal })
      .then(async response => {
        if (!response.ok) throw new Error('Videomeetings konnten nicht geladen werden.')
        const data = await response.json() as MeetingList & { timeZone?: string }
        const now = Date.now()
        setTimeZone(data.timeZone ?? 'UTC')
        setMeetings(data.items.filter(item => item.status === 'Published' && item.videoMeetingUrl &&
          new Date(item.startsAt).getTime() <= now && now < new Date(item.endsAt).getTime()))
      })
      .catch(cause => { if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Videomeetings konnten nicht geladen werden.') })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [])

  return <div className="dt-app"><AppSidebar
    email={email} organizationName={organizationName} organizationLogoUrl={organizationLogoUrl}
    organizationLogoError={organizationLogoError} permissions={permissions} busy={busy}
    onLogout={onLogout} meetingsActive="videoMeetings"
    onNavigateMembers={() => window.location.assign('/?bereich=mitglieder')}
    onNavigateContacts={() => window.location.assign('/?bereich=adressen')}
    onNavigateCommunication={(section) => window.location.assign(`/?bereich=kommunikation&abschnitt=${section}`)}
    onNavigateEvents={() => window.location.assign('/?bereich=termine')}
    onNavigateMeetings={() => window.location.assign('/?bereich=sitzungen')}
    onNavigatePolls={() => window.location.assign('/?bereich=abstimmungen')}
    onNavigateVideoMeetings={() => window.location.assign('/?bereich=videomeeting')}
    onNavigateContributions={() => window.location.assign('/?bereich=beitraege')}
    onNavigateContributionRuns={() => window.location.assign('/?bereich=sepa-laeufe')}
    onNavigateGroups={() => window.location.assign('/?bereich=gruppen')}
    onNavigateAdministration={(section) => window.location.assign(`/?bereich=administration&abschnitt=${section}`)}
  /><main className="dt-main">
    <header className="dt-topbar"><div><p className="dt-kicker">Videomeeting</p><h1>Videomeeting<span className="dt-dot">.</span></h1></div></header>
    <div className="dt-content">
      {error && <p className="dt-error" role="alert">{error}</p>}
      {loading && <p role="status">Videomeetings werden geladen.</p>}
      {!loading && meetings.length === 0 && <p className="dt-muted">Derzeit sind keine laufenden Videomeetings verfügbar.</p>}
      <div className="stage13-grid">
        {meetings.map(meeting => <section key={meeting.meetingId} className="dt-card stage13-card">
          <h2>{meeting.title}</h2>
          <p className="dt-muted">{formatDateTime(meeting.startsAt, timeZone)} bis {formatDateTime(meeting.endsAt, timeZone)}{meeting.locationName && ` · ${meeting.locationName}`}</p>
          <p>Kamera- und Mikrofonberechtigungen werden erst beim externen Anbieter erteilt. WeVerein öffnet nur den hinterlegten Verweis.</p>
          <p><a className="dt-btn dt-btn--primary" href={meeting.videoMeetingUrl!} target="_blank" rel="noopener noreferrer">Videomeeting beitreten</a></p>
        </section>)}
      </div>
    </div>
  </main></div>
}
