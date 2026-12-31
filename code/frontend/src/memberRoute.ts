import { useCallback, useEffect, useState } from 'react'

export type PortalTab = 'start' | 'events' | 'contributions' | 'community' | 'profile'
export type CommunitySection = 'chat' | 'forum' | 'polls' | 'files'
export type PortalView = 'event' | 'room' | 'thread' | 'poll' | 'contact' | 'requests' | 'request' | 'notifications' | 'folder' | 'membershipCard' | 'membershipCardCheck'
export type PortalRoute = { tab: PortalTab; section?: CommunitySection; view?: PortalView; id?: string; title?: string }
type RouteState = { memberRoute?: PortalRoute; memberDepth?: number } | null

/** Liest das Ziel aus dem Verlaufseintrag oder ersatzweise aus einem Terminlink. */
function currentRoute(): PortalRoute {
  const stored = (window.history.state as RouteState)?.memberRoute
  if (stored) return (stored.view as string | undefined) === 'directory' ? { tab: 'profile' } : stored
  const eventId = new URLSearchParams(window.location.hash.slice(1)).get('termin')
  return eventId ? { tab: 'events', view: 'event', id: eventId } : { tab: 'start' }
}

/** Liefert die übergeordnete Ansicht für „Zurück“ ohne vorherigen Eintrag in dieser App. */
function parentRoute({ tab, section, view }: PortalRoute): PortalRoute {
  if (view === 'request') return { tab, view: 'requests' }
  if (view === 'membershipCardCheck') return { tab, view: 'membershipCard' }
  return { tab, section }
}

/** Verbindet die Ansichten der Mitglieder-App mit der Zurück-Funktion von Browser und Gerät. */
export function useMemberRoute() {
  const [route, setRoute] = useState<PortalRoute>(currentRoute)

  useEffect(() => {
    /** Übernimmt Zurück, Vorwärts und neu geöffnete Terminlinks. */
    const sync = () => setRoute(currentRoute())
    window.addEventListener('popstate', sync)
    window.addEventListener('hashchange', sync)
    return () => {
      window.removeEventListener('popstate', sync)
      window.removeEventListener('hashchange', sync)
    }
  }, [])

  /** Öffnet eine Ansicht als neuen Verlaufseintrag oder ersetzt den aktuellen. */
  const navigate = useCallback((next: PortalRoute, replace = false) => {
    const depth = (window.history.state as RouteState)?.memberDepth ?? 0
    const url = window.location.pathname + window.location.search
    if (replace) window.history.replaceState({ memberRoute: next, memberDepth: depth }, '', url)
    else window.history.pushState({ memberRoute: next, memberDepth: depth + 1 }, '', url)
    setRoute(next)
  }, [])

  /** Kehrt zur vorherigen Ansicht zurück, ohne die App ungewollt zu verlassen. */
  const goBack = useCallback(() => {
    if (((window.history.state as RouteState)?.memberDepth ?? 0) > 0) window.history.back()
    else navigate(parentRoute(currentRoute()), true)
  }, [navigate])

  /** Schließt ein Blatt nur, wenn es nach einer Serverantwort noch geöffnet ist. */
  const closeView = useCallback((view: PortalView) => {
    if (currentRoute().view === view) goBack()
  }, [goBack])

  /** Beginnt nach einem Sitzungswechsel wieder beim Einstieg oder beim verlinkten Termin. */
  const resetRoute = useCallback(() => {
    window.history.replaceState(null, '')
    setRoute(currentRoute())
  }, [])

  return { route, navigate, goBack, closeView, resetRoute }
}
