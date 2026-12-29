import { useEffect, useState } from 'react'
import { portalDateTime } from './memberPortalFormat'
import NavigationIcon from './NavigationIcon'
import { notifications } from './notificationApi'

type Notice = { id: string; kind: string; createdAt: string; readAt: string | null; title: string; startsAt: string; changes: string }
type Inbox = { items: Notice[]; unreadCount: number; total: number }
type Device = { id: string; label: string; current: boolean; createdAt: string }
/** Beschreibt die für die Push-Freigabe relevanten Serverangaben des Mitgliederkontos. */
export type NotificationSettings = { channels: Record<string, boolean>; enabled: boolean; publicKey?: string; simulated: boolean }
type Settings = NotificationSettings

/** Zeigt nur erfolgreich ermittelte Ungelesen-Zähler und lädt sie auch bei Rückkehr in die App neu. */
export function NoticeBell({ open }: { open: () => void }) {
  const [count, setCount] = useState<number>()
  useEffect(() => {
    let active = true
    /** Aktualisiert den Stand auch nach Rückkehr aus einer anderen App oder einem Hintergrundtab. */
    const refresh = () => {
      if (document.visibilityState === 'hidden') return
      void notifications<Inbox>().then(result => { if (active) setCount(result.unreadCount) }).catch(() => {})
    }
    refresh()
    window.addEventListener('focus', refresh)
    document.addEventListener('visibilitychange', refresh)
    const timer = window.setInterval(refresh, 60000)
    return () => {
      active = false
      window.clearInterval(timer)
      window.removeEventListener('focus', refresh)
      document.removeEventListener('visibilitychange', refresh)
    }
  }, [])
  return <button className="member-top__action member-bell" type="button" onClick={open} aria-label={count ? `Benachrichtigungen, ${count} ungelesen` : 'Benachrichtigungen'}>
    <NavigationIcon name="notifications" />{count ? <span className="member-count">{count}</span> : null}
  </button>
}

/** Liefert die Art der iOS-Ausführung, weil Web Push dort nur in der installierten App mit HTTPS und nach Freigabe funktioniert. */
function applePlatform(): 'ios' | 'ipados' | '' {
  if (/iPhone|iPad|iPod/.test(navigator.userAgent)) return 'ios'
  if (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1) return 'ipados'
  return ''
}

/** Prüft, ob die Web-App als eigenständige App läuft, einschließlich der iOS-Safari-Kennzeichnung. */
function isStandalone() {
  return window.matchMedia('(display-mode: standalone)').matches ||
    (navigator as Navigator & { standalone?: boolean }).standalone === true
}

/** Erklärt fehlende Voraussetzungen, ohne vorab eine Berechtigung anzufordern. */
function pushProblem(settings: Settings) {
  if (settings.simulated) return ''
  if (!window.isSecureContext) return 'Für Push auf diesem Gerät ist HTTPS erforderlich.'
  if (!settings.enabled) return 'Web Push ist auf diesem Server nicht eingerichtet.'
  const apple = applePlatform()
  if (apple) {
    if (!isStandalone()) return 'Bitte installieren Sie WeVerein auf dem Home-Bildschirm und starten Sie die App dort. Push funktioniert auf iPhone und iPad nur in der installierten Web-App.'
    if (!('serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window))
      return 'Diese iOS-Version unterstützt Web Push noch nicht. Bitte aktualisieren Sie auf iOS 16.4 oder neuer.'
  } else if (!('serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window)) {
    return 'Dieser Browser unterstützt Web Push nicht. Bitte verwenden Sie einen aktuellen Browser.'
  }
  return Notification.permission === 'denied'
    ? (apple ? 'Push ist für diese App blockiert. Erlauben Sie Mitteilungen für WeVerein in den iOS-Einstellungen.'
      : 'Push ist blockiert. Erlauben Sie Benachrichtigungen in den Website-Einstellungen.')
    : ''
}

/** Registriert nach einem Tastendruck das aktuelle Browserabonnement oder ein isoliertes Testgerät. */
async function activate(settings: Settings, label: string) {
  if (settings.simulated) {
    await notifications('/devices', 'POST', { label, endpoint: `simulation:${Date.now()}`, p256dh: '', auth: '' })
    return
  }
  if (await Notification.requestPermission() !== 'granted') throw new Error()
  await navigator.serviceWorker.register('/sw.js')
  const registration = await navigator.serviceWorker.ready
  const subscription = await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: settings.publicKey })
  const { endpoint, keys } = subscription.toJSON()
  await notifications('/devices', 'POST', { label, endpoint, ...keys })
}

/** Meldet ein bereits freigegebenes Browserabonnement erneut beim Backend an, etwa nach einer Sitzungsänderung oder einem Browsertausch. */
async function renew(registration: ServiceWorkerRegistration, label: string) {
  const subscription = await registration.pushManager.getSubscription()
  if (!subscription) throw new Error()
  const { endpoint, keys } = subscription.toJSON()
  await notifications('/devices', 'POST', { label, endpoint, ...keys })
}

/** Prüft, ob dieses Gerät bereits Push darf, und bringt dann ein veraltetes oder fehlendes Abonnement mit dem Serverstand in Einklang. */
export async function syncPushDevice(settings: Settings, label: string): Promise<boolean> {
  if (settings.simulated) return false
  if (typeof Notification === 'undefined' || Notification.permission !== 'granted') return false
  if (!('serviceWorker' in navigator && 'PushManager' in window)) return false
  const [registration, devices] = await Promise.all([navigator.serviceWorker.ready, notifications<Device[]>('/devices')])
  const current = devices.find(device => device.current)
  const subscription = await registration.pushManager.getSubscription()
  if (!current && !subscription) return false
  await renew(registration, current?.label ?? label)
  return true
}

/** Verbindet die persönliche Liste, die Kanalwahl und die Geräteverwaltung im Mitgliederprofil. */
export default function MemberNotifications({ timeZone, open }: { timeZone?: string; open: (id: string) => void }) {
  const [inbox, setInbox] = useState<Inbox>()
  const [settings, setSettings] = useState<Settings>()
  const [devices, setDevices] = useState<Device[]>([])
  const [label, setLabel] = useState('Mein Gerät')
  const [unread, setUnread] = useState<boolean>(window.history.state?.onlyUnread ?? false)
  const [page, setPage] = useState<number>(window.history.state?.noticePage ?? 1)
  const [refresh, setRefresh] = useState(0)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [status, setStatus] = useState('')
  useEffect(() => {
    let active = true
    Promise.all([notifications<Inbox>(`?unread=${unread}&page=${page}`), notifications<Settings>('/preferences'), notifications<Device[]>('/devices')])
      .then(([list, preferences, registered]) => {
        if (!active) return
        setInbox(list); setSettings(preferences); setDevices(registered)
        const position = window.history.state?.noticeScroll
        if (position) requestAnimationFrame(() => {
          if (!active) return
          const scroller = document.querySelector<HTMLElement>('.member-app')
          if (scroller && scroller.scrollHeight > scroller.clientHeight) scroller.scrollTop = position
          else window.scrollTo(0, position)
        })
      }).catch(() => { if (active) setError('Benachrichtigungen konnten nicht geladen werden.') })
    return () => { active = false }
  }, [unread, page, refresh])

  /** Meldet Änderungen erst nach erfolgreichem Speichern und lädt den Serverstand nach. */
  async function run(action: () => Promise<unknown>, message = '') {
    setBusy(true); setError(''); setStatus('')
    try {
      const result = await action() as { message?: string } | undefined
      setStatus(result?.message ?? message); setRefresh(v => v + 1)
    } catch { setError('Die Aktion ist fehlgeschlagen. Bitte prüfen Sie Ihre Berechtigung und Verbindung.') }
    finally { setBusy(false) }
  }

  /** Aktualisiert die Seitenauswahl ohne einen veralteten Ausschnitt anzuzeigen. */
  function filter(only: boolean, number: number) {
    if (unread === only && page === number) return
    window.history.replaceState({ ...window.history.state, noticeScroll: 0, onlyUnread: only, noticePage: number }, '')
    setInbox(undefined); setUnread(only); setPage(number)
  }

  const problem = settings ? pushProblem(settings) : ''
  return <section className="member-group member-notices" aria-label="Meine Hinweise">
    {error && <div role="alert">{error} <button type="button" className="dt-btn dt-btn--secondary" onClick={() => { setError(''); setRefresh(v => v + 1) }}>Erneut versuchen</button></div>}
    {!inbox && !error && <p role="status">Hinweise werden geladen …</p>}
    {inbox && <>
      <div className="profile-actions">{['Alle', 'Ungelesen'].map((text, index) => <button key={text} type="button" className={`dt-btn dt-btn--${unread === !!index ? 'primary' : 'secondary'}`} aria-pressed={unread === !!index} onClick={() => filter(!!index, 1)}>{text}</button>)}
        <button type="button" className="dt-btn dt-btn--secondary" disabled={busy || !inbox.unreadCount} onClick={() => void run(async () => { await notifications('/read-all', 'POST'); filter(unread, 1) })}>Alle als gelesen markieren</button></div>
      {!inbox.total && <p>{unread ? 'Keine ungelesenen Benachrichtigungen' : 'Keine Benachrichtigungen'}</p>}
      <ul className="member-group__card">{inbox.items.map(n => <li key={n.id}><button type="button" className="member-row" onClick={() => {
        const scroller = document.querySelector<HTMLElement>('.member-app')
        const position = scroller && scroller.scrollHeight > scroller.clientHeight ? scroller.scrollTop : window.scrollY
        window.history.replaceState({ ...window.history.state, noticeScroll: position }, ''); open(n.id)
      }}><span className="member-row__text"><strong>{n.kind === 'Cancelled' ? 'Termin abgesagt' : 'Termin geändert'}: {n.title}</strong>
        <span>{portalDateTime(n.startsAt, timeZone)}</span>
        {n.changes && <span>{n.changes}</span>}
        <span>{n.readAt ? 'Gelesen' : 'Ungelesen'} · {portalDateTime(n.createdAt, timeZone)}</span></span></button></li>)}</ul>
      {(page > 1 || inbox.total > 25) && <div className="profile-actions"><button className="dt-btn dt-btn--secondary" disabled={page === 1} onClick={() => filter(unread, page - 1)}>Zurück</button>
        <button className="dt-btn dt-btn--secondary" disabled={page * 25 >= inbox.total} onClick={() => filter(unread, page + 1)}>Weiter</button></div>}
    </>}
    {settings && <><section aria-labelledby="notice-settings-title">
      <h2 id="notice-settings-title">Einstellungen</h2>
      <div className="member-group__card notice-channels">
        <div className="notice-channels__head" aria-hidden="true"><span>Anlass</span><span>In WeVerein</span><span>Push</span></div>
        {(['Changed', 'Cancelled'] as const).map(kind => <div className="notice-channels__row" role="group" aria-labelledby={`notice-${kind}`} key={kind}>
          <strong id={`notice-${kind}`}>{kind === 'Changed' ? 'Terminänderung' : 'Terminabsage'}</strong>
          {['Inbox', 'Push'].map(channel => {
            const key = kind + channel
            const label = channel === 'Inbox' ? 'In WeVerein' : 'Push'
            return <label key={key} className="notice-channels__control">
              <span aria-hidden="true">{label}</span>
              <input type="checkbox" role="switch" aria-label={label} checked={settings.channels[key]}
                disabled={busy || (channel === 'Push' && !settings.enabled && !settings.channels[key])}
                onChange={event => { const value = event.target.checked; void run(() => notifications('/preferences', 'PUT', { [key]: value })) }} />
            </label>
          })}
        </div>)}
        <p className="notice-channels__note">E-Mail ist für beide Anlässe nicht verfügbar.</p>
      </div>
    </section>
      {!devices.length && (settings.channels.ChangedPush || settings.channels.CancelledPush) && <p>Bitte aktivieren Sie unter „Meine Geräte“ mindestens ein Gerät.</p>}
      <h2>Meine Geräte</h2>
      <div className="member-group__card member-app__card">
        <p>Der Push-Dienst Ihres Browsers vermittelt die Zustellung und verarbeitet dabei Verbindungsdaten wie IP-Adresse und Zeitpunkt. Sie können die Freigabe jederzeit über „Gerät entfernen“ widerrufen.</p>
        {problem && <p>{problem}</p>}
        {settings.simulated && <p>Simulation: Es werden keine Systembenachrichtigungen versendet.</p>}
        {!devices.some(d => d.current) && <><label className="dt-field">Gerätename<input className="dt-input" maxLength={80} value={label} onChange={e => setLabel(e.target.value)} /></label>
          <button className="dt-btn dt-btn--primary" type="button" disabled={!!problem || busy || !label.trim()} onClick={() => void run(() => activate(settings, label))}>{settings.simulated ? 'Testgerät hinzufügen' : 'Push auf diesem Gerät aktivieren'}</button></>}
        {devices.map(d => <div key={d.id}><p><strong>{d.label}</strong> · Aktiv{d.current && ' · Dieses Gerät'} · {portalDateTime(d.createdAt, timeZone)}</p>
          <div className="profile-actions"><button type="button" className="dt-btn dt-btn--secondary" disabled={busy} onClick={() => void run(() => notifications(`/devices/${d.id}/test`, 'POST'))}>Testnachricht senden</button>
            <button type="button" className="dt-btn dt-btn--secondary" disabled={busy} onClick={() => void run(() => notifications(`/devices/${d.id}`, 'DELETE'))}>Gerät entfernen</button></div></div>)}
        {status && <p role="status">{status}</p>}
      </div></>}
  </section>
}
