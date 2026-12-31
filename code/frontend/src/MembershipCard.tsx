import { useEffect, useMemo, useState } from 'react'
import QRCode from 'qrcode'
import NavigationIcon from './NavigationIcon'

type MemberCard = {
  organizationName: string | null
  displayName: string | null
  memberNumber: number | null
  active: boolean
  entryDate: string | null
  validUntil: string
  verificationUrl: string | null
  logoDataUrl: string | null
}

/** Formatiert ein ISO-Datum als Tag.Monat.Jahr ohne Zeitzonenverschiebung. */
function germanDate(value: string | null) {
  if (!value) return '–'
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value)
  return match ? `${match[3]}.${match[2]}.${match[1]}` : value
}

/** Lädt den eigenen Mitgliedsausweis und meldet Lade-, Fehler- oder Ausweisstatus. */
function useOwnCard() {
  const [card, setCard] = useState<MemberCard | null>(null)
  const [status, setStatus] = useState<'loading' | 'ready' | 'error'>('loading')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/member-access/membership-card', { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error()
        return await response.json() as MemberCard
      })
      .then((result) => { if (!controller.signal.aborted) { setCard(result); setStatus('ready') } })
      .catch(() => { if (!controller.signal.aborted) setStatus('error') })
    return () => controller.abort()
  }, [attempt])

  return { card, status, retry: () => { setStatus('loading'); setAttempt((value) => value + 1) } }
}

/** Erzeugt die Mitgliedsausweis-Karte mit Vereinslogo, Name, Nummer, Status und Gültigkeit. */
function Card({ card, large = false }: { card: MemberCard; large?: boolean }) {
  const [qr, setQr] = useState<string | null>(null)
  useEffect(() => {
    let active = true
    if (!card.active || !card.verificationUrl) return
    const target = `${window.location.origin}/${card.verificationUrl.replace(/^\/+/, '')}`
    void QRCode.toString(target, { type: 'svg', margin: 0, errorCorrectionLevel: 'M' })
      .then((svg) => { if (active) setQr(`data:image/svg+xml;utf8,${encodeURIComponent(svg)}`) })
      .catch(() => { if (active) setQr(null) })
    return () => { active = false }
  }, [card.active, card.verificationUrl])

  const showQr = card.active && !!card.verificationUrl
  return <article className={`member-card${large ? ' member-card--large' : ''}`} aria-label="Mitgliedsausweis">
    <div className="member-card__head">
      {card.logoDataUrl
        ? <img className="member-card__logo" src={card.logoDataUrl} alt="Vereinslogo" />
        : <span className="member-card__logo member-card__logo--empty" aria-hidden="true" />}
      <div>
        <span className="member-card__kicker">MITGLIEDSAUSWEIS</span>
        <p className="member-card__org">{card.organizationName ?? 'Mein Verein'}</p>
      </div>
    </div>
    <h2 className="member-card__name">{card.displayName ?? 'Mitglied'}</h2>
    <dl className="member-card__fields">
      <div><dt>MITGLIEDSNUMMER</dt><dd className="dt-cell-mono">{card.memberNumber ?? '–'}</dd></div>
      <div><dt>STATUS</dt><dd><span className={`dt-badge ${card.active ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{card.active ? 'Aktiv' : 'Ausgetreten'}</span></dd></div>
      <div><dt>MITGLIED SEIT</dt><dd className="dt-cell-mono">{germanDate(card.entryDate)}</dd></div>
      <div><dt>GÜLTIG BIS</dt><dd className="dt-cell-mono">{germanDate(card.validUntil)}</dd></div>
    </dl>
    <div className="member-card__foot">
      {showQr
        ? qr
          ? <>{!large && <p>Zur Prüfung QR-Code vorzeigen.</p>}<img className={`member-card__qr${large ? ' member-card__qr--large' : ''}`} src={qr} alt="QR-Code zur Prüfung des Ausweises" /></>
          : <p role="status">QR-Code wird erstellt.</p>
        : <p>Dieser Ausweis ist nicht mehr gültig.</p>}
    </div>
  </article>
}

/** Meldet den Ausweisstatus an die Profilzeile zurück. */
export type MemberCardStatus = 'active' | 'ended' | 'error'

/** Lädt den eigenen Mitgliedsausweis und zeigt ihn mit der Aktion zur Prüfung an. */
export function MemberMembershipCard({ onShowCheck, onRetry, onStatus }: { onShowCheck: () => void; onRetry?: () => void; onStatus?: (status: MemberCardStatus) => void }) {
  const { card, status, retry } = useOwnCard()

  useEffect(() => {
    if (status === 'error') onStatus?.('error')
    else if (status === 'ready' && card) onStatus?.(card.active ? 'active' : 'ended')
  }, [status, card, onStatus])

  if (status === 'loading') return <p role="status" className="member-app__feedback">Mitgliedsausweis wird geladen.</p>

  if (status === 'error' || !card) return <section className="member-portal-section" aria-label="Mitgliedsausweis">
    <p role="alert">Der Mitgliedsausweis konnte nicht geladen werden.</p>
    <div className="profile-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { onRetry?.(); retry() }}>
      <NavigationIcon name="refresh" />Erneut laden</button></div>
  </section>

  return <section className="member-portal-section member-card-view" aria-label="Mitgliedsausweis">
    <Card card={card} />
    {card.active && <button className="dt-btn dt-btn--primary member-card__action" type="button" onClick={onShowCheck}>Zur Prüfung anzeigen</button>}
    {!card.active && <p className="member-card-view__note">Bei Fragen wenden Sie sich an die Geschäftsstelle.</p>}
    <p className="member-card-view__note">Ohne Verbindung ist der Mitgliedsausweis nicht abrufbar.</p>
  </section>
}

/** Zeigt den eigenen QR-Code vergrößert im Vollbild zur Kontrolle am Eingang. */
export function MemberMembershipCardCheck({ onClose }: { onClose: () => void }) {
  const { card, status } = useOwnCard()

  return <section className="member-card-check" aria-label="Prüfansicht">
    <div className="member-card-check__bar">
      <button className="dt-btn dt-btn--secondary" type="button" onClick={onClose}><NavigationIcon name="close" />Schließen</button>
    </div>
    {status === 'loading' && <p role="status">Mitgliedsausweis wird geladen.</p>}
    {status === 'error' && <p role="alert">Der Mitgliedsausweis konnte nicht geladen werden.</p>}
    {status === 'ready' && card && (card.active
      ? <Card card={card} large />
      : <p>Dieser Ausweis ist nicht mehr gültig.</p>)}
  </section>
}

/** Prüft einen Mitgliedsausweis ohne Anmeldung über den Inhalt des QR-Codes. */
export default function MembershipCardVerificationPage({ token }: { token: string }) {
  const [result, setResult] = useState<Omit<MemberCard, 'entryDate' | 'verificationUrl' | 'logoDataUrl'> | null>(null)
  const [status, setStatus] = useState<'loading' | 'ready' | 'unavailable'>('loading')
  const load = useMemo(() => async (signal: AbortSignal) => {
    try {
      const response = await fetch(`/api/public/membership-cards/${encodeURIComponent(token)}`, { cache: 'no-store', signal })
      if (response.status === 404) { if (!signal.aborted) setStatus('unavailable'); return }
      if (!response.ok) throw new Error()
      const data = await response.json() as NonNullable<typeof result>
      if (!signal.aborted) { setResult(data); setStatus('ready') }
    } catch { if (!signal.aborted) setStatus('unavailable') }
  }, [token])

  useEffect(() => {
    const controller = new AbortController()
    document.title = 'Ausweisprüfung'
    void load(controller.signal)
    return () => controller.abort()
  }, [load])

  return <main className="member-card-verify">
    <h1 className="member-card-verify__title">Ausweisprüfung</h1>
    {status === 'loading' && <p role="status">Ausweis wird geprüft.</p>}
    {status === 'unavailable' && <p className="member-card-verify__error">Dieser Ausweis konnte nicht geprüft werden. Bitte prüfen Sie den QR-Code erneut.</p>}
    {status === 'ready' && result && <article className="member-card-verify__result" aria-label="Prüfergebnis">
      <span className={`dt-badge ${result.active ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{result.active ? 'Gültig' : 'Nicht gültig'}</span>
      <h2 className="member-card__name">{result.displayName ?? 'Mitglied'}</h2>
      <p>{result.organizationName ?? ''}</p>
      <dl>
        <div><dt>MITGLIEDSNUMMER</dt><dd className="dt-cell-mono">{result.memberNumber ?? '–'}</dd></div>
        <div><dt>GÜLTIG BIS</dt><dd className="dt-cell-mono">{germanDate(result.validUntil)}</dd></div>
      </dl>
      <p className="member-card-verify__note">Die Gültigkeit wird bei jeder Prüfung neu bestätigt.</p>
    </article>}
  </main>
}
