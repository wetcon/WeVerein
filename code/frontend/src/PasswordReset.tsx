import { useState } from 'react'
import type { FormEvent } from 'react'
import LoginOrganization from './LoginOrganization'

type PasswordResetArea = 'administration' | 'members'
type Mode = 'request' | 'requested' | 'confirm' | 'invalid' | 'done'

type Props = {
  area: PasswordResetArea
  token: string | null
  requested: boolean
  onDone: () => void
}

/** Liest eine verständliche Fehlermeldung aus einer JSON- oder Textantwort. */
async function responseError(response: Response, fallback: string) {
  try {
    const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
    return Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? fallback
  } catch {
    return fallback
  }
}

/** Zeigt das Anfordern eines Passwort-Reset-Links und das Festlegen eines neuen Passworts. */
export default function PasswordReset({ area, token, requested, onDone }: Props) {
  const resetToken = token?.trim() ?? ''
  const [mode, setMode] = useState<Mode>(() => resetToken ? 'confirm' : requested ? 'request' : 'request')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const base = area === 'administration' ? '/api/auth/password-reset' : '/api/member-access/password-reset'

  /** Sendet die Reset-Anforderung und zeigt danach stets die neutrale Bestätigung. */
  async function requestReset(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setError('')
    try {
      const response = await fetch(`${base}/request`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email }),
      })
      if (response.status === 429) throw new Error('Zu viele Anfragen. Bitte versuchen Sie es in einer Minute erneut.')
      if (!response.ok) throw new Error(await responseError(response, 'Die Anforderung konnte derzeit nicht gesendet werden.'))
      setMode('requested')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Anforderung konnte derzeit nicht gesendet werden.')
    } finally {
      setBusy(false)
    }
  }

  /** Prüft die Passwortbestätigung lokal und speichert das neue Passwort über den Reset-Token. */
  async function confirmReset(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    if (password !== confirmation) { setError('Die Passwörter stimmen nicht überein.'); return }
    setBusy(true)
    try {
      const response = await fetch(`${base}/confirm`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ token: resetToken, password }),
      })
      if (response.status === 404) {
        setMode('invalid'); setError('Der Link ist ungültig oder abgelaufen.'); return
      }
      if (response.status === 429) throw new Error('Zu viele Anfragen. Bitte versuchen Sie es in einer Minute erneut.')
      if (!response.ok) throw new Error(await responseError(response, 'Das Passwort konnte nicht gespeichert werden.'))
      setPassword(''); setConfirmation('')
      setMode('done')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Das Passwort konnte nicht gespeichert werden.')
    } finally {
      setBusy(false)
    }
  }

  const heading = 'Passwort zurücksetzen'
  return <>
    <LoginOrganization />
    <p className="dt-kicker">{area === 'administration' ? 'Administration' : 'Mitgliederbereich'}</p>
    <h1 id="password-reset-title">{heading}<span className="dt-dot">.</span></h1>

    {mode === 'request' && <form className="dt-form" onSubmit={requestReset}>
      <p>Geben Sie die E-Mail-Adresse Ihres Kontos ein. Wir senden Ihnen einen einmalig gültigen Link zum Zurücksetzen.</p>
      <label className="dt-field"><span className="dt-field__label">E-Mail-Adresse</span>
        <input className="dt-input" type="email" required autoComplete="username" value={email} onChange={(event) => setEmail(event.target.value)} />
      </label>
      {error && <p className="dt-error" role="alert">{error}</p>}
      <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}>{busy ? 'Wird gesendet' : 'Link zum Zurücksetzen senden'}</button>
      <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={onDone}>Zur Anmeldung</button>
    </form>}

    {mode === 'requested' && <div className="dt-form">
      <p role="status">Wenn zu dieser Adresse ein Konto besteht, wurde eine E-Mail mit einem Link zum Zurücksetzen versendet.</p>
      <button className="dt-btn dt-btn--primary" type="button" onClick={onDone}>Zur Anmeldung</button>
    </div>}

    {mode === 'confirm' && <form className="dt-form" onSubmit={confirmReset}>
      <p>Legen Sie ein neues Passwort für Ihr Konto fest. Der Link ist 60 Minuten gültig.</p>
      <label className="dt-field"><span className="dt-field__label">Neues Passwort</span>
        <input className="dt-input" type="password" required minLength={12} autoComplete="new-password" value={password} onChange={(event) => setPassword(event.target.value)} />
      </label>
      <label className="dt-field"><span className="dt-field__label">Passwort bestätigen</span>
        <input className="dt-input" type="password" required minLength={12} autoComplete="new-password" value={confirmation} onChange={(event) => setConfirmation(event.target.value)} />
      </label>
      <p className="dt-muted">Mindestens 12 Zeichen mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen.</p>
      {error && <p className="dt-error" role="alert">{error}</p>}
      <button className="dt-btn dt-btn--primary" type="submit" disabled={busy}>{busy ? 'Wird gespeichert' : 'Passwort speichern'}</button>
      <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={onDone}>Abbrechen</button>
    </form>}

    {mode === 'invalid' && <div className="dt-form">
      {error && <p className="dt-error" role="alert">{error}</p>}
      <button className="dt-btn dt-btn--primary" type="button" onClick={() => { setMode('request'); setError(''); setPassword(''); setConfirmation('') }}>Neuen Link anfordern</button>
      <button className="dt-btn dt-btn--secondary" type="button" onClick={onDone}>Zur Anmeldung</button>
    </div>}

    {mode === 'done' && <div className="dt-form">
      <p role="status">Ihr Passwort wurde geändert. Sie können sich jetzt anmelden.</p>
      <button className="dt-btn dt-btn--primary" type="button" onClick={onDone}>Zur Anmeldung</button>
    </div>}
  </>
}
