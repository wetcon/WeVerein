import { useState } from 'react'

type CalendarLinks = { publicPath: string; personalPath: string | null }

/** Zeigt die lesbaren Kalenderadressen und verwaltet den persönlichen geheimen Link. */
export default function CalendarSubscriptions() {
  const [links, setLinks] = useState<CalendarLinks | null>(null)
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [feedback, setFeedback] = useState<{ target: 'public' | 'personal-copy' | 'personal-management'; text: string; error?: boolean } | null>(null)

  /** Lädt oder erneuert die Linkadressen beziehungsweise widerruft den persönlichen Zugriff. */
  async function update(method: 'GET' | 'POST' | 'DELETE') {
    if (method === 'POST' && links?.personalPath && !window.confirm('Der bisherige persönliche Link wird ungültig. Fortfahren?')) return
    if (method === 'DELETE' && !window.confirm('Den persönlichen Kalenderlink widerrufen?')) return
    setBusy(true); setError(''); setFeedback(null)
    try {
      const response = await fetch(`/api/calendar-subscriptions${method === 'GET' ? '' : '/personal'}`, { method, cache: 'no-store' })
      if (!response.ok) throw new Error()
      if (method === 'DELETE') {
        setLinks(current => current && { ...current, personalPath: null })
        setFeedback({ target: 'personal-management', text: 'Der persönliche Link wurde widerrufen.' })
      } else {
        setLinks(await response.json() as CalendarLinks)
        if (method === 'POST') setFeedback({ target: 'personal-management', text: 'Der persönliche Link wurde erstellt. Frühere Links sind ungültig.' })
      }
    } catch {
      if (method === 'GET') setError('Die Kalenderlinks konnten nicht geladen werden.')
      else setFeedback({ target: 'personal-management', text: 'Der persönliche Link konnte nicht geändert werden.', error: true })
    }
    finally { setBusy(false) }
  }

  /** Kopiert eine angezeigte Adresse, sofern die Zwischenablage verfügbar ist. */
  async function copy(path: string, target: 'public' | 'personal-copy') {
    setFeedback(null); setError('')
    try { await navigator.clipboard.writeText(window.location.origin + path); setFeedback({ target, text: 'Link kopiert.' }) }
    catch { setFeedback({ target, text: 'Kopieren nicht möglich. Bitte den Link im Feld markieren und kopieren.', error: true }) }
  }

  return <section className="member-portal-section calendar-subscriptions" aria-label="Kalender abonnieren">
    <h2>Kalender abonnieren</h2>
    <p>Abonnieren Sie einen Kalender über seine URL. In Google Kalender wählen Sie auf der Webseite unter „Weitere Kalender“ die Option „Per URL“. Im klassischen Outlook wählen Sie im Kalender „Kalender öffnen“ und „Aus dem Internet“. In Outlook im Web oder Outlook.com wählen Sie „Kalender hinzufügen“ und „Vom Web abonnieren“. Fügen Sie jeweils den Link ein. Die Aktualisierung erfolgt durch das Kalenderprogramm und kann verzögert sein.</p>
    {!open ? <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setOpen(true); void update('GET') }}>Kalenderlinks anzeigen</button></div> : <>
      {error && <p className="dt-error" role="alert">{error}</p>}
      {!links ? <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void update('GET')}>{busy ? 'Links werden geladen …' : 'Links laden'}</button></div> : <>
        <p>Der öffentliche Kalender enthält nur öffentliche Vereinstermine. Dieser Link darf weitergegeben werden.</p>
        <label className="dt-field"><span className="dt-field__label">Öffentlicher Kalenderlink</span><input className="dt-input" readOnly value={window.location.origin + links.publicPath} onFocus={event => event.currentTarget.select()} /></label>
        <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => void copy(links.publicPath, 'public')}>Öffentlichen Link kopieren</button></div>
        {feedback?.target === 'public' && <p className={feedback.error ? 'dt-error' : 'dt-success'} role={feedback.error ? 'alert' : 'status'}>{feedback.text}</p>}
        <p>Der persönliche Kalender enthält Ihre sichtbaren Vereinstermine und bestätigten Kurstermine. <strong>Halten Sie diesen Link geheim:</strong> Wer ihn kennt, kann Ihre Termine lesen.</p>
        {links.personalPath && <>
          <label className="dt-field"><span className="dt-field__label">Persönlicher Kalenderlink</span><input className="dt-input" readOnly value={window.location.origin + links.personalPath} onFocus={event => event.currentTarget.select()} /></label>
          <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void copy(links.personalPath!, 'personal-copy')}>Persönlichen Link kopieren</button></div>
          {feedback?.target === 'personal-copy' && <p className={feedback.error ? 'dt-error' : 'dt-success'} role={feedback.error ? 'alert' : 'status'}>{feedback.text}</p>}
        </>}
        <div className="profile-actions">
          {links.personalPath && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void update('DELETE')}>Persönlichen Link widerrufen</button>}
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void update('POST')}>{links.personalPath ? 'Persönlichen Link erneuern' : 'Persönlichen Link erstellen'}</button>
        </div>
        {feedback?.target === 'personal-management' && <p className={feedback.error ? 'dt-error' : 'dt-success'} role={feedback.error ? 'alert' : 'status'}>{feedback.text}</p>}
        {links.personalPath && <p>Nach dem Erneuern oder Widerrufen funktionieren alte Abos nicht mehr. Bereits im Kalenderprogramm gespeicherte Daten können dort bestehen bleiben.</p>}
      </>}
    </>}
  </section>
}
