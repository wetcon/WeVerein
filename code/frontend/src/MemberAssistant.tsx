import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import NavigationIcon from './NavigationIcon'
import { MemberSheet } from './MemberPortalUi'
import { exchangeChange, exchangeRequest } from './memberPortalFormat'

type AssistantSource = { title: string; url: string; external: boolean; snippet?: string | null }
type AssistantResponse = { answer: string; sources: AssistantSource[] }
type AssistantMessage = { id: string; role: 'user' | 'assistant'; content: string; sources?: AssistantSource[] }
const historyLimit = 6

/** Zeigt den Vollbild-Chat mit dem automatischen Vereinsassistenten Herbert. */
export default function MemberAssistant({ timeZone, onBack }: { timeZone?: string; onBack: () => void }) {
  const [messages, setMessages] = useState<AssistantMessage[]>([])
  const [draft, setDraft] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [infoOpen, setInfoOpen] = useState(false)
  const heading = useRef<HTMLHeadingElement>(null)
  const history = useRef<HTMLDivElement>(null)

  useEffect(() => { heading.current?.focus() }, [])
  useLayoutEffect(() => {
    if (history.current) history.current.scrollTop = history.current.scrollHeight
  }, [messages, busy])

  /** Sendet die Frage ohne Speicherung samt kurzem Verlauf an Herbert und behält den Entwurf bei Fehlern. */
  async function ask(question: string) {
    const text = question.trim()
    if (!text || busy) return
    const previous = messages.slice(-historyLimit).map(({ role, content }) => ({ role, content }))
    const userMessage: AssistantMessage = { id: `user-${Date.now()}`, role: 'user', content: text }
    setMessages((current) => [...current, userMessage])
    setDraft('')
    setBusy(true)
    setError('')
    try {
      const response = await exchangeRequest<AssistantResponse>('assistant/chat', 'Herbert konnte die Frage nicht beantworten.', exchangeChange({ question: text, history: previous }))
      setMessages((current) => [...current, {
        id: `assistant-${Date.now()}`, role: 'assistant', content: response.answer, sources: response.sources,
      }])
    } catch (cause) {
      setMessages((current) => current.filter((message) => message.id !== userMessage.id))
      setDraft(text)
      setError(cause instanceof Error ? cause.message : 'Herbert konnte die Frage nicht beantworten.')
    } finally {
      setBusy(false)
    }
  }

  /** Verarbeitet das Formular der Eingabezeile. */
  function send(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    void ask(draft)
  }

  /** Formatiert den Zeitpunkt einer Nachricht in der Zeitzone der Organisation. */
  function displayTime(id: string) {
    const value = Number(id.split('-').at(-1))
    if (!Number.isFinite(value)) return ''
    try {
      return new Intl.DateTimeFormat('de-DE', { timeStyle: 'short', timeZone: timeZone ?? 'UTC' }).format(new Date(value))
    } catch {
      return new Intl.DateTimeFormat('de-DE', { timeStyle: 'short' }).format(new Date(value))
    }
  }

  return <div className="member-assistant">
    <div className="member-assistant__conversation">
      <div className="member-chat__head">
        <button type="button" className="member-top__action" aria-label="Zurück zur Startseite" onClick={onBack}><NavigationIcon name="back" /></button>
        <div className="member-top__title">
          <h2 ref={heading} tabIndex={-1}>Herbert</h2>
          <p>Automatischer Vereinsassistent</p>
        </div>
        <button type="button" className="member-top__action" aria-label="Über Herbert" title="Über Herbert" onClick={() => setInfoOpen(true)}><NavigationIcon name="info" /></button>
      </div>
      <div className="member-chat__history" role="region" aria-label="Gespräch mit Herbert" tabIndex={0} ref={history}>
        <p className="member-assistant__hint">Automatische Antworten. Angaben bitte in der verlinkten Ansicht prüfen. Der Verlauf wird nicht gespeichert.</p>
        {messages.length === 0 && !busy && <p className="member-assistant__empty">Stellen Sie eine Frage zu Terminen, Kursen, Beiträgen, Sitzungen, Dateien, dem Forum oder zur Bedienung der App.</p>}
        {messages.length > 0 && <ol className="member-exchange-list member-assistant__messages">
          {messages.map((message) => <li key={message.id} className={`member-chat__bubble${message.role === 'user' ? ' member-chat__bubble--own' : ''}`}>
            {message.role === 'assistant' && <strong>Herbert</strong>}
            <p>{message.content}</p>
            {message.sources && message.sources.length > 0 && <div className="member-assistant__sources">
              <span>Quellen:</span>
              <ul>
                {message.sources.map((source, index) => <li key={`${source.url}-${index}`}>
                  <a href={source.url} target={source.external ? '_blank' : undefined} rel={source.external ? 'noopener noreferrer' : undefined}>{source.title}</a>
                </li>)}
              </ul>
            </div>}
            <div className="member-chat__meta"><time>{displayTime(message.id)}</time></div>
          </li>)}
          {busy && <li className="member-assistant__status" role="status">Herbert sucht nach einer Antwort …</li>}
        </ol>}
      </div>
      <div className="member-chat__composer">
        {error && <p role="alert">{error}</p>}
        <form onSubmit={send}>
          <label className="dt-field">
            <span className="visually-hidden">Frage an Herbert</span>
            <textarea className="dt-input" rows={1} placeholder="Frage an Herbert" maxLength={2000} value={draft}
              onChange={(event) => setDraft(event.target.value)} readOnly={busy} />
          </label>
          <button className="member-chat__send" type="submit" aria-label="Senden" disabled={busy || !draft.trim()}><NavigationIcon name="send" /></button>
        </form>
      </div>
    </div>
    {infoOpen && <MemberSheet title="Über Herbert" onClose={() => setInfoOpen(false)}>
      <p>Herbert beantwortet Fragen zu Terminen, Kursen, Sitzungen, Dateien, Forum, Ihren eigenen Daten und der Hilfe.</p>
      <ul className="member-assistant__facts">
        <li><NavigationIcon name="check" />Automatische Funktion des Vereins, kein Chat mit Mitgliedern</li>
        <li><NavigationIcon name="check" />Nur lesender Zugriff auf Daten, die Sie ohnehin sehen dürfen</li>
        <li><NavigationIcon name="check" />Antworten nennen Quellen mit direkter Verlinkung</li>
        <li><NavigationIcon name="check" />Der Gesprächsverlauf wird nicht gespeichert</li>
        <li><NavigationIcon name="check" />Aktionen wie Buchungen werden nur verlinkt, nicht ausgeführt</li>
        <li><NavigationIcon name="check" />Durchsucht auch die öffentlichen Seiten des Holzschwanger SV, FuPa und die WeVerein-Hilfe</li>
      </ul>
      <button className="dt-btn dt-btn--primary" type="button" onClick={() => setInfoOpen(false)}>Schließen</button>
    </MemberSheet>}
  </div>
}
