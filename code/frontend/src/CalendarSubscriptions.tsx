import { useState } from 'react'

type CalendarLinks = { publicPath: string; personalPath: string | null }

/** Zeigt die lesbaren Kalenderadressen und verwaltet den persönlichen geheimen Link. */
export default function CalendarSubscriptions() {
  const [links, setLinks] = useState<CalendarLinks | null>(null)
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')

  /** Lädt oder erneuert die Linkadressen beziehungsweise widerruft den persönlichen Zugriff. */
  async function update(method: 'GET' | 'POST' | 'DELETE') {
    if (method === 'POST' && links?.personalPath && !window.confirm('Der bisherige persönliche Link wird ungültig. Fortfahren?')) return
    if (method === 'DELETE' && !window.confirm('Den persönlichen Kalenderlink widerrufen?')) return
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/calendar-subscriptions${method === 'GET' ? '' : '/personal'}`, { method, cache: 'no-store' })
      if (!response.ok) throw new Error()
      if (method === 'DELETE') {
        setLinks(current => current && { ...current, personalPath: null })
        setMessage('Der persönliche Link wurde widerrufen.')
      } else {
        setLinks(await response.json() as CalendarLinks)
        if (method === 'POST') setMessage('Der persönliche Link wurde erstellt. Frühere Links sind ungültig.')
      }
    } catch { setError('Die Kalenderlinks konnten nicht geladen oder geändert werden.') }
    finally { setBusy(false) }
  }

  /** Kopiert eine angezeigte Adresse, sofern die Zwischenablage verfügbar ist. */
  async function copy(path: string) {
    try { await navigator.clipboard.writeText(window.location.origin + path); setMessage('Link kopiert.'); setError('') }
    catch { setError('Kopieren nicht möglich. Bitte den Link im Feld markieren und kopieren.') }
  }

  return <section className="member-portal-section" aria-label="Kalender abonnieren">
    <h2>Kalender abonnieren</h2>
    <p>Abonnieren Sie einen Kalender über seine URL in Google Kalender oder einem anderen Kalenderprogramm. In Google Kalender wählen Sie auf der Webseite unter „Weitere Kalender“ die Option „Per URL“. Die Aktualisierung erfolgt durch das Kalenderprogramm und kann verzögert sein.</p>
    {!open ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setOpen(true); void update('GET') }}>Kalenderlinks anzeigen</button> : <>
      {error && <p role="alert">{error}</p>}{message && <p role="status">{message}</p>}
      {!links ? <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void update('GET')}>Links laden</button> : <>
        <p>Der öffentliche Kalender enthält nur öffentliche Vereinstermine. Dieser Link darf weitergegeben werden.</p>
        <label className="dt-field"><span className="dt-field__label">Öffentlicher Kalenderlink</span><input className="dt-input" readOnly value={window.location.origin + links.publicPath} onFocus={event => event.currentTarget.select()} /></label>
        <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void copy(links.publicPath)}>Öffentlichen Link kopieren</button>
        <p>Der persönliche Kalender enthält Ihre sichtbaren Vereinstermine und bestätigten Kurstermine. <strong>Halten Sie diesen Link geheim:</strong> Wer ihn kennt, kann Ihre Termine lesen.</p>
        {links.personalPath && <><label className="dt-field"><span className="dt-field__label">Persönlicher Kalenderlink</span><input className="dt-input" readOnly value={window.location.origin + links.personalPath} onFocus={event => event.currentTarget.select()} /></label>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void copy(links.personalPath!)}>Persönlichen Link kopieren</button>{' '}
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void update('DELETE')}>Persönlichen Link widerrufen</button>{' '}</>}
        <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void update('POST')}>{links.personalPath ? 'Persönlichen Link erneuern' : 'Persönlichen Link erstellen'}</button>
        {links.personalPath && <p>Nach dem Erneuern oder Widerrufen funktionieren alte Abos nicht mehr. Bereits im Kalenderprogramm gespeicherte Daten können dort bestehen bleiben.</p>}
      </>}
    </>}
  </section>
}
