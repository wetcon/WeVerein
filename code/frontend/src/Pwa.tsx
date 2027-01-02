import { useEffect, useId, useRef, useState, useSyncExternalStore } from 'react'
import NavigationIcon from './NavigationIcon'

type InstallPromptEvent = Event & {
  prompt: () => Promise<void>
}

let installPrompt: InstallPromptEvent | null = null
const installListeners = new Set<() => void>()

/** Bewahrt das einmalige Browserangebot auch auf, solange keine Installationsaktion sichtbar ist. */
function setInstallPrompt(next: InstallPromptEvent | null) {
  installPrompt = next
  installListeners.forEach((listener) => listener())
}

/** Meldet eine Installationsaktion für Änderungen des Browserangebots an. */
function subscribeInstallPrompt(listener: () => void) {
  installListeners.add(listener)
  return () => { installListeners.delete(listener) }
}

window.addEventListener('beforeinstallprompt', (event) => {
  event.preventDefault()
  setInstallPrompt(event as InstallPromptEvent)
})
window.addEventListener('appinstalled', () => setInstallPrompt(null))

/** Zeigt einen Hinweis an, solange keine Netzwerkverbindung besteht, ohne geschützte Daten anzuzeigen. */
export function OfflineNotice() {
  const [online, setOnline] = useState(() => navigator.onLine)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine)
    window.addEventListener('online', update)
    window.addEventListener('offline', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update) }
  }, [])
  if (online) return null
  return <p className="dt-offline-notice" role="status">Keine Netzwerkverbindung. Geschützte Daten werden nicht offline angezeigt.</p>
}

/** Meldet eine im Hintergrund aktivierte neue App-Version und bietet das Neuladen an. */
export function UpdateNotice() {
  const [available, setAvailable] = useState(false)
  useEffect(() => {
    if (!import.meta.env.PROD || !('serviceWorker' in navigator)) return
    const hadController = Boolean(navigator.serviceWorker.controller)
    /** Zeigt den Neuladehinweis, sobald ein neuer Service Worker die Seite übernommen hat. */
    const update = () => { if (hadController) setAvailable(true) }
    navigator.serviceWorker.addEventListener('controllerchange', update)
    return () => navigator.serviceWorker.removeEventListener('controllerchange', update)
  }, [])
  if (!available) return null
  return <div className="dt-update-notice" role="status">
    <span>Neue Version verfügbar.</span>
    <button type="button" className="dt-btn dt-btn--secondary" onClick={() => window.location.reload()}>Jetzt neu laden</button>
  </div>
}

/** Prüft, ob die aktuelle Ansicht als installierte App geöffnet ist. */
function isStandalone() {
  return window.matchMedia('(display-mode: standalone)').matches ||
    (navigator as Navigator & { standalone?: boolean }).standalone === true
}

/** Bietet im Browser die Installation oder eine passende Anleitung an. */
export function InstallAppButton({ row = false }: { row?: boolean }) {
  const prompt = useSyncExternalStore(subscribeInstallPrompt, () => installPrompt)
  const [standalone, setStandalone] = useState(isStandalone)
  const dialog = useRef<HTMLDialogElement>(null)
  const headingId = useId()

  useEffect(() => {
    const media = window.matchMedia('(display-mode: standalone)')
    /** Passt die Aktion an, wenn der Browser in den App-Anzeigemodus wechselt. */
    const updateDisplayMode = () => setStandalone(isStandalone())
    media.addEventListener('change', updateDisplayMode)
    return () => media.removeEventListener('change', updateDisplayMode)
  }, [])

  /** Öffnet den Browserdialog oder bei fehlendem Angebot die Installationshilfe. */
  async function install() {
    if (prompt) {
      setInstallPrompt(null)
      try {
        await prompt.prompt()
        return
      } catch {
        // Manche Browser verwerfen das Angebot vor dem Öffnen des Dialogs.
      }
    }
    dialog.current?.showModal()
  }

  if (standalone) return null
  return <>
    <button className={row ? 'member-row' : 'dt-btn dt-btn--secondary'} type="button" onClick={() => void install()}>
      <NavigationIcon name="install" />{row ? <span className="member-row__text"><strong>Als App installieren</strong></span> : 'Als App installieren'}
      {row && <NavigationIcon name="profile" />}
    </button>
    <dialog className="dt-card dt-install-dialog" ref={dialog} aria-labelledby={headingId}>
      <h2 id={headingId}>WeVerein als App installieren</h2>
      {!window.isSecureContext && <p>Die Installation ist nur über eine sichere Verbindung (HTTPS) möglich.</p>}
      <ul>
        <li><strong>Android:</strong> Öffnen Sie das Browsermenü und wählen Sie „App installieren“ oder „Zum Startbildschirm hinzufügen“.</li>
        <li><strong>iPhone und iPad:</strong> Öffnen Sie die Seite in Safari. Wählen Sie „Teilen“ und dann „Zum Home-Bildschirm“.</li>
        <li><strong>Computer:</strong> Verwenden Sie die Installationsfunktion Ihres Browsers, sofern sie dort angeboten wird.</li>
      </ul>
      <form method="dialog"><button type="submit" className="dt-btn dt-btn--secondary"><NavigationIcon name="close" />Schließen</button></form>
    </dialog>
  </>
}
