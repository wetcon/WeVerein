import { useEffect, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type PointerEvent as ReactPointerEvent, type ReactNode } from 'react'
import AppVersion from './AppVersion'
import NavigationIcon from './NavigationIcon'

const SIDEBAR_WIDTH_KEY = 'weverein.sidebarWidth'
const DEFAULT_SIDEBAR_WIDTH = 256
const MIN_SIDEBAR_WIDTH = 200
const MAX_SIDEBAR_WIDTH = 480

/** Begrenzt die Seitenleistenbreite auf den zulässigen Bereich. */
function clampSidebarWidth(value: number) {
  return Math.min(MAX_SIDEBAR_WIDTH, Math.max(MIN_SIDEBAR_WIDTH, Math.round(value)))
}

/** Liest die gespeicherte Seitenleistenbreite und fällt bei ungültigen Werten auf 256 px zurück. */
function storedSidebarWidth() {
  try {
    const stored = Number(window.localStorage.getItem(SIDEBAR_WIDTH_KEY))
    return Number.isFinite(stored) && stored > 0 ? clampSidebarWidth(stored) : DEFAULT_SIDEBAR_WIDTH
  } catch {
    return DEFAULT_SIDEBAR_WIDTH
  }
}

/** Verwendet auf kleinen Bildschirmen einen modalen Navigationsdialog mit nativem Fokusfang und ermöglicht am Desktop das Verbreitern der Seitenleiste. */
export default function Sidebar({ children }: { children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const drag = useRef<{ startX: number; startWidth: number } | null>(null)
  const [compact, setCompact] = useState(() => matchMedia('(max-width: 959px)').matches)
  const [width, setWidth] = useState(storedSidebarWidth)
  useEffect(() => {
    const media = matchMedia('(max-width: 959px)')
    const change = () => setCompact(media.matches)
    media.addEventListener('change', change)
    return () => media.removeEventListener('change', change)
  }, [])
  useEffect(() => {
    try { window.localStorage.setItem(SIDEBAR_WIDTH_KEY, String(width)) } catch { /* Breite bleibt nur für die Sitzung erhalten. */ }
  }, [width])
  useEffect(() => () => { document.body.classList.remove('dt-sidebar-resizing') }, [])

  /** Startet das Ziehen des Trennsteilers und merkt sich Ausgangsbreite und Zeigerposition. */
  function startResize(event: ReactPointerEvent<HTMLDivElement>) {
    if (event.button !== 0) return
    event.preventDefault()
    drag.current = { startX: event.clientX, startWidth: width }
    event.currentTarget.setPointerCapture(event.pointerId)
    document.body.classList.add('dt-sidebar-resizing')
  }

  /** Passt die Seitenleiste während des Ziehens an die waagerechte Zeigerbewegung an. */
  function resize(event: ReactPointerEvent<HTMLDivElement>) {
    if (!drag.current) return
    setWidth(clampSidebarWidth(drag.current.startWidth + event.clientX - drag.current.startX))
  }

  /** Beendet das Ziehen und entfernt die globale Breitenanzeige. */
  function finishResize(event: ReactPointerEvent<HTMLDivElement>) {
    if (!drag.current) return
    drag.current = null
    document.body.classList.remove('dt-sidebar-resizing')
    if (event.currentTarget.hasPointerCapture(event.pointerId)) event.currentTarget.releasePointerCapture(event.pointerId)
  }

  /** Ändert die Breite per Pfeiltasten, Home und End für eine tastaturbedienbare Alternative. */
  function resizeWithKeyboard(event: ReactKeyboardEvent<HTMLDivElement>) {
    let next = width
    if (event.key === 'ArrowLeft') next = width - 16
    else if (event.key === 'ArrowRight') next = width + 16
    else if (event.key === 'Home') next = MIN_SIDEBAR_WIDTH
    else if (event.key === 'End') next = MAX_SIDEBAR_WIDTH
    else return
    event.preventDefault()
    setWidth(clampSidebarWidth(next))
  }

  if (!compact) return (
    <div className="dt-sidebar-shell" style={{ width: `${width}px` }}>
      <aside className="dt-sidebar">{children}<AppVersion /></aside>
      <div
        className="dt-sidebar__resizer"
        role="separator"
        aria-orientation="vertical"
        aria-label="Breite der Seitenleiste ändern"
        aria-valuemin={MIN_SIDEBAR_WIDTH}
        aria-valuemax={MAX_SIDEBAR_WIDTH}
        aria-valuenow={width}
        aria-valuetext={`${width} Pixel`}
        tabIndex={0}
        title="Ziehen oder Pfeiltasten verwenden, um die Seitenleiste zu verbreitern"
        onPointerDown={startResize}
        onPointerMove={resize}
        onPointerUp={finishResize}
        onPointerCancel={finishResize}
        onDoubleClick={() => setWidth(DEFAULT_SIDEBAR_WIDTH)}
        onKeyDown={resizeWithKeyboard}
      />
    </div>
  )
  return <>
    <button className="menu-open" type="button" aria-haspopup="dialog" onClick={() => dialog.current?.showModal()}>
      <NavigationIcon name="menu" />Menü
    </button>
    <dialog className="menu-dialog" aria-label="Menü" ref={dialog} onClick={event => {
      if (event.target === dialog.current) dialog.current?.close()
      const clicked = (event.target as Element).closest('nav button, nav a')
      if (clicked && !(clicked.tagName === 'BUTTON' && clicked.hasAttribute('aria-expanded'))) {
        dialog.current?.close()
        requestAnimationFrame(() => {
          const title = document.querySelector('main h1')
          if (title instanceof HTMLElement) { title.tabIndex = -1; title.focus() }
        })
      }
    }}>
      <div className="dt-sidebar">
        <button className="dt-btn dt-btn--secondary" onClick={() => dialog.current?.close()}>Menü schließen</button>
        {children}
        <AppVersion />
      </div>
    </dialog>
  </>
}

/** Stellt den Startpunkt vor die berechtigten Fachbereiche. */
export function Navigation({ children, dashboard = false }: { children: ReactNode; dashboard?: boolean }) {
  return <nav aria-label="Hauptnavigation">
    <a className={`dt-nav__item ${dashboard ? 'is-active' : ''}`} href="/" aria-current={dashboard ? 'page' : undefined}>
      <NavigationIcon name="dashboard" />Dashboard
    </a>
    {children}
  </nav>
}
