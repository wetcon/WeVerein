import { useEffect, useState } from 'react'
import type { ChangeEvent } from 'react'
import { isValidIban, normalizeIban } from './iban'

type Account = { id: string; version: string; payerMemberId: string | null; externalPayerId: string | null; iban: string | null; accountHolder: string | null; bic: string | null; bankName: string | null }
type MandateDocument = { fileName: string; contentType: string; uploadedAt: string }
type Mandate = { id: string; version: string; reference: string; status: string; grantedAt: string | null; validFrom: string | null; sourceIndicator: string | null; requiresReview: boolean; document?: MandateDocument | null }
type PaymentDetails = { accounts: Account[]; mandates: Mandate[]; sources: { importedAt: string; fields: Record<string, string> }[] }
type Field = { key: string; label: string; value: string; type?: 'date' | 'boolean' }

/** Speichert einen direkten Formularentwurf als geprüfte Einzel- oder Mehrfeldänderung. */
async function sendCorrection(memberId: string, kind: 'accounts' | 'mandates', id: string, body: Record<string, unknown>) {
  const response = await fetch(`/api/members/${encodeURIComponent(memberId)}/payment-details/${kind}/${encodeURIComponent(id)}`, {
    method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  })
  if (response.ok) return
  if (!response.headers.get('content-type')?.includes('json')) throw new Error(`Die Änderung konnte nicht gespeichert werden (${response.status}).`)
  const problem = await response.json() as { title?: string; errors?: Record<string, string[]> }
  throw new Error(Object.values(problem.errors ?? {}).flat().join(' ') || problem.title || `Die Änderung konnte nicht gespeichert werden (${response.status}).`)
}

/** Bestätigt genau eine Änderung oder die Löschung eines angezeigten Finanzdatensatzes in der Importvorschau. */
function PaymentCorrection({ memberId, kind, id, version, fields, onSaved }: {
  memberId: string; kind: 'accounts' | 'mandates'; id: string; version: string; fields: Field[]; onSaved: () => void
}) {
  const [field, setField] = useState('')
  const [value, setValue] = useState('')
  const [confirmed, setConfirmed] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const selected = fields.find((item) => item.key === field)

  /** Speichert nur die bestätigte Einzeländerung und meldet veraltete Daten ausdrücklich. */
  async function save() {
    setSaving(true); setError('')
    try {
      await sendCorrection(memberId, kind, id, { version, field, value: field === 'delete' ? null : value, confirmed })
      setField(''); setValue(''); setConfirmed(false); onSaved()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Änderung konnte nicht gespeichert werden.')
    } finally { setSaving(false) }
  }

  return <details className="finance-correction">
    <summary className="finance-correction__summary">Finanzdaten nachbearbeiten</summary>
    <div className="finance-correction__body">
      <label className="dt-field">
        <span className="dt-field__label">Angabe</span>
        <select className="dt-select" value={field} onChange={(event) => {
          const next = event.target.value
          setField(next); setValue(fields.find((item) => item.key === next)?.value ?? ''); setConfirmed(false); setError('')
        }}>
          <option value="">Bitte auswählen</option>
          {fields.map((item) => <option key={item.key} value={item.key}>{item.label}</option>)}
          <option value="delete">Datensatz löschen</option>
        </select>
      </label>
      {selected && <>
        <p className="finance-correction__hint">Bisheriger Wert: {selected.value || 'Nicht angegeben'}</p>
        <label className="dt-field">
          <span className="dt-field__label">Neuer Wert für {selected.label}</span>
          {selected.type === 'boolean'
            ? <select className="dt-select" value={value} onChange={(event) => { setValue(event.target.value); setConfirmed(false) }}>
              <option value="true">Prüfung erforderlich</option><option value="false">Prüfung abgeschlossen</option>
            </select>
            : <input className="dt-input" type={selected.type === 'date' ? 'date' : 'text'} value={value} onChange={(event) => { setValue(event.target.value); setConfirmed(false) }} />}
        </label>
        <p className="finance-correction__hint">Ein leerer Wert löscht die Angabe, sofern sie nicht erforderlich ist.</p>
      </>}
      {field && <div className="finance-correction__actions">
        <label className="dt-check"><input type="checkbox" checked={confirmed} onChange={(event) => setConfirmed(event.target.checked)} /> {field === 'delete'
          ? 'Ich bestätige die Löschung dieses Datensatzes.'
          : `Ich bestätige die Änderung von ${selected?.label}.`}</label>
        <button className={`dt-btn ${field === 'delete' ? 'dt-btn--danger' : 'dt-btn--secondary'}`} type="button" disabled={!confirmed || saving} onClick={() => void save()}>
          {field === 'delete' ? 'Datensatz löschen' : 'Änderung speichern'}
        </button>
      </div>}
      {error && <p className="dt-error" role="alert">{error}</p>}
    </div>
  </details>
}

/** Bearbeitet alle Felder einer Bankverbindung oder eines Mandats direkt in der jeweiligen Karte. */
function PaymentEditor({ memberId, kind, id, version, fields, onSaved }: {
  memberId: string; kind: 'accounts' | 'mandates'; id: string; version: string; fields: Field[]; onSaved: () => void
}) {
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(fields.map((item) => [item.key, item.value ?? ''])))
  const [confirmed, setConfirmed] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [ibanTouched, setIbanTouched] = useState(false)
  const ibanValue = values.iban ?? ''
  const ibanError = kind === 'accounts' && ibanValue.trim() !== '' && !isValidIban(ibanValue)
  const showIbanError = ibanError && (ibanTouched || normalizeIban(ibanValue).length >= 15)
  const ibanValid = kind === 'accounts' && ibanValue.trim() !== '' && !ibanError
  const changes = Object.fromEntries(fields.flatMap((item) => {
    const previous = kind === 'accounts' && item.key === 'iban' ? normalizeIban(item.value ?? '') : (item.value ?? '').trim()
    const next = kind === 'accounts' && item.key === 'iban' ? normalizeIban(values[item.key] ?? '') : (values[item.key] ?? '').trim()
    return previous === next ? [] : [[item.key, next === '' ? null : values[item.key] ?? '']]
  }))
  const hasChanges = Object.keys(changes).length > 0

  /** Sendet alle geänderten Felder gemeinsam und lädt danach die aktuelle Version. */
  async function save() {
    if (!hasChanges || !confirmed || ibanError) return
    setSaving(true); setError('')
    try {
      await sendCorrection(memberId, kind, id, { version, field: '', value: null, confirmed: true, changes })
      onSaved()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Änderung konnte nicht gespeichert werden.')
    } finally { setSaving(false) }
  }

  /** Löscht den Datensatz erst nach bestätigter Auswahl. */
  async function remove() {
    if (!confirmed) return
    setSaving(true); setError('')
    try {
      await sendCorrection(memberId, kind, id, { version, field: 'delete', value: null, confirmed: true })
      onSaved()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Datensatz konnte nicht gelöscht werden.')
    } finally { setSaving(false) }
  }

  /** Aktualisiert ein Eingabefeld und setzt die Bestätigung zurück. */
  function updateField(key: string, value: string) {
    setValues((current) => ({ ...current, [key]: key === 'iban' || key === 'bic' ? value.toUpperCase() : value }))
    setConfirmed(false)
    setError('')
  }

  return <div className="finance-editor">
    <p className="finance-editor__title">Daten bearbeiten</p>
    <div className="finance-editor__grid">
      {fields.map((item) => <label className={`dt-field${item.key === 'iban' && showIbanError ? ' is-error' : ''}`} key={item.key}>
        <span className="dt-field__label">{item.label}</span>
        {item.type === 'boolean'
          ? <select className="dt-select" aria-label={item.label} value={values[item.key] ?? 'false'} onChange={(event) => updateField(item.key, event.target.value)}>
            <option value="true">Prüfung erforderlich</option><option value="false">Prüfung abgeschlossen</option>
          </select>
          : <input
            className={`dt-input${item.key === 'iban' && showIbanError ? ' is-error' : ''}`}
            aria-label={item.label}
            aria-invalid={item.key === 'iban' && showIbanError ? true : undefined}
            aria-describedby={item.key === 'iban' && showIbanError ? `iban-error-${id}` : undefined}
            type={item.type === 'date' ? 'date' : 'text'}
            value={values[item.key] ?? ''}
            onChange={(event) => updateField(item.key, event.target.value)}
            onBlur={item.key === 'iban' ? () => setIbanTouched(true) : undefined}
            maxLength={item.key === 'iban' ? 34 : item.key === 'bic' ? 11 : item.key === 'bankName' || item.key === 'accountHolder' || item.key === 'reference' || item.key === 'sourceIndicator' ? 200 : undefined}
            autoComplete="off"
          />}
        {item.key === 'iban' && showIbanError && <span className="dt-field__error" id={`iban-error-${id}`} role="alert">Die IBAN ist ungültig.</span>}
        {item.key === 'iban' && ibanValid && !showIbanError && <span className="dt-field__hint">IBAN gültig.</span>}
      </label>)}
    </div>
    <div className="finance-editor__actions">
      <label className="dt-check"><input type="checkbox" checked={confirmed} onChange={(event) => setConfirmed(event.target.checked)} /> Ich bestätige die Änderung oder Löschung dieses Datensatzes.</label>
      <div className="finance-editor__buttons">
        <button className="dt-btn dt-btn--primary" type="button" disabled={!confirmed || saving || Boolean(ibanError) || !hasChanges} onClick={() => void save()}>
          {saving ? 'Speichern läuft' : kind === 'accounts' ? 'Bankverbindung speichern' : 'Mandat speichern'}
        </button>
        <button className="dt-btn dt-btn--danger" type="button" disabled={!confirmed || saving} onClick={() => void remove()}>Datensatz löschen</button>
      </div>
    </div>
    {error && <p className="dt-error" role="alert">{error}</p>}
  </div>
}

/** Lädt ein Mandatsformular hoch und zeigt die gespeicherte Datei im Profil an. */
function MandateDocumentView({ memberId, mandateId, storedDocument, canEdit, onChanged }: {
  memberId: string; mandateId: string; storedDocument: MandateDocument | null; canEdit: boolean; onChanged: () => void
}) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [previewUrl, setPreviewUrl] = useState('')
  const [previewType, setPreviewType] = useState('')
  const [previewBusy, setPreviewBusy] = useState(false)

  useEffect(() => () => { if (previewUrl) URL.revokeObjectURL(previewUrl) }, [previewUrl])

  /** Überträgt die ausgewählte Datei und aktualisiert danach die Mandatsdaten. */
  async function upload(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (!file) return
    setBusy(true); setError(''); setMessage('')
    try {
      const formData = new FormData()
      formData.append('document', file)
      const response = await fetch(`/api/members/${encodeURIComponent(memberId)}/payment-details/mandates/${encodeURIComponent(mandateId)}/document`, {
        method: 'PUT', body: formData,
      })
      if (!response.ok) {
        if (!response.headers.get('content-type')?.includes('json')) throw new Error(`Das Mandatsformular konnte nicht gespeichert werden (${response.status}).`)
        const problem = await response.json() as { title?: string; errors?: Record<string, string[]> }
        throw new Error(Object.values(problem.errors ?? {}).flat().join(' ') || problem.title || `Das Mandatsformular konnte nicht gespeichert werden (${response.status}).`)
      }
      setMessage('Mandatsformular wurde gespeichert.')
      onChanged()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Das Mandatsformular konnte nicht gespeichert werden.')
    } finally { setBusy(false) }
  }

  /** Lädt die gespeicherte Datei und zeigt sie direkt in der Karte an. */
  async function show() {
    setPreviewBusy(true); setError('')
    try {
      const response = await fetch(`/api/members/${encodeURIComponent(memberId)}/payment-details/mandates/${encodeURIComponent(mandateId)}/document`, { cache: 'no-store' })
      if (!response.ok) throw new Error(`Das Mandatsformular konnte nicht geladen werden (${response.status}).`)
      const blob = await response.blob()
      setPreviewType(blob.type || storedDocument?.contentType || '')
      setPreviewUrl(URL.createObjectURL(blob))
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Das Mandatsformular konnte nicht geladen werden.')
    } finally { setPreviewBusy(false) }
  }

  return <div className="mandate-document">
    <p className="finance-editor__title">Mandatsformular</p>
    {storedDocument
      ? <div className="mandate-document__meta">
        <span>{storedDocument.fileName}</span>
        <span className="dt-muted">{new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(storedDocument.uploadedAt))}</span>
      </div>
      : <p className="finance-empty">Kein Mandatsformular gespeichert.</p>}
    {error && <p className="dt-error" role="alert">{error}</p>}
    {message && <p className="dt-success" role="status">{message}</p>}
    <div className="mandate-document__actions">
      {storedDocument && <button className="dt-btn dt-btn--secondary" type="button" disabled={previewBusy} onClick={() => void show()}>{previewBusy ? 'Wird geladen' : 'Anzeigen'}</button>}
      {canEdit && <label className="dt-btn dt-btn--secondary mandate-document__upload">
        {storedDocument ? 'Formular ersetzen' : 'Formular hochladen'}
        <input className="visually-hidden" type="file" aria-label="Mandatsformular hochladen" accept=".pdf,.png,.jpg,.jpeg,.webp,application/pdf,image/png,image/jpeg,image/webp" disabled={busy} onChange={(event) => void upload(event)} />
      </label>}
    </div>
    {previewUrl && <div className="mandate-document__preview">
      <div className="mandate-document__preview-head">
        <span>{storedDocument?.fileName ?? 'Mandatsformular'}</span>
        <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setPreviewUrl(''); setPreviewType('') }}>Vorschau schließen</button>
      </div>
      {previewType.startsWith('image/')
        ? <img className="mandate-document__image" src={previewUrl} alt={storedDocument?.fileName ?? 'Mandatsformular'} />
        : <iframe className="mandate-document__frame" src={previewUrl} title={storedDocument?.fileName ?? 'Mandatsformular'} />}
    </div>}
  </div>
}

/** Zeigt finanzberechtigten Konten die übernommenen Zahlungsdaten und geschützte Quellhistorie. */
export default function DfbNetPaymentDetails({ memberId, canEdit = true, direct = false }: { memberId: string; canEdit?: boolean; direct?: boolean }) {
  const [open, setOpen] = useState(direct)
  const [details, setDetails] = useState<PaymentDetails | null>(null)
  const [error, setError] = useState('')
  const [revision, setRevision] = useState(0)

  useEffect(() => {
    if (!open && !direct) return
    const controller = new AbortController()
    fetch(`/api/members/${encodeURIComponent(memberId)}/payment-details`, { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error(`Die Finanz- und Quellhistorie konnte nicht geladen werden (${response.status}).`)
        return await response.json() as PaymentDetails
      })
      .then(setDetails)
      .catch((cause: unknown) => { if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Die Finanz- und Quellhistorie konnte nicht geladen werden.') })
    return () => controller.abort()
  }, [memberId, open, direct, revision])

  const content = <>
    {error && <p className="dt-error" role="alert">{error}</p>}
    {(open || direct) && !details && !error && <p className="dt-muted" role="status">Finanzdaten und Quellhistorie werden geladen.</p>}
    {details && <>
      <div className="finance-group">
        <h3>Bankverbindungen</h3>
        {details.accounts.length === 0 ? <p className="finance-empty">Keine Bankverbindungen vorhanden.</p> : <ul className="finance-list">{details.accounts.map((account) =>
          <li className="finance-item" key={account.id}>
            <p className="finance-item__summary">{account.externalPayerId ? 'Externer Zahler' : account.payerMemberId === memberId ? 'Mitglied' : 'Zahlendes Mitglied'}: {account.iban}{account.accountHolder && ` · Kontoinhaber: ${account.accountHolder}`}{account.bic && ` · ${account.bic}`}{account.bankName && ` · ${account.bankName}`}</p>
            {direct ? <PaymentEditor key={`${account.id}-${account.version}`} memberId={memberId} kind="accounts" id={account.id} version={account.version} onSaved={() => setRevision((current) => current + 1)} fields={[
              { key: 'iban', label: 'IBAN', value: account.iban ?? '' },
              { key: 'accountHolder', label: 'Kontoinhaber', value: account.accountHolder ?? '' },
              { key: 'bic', label: 'BIC', value: account.bic ?? '' }, { key: 'bankName', label: 'Kreditinstitut', value: account.bankName ?? '' },
            ]} /> : canEdit && <PaymentCorrection memberId={memberId} kind="accounts" id={account.id} version={account.version} onSaved={() => setRevision((current) => current + 1)} fields={[
              { key: 'iban', label: 'IBAN', value: account.iban ?? '' },
              { key: 'accountHolder', label: 'Kontoinhaber', value: account.accountHolder ?? '' },
              { key: 'bic', label: 'BIC', value: account.bic ?? '' }, { key: 'bankName', label: 'Kreditinstitut', value: account.bankName ?? '' },
            ]} />}
          </li>)}</ul>}
      </div>
      <div className="finance-group">
        <h3>Mandate</h3>
        {details.mandates.length === 0 ? <p className="finance-empty">Keine Mandate vorhanden.</p> : <ul className="finance-list">{details.mandates.map((mandate) =>
          <li className="finance-item" key={mandate.id}>
            <p className="finance-item__summary">{mandate.reference} · {mandate.status === 'Active' ? 'Aktiv' : mandate.status}{mandate.grantedAt && ` · Unterschrift: ${mandate.grantedAt}`}{mandate.validFrom && ` · Gültig ab: ${mandate.validFrom}`}{mandate.sourceIndicator && ` · Merkmal: ${mandate.sourceIndicator}`}{mandate.requiresReview && ' · Prüfung erforderlich'}</p>
            {direct ? <PaymentEditor key={`${mandate.id}-${mandate.version}`} memberId={memberId} kind="mandates" id={mandate.id} version={mandate.version} onSaved={() => setRevision((current) => current + 1)} fields={[
              { key: 'reference', label: 'Mandatsreferenz', value: mandate.reference }, { key: 'grantedAt', label: 'Unterschriftsdatum', value: mandate.grantedAt ?? '', type: 'date' },
              { key: 'validFrom', label: 'Gültig ab', value: mandate.validFrom ?? '', type: 'date' }, { key: 'sourceIndicator', label: 'Mandatsmerkmal', value: mandate.sourceIndicator ?? '' },
              { key: 'requiresReview', label: 'Prüfstatus', value: String(mandate.requiresReview), type: 'boolean' },
            ]} /> : canEdit && <PaymentCorrection memberId={memberId} kind="mandates" id={mandate.id} version={mandate.version} onSaved={() => setRevision((current) => current + 1)} fields={[
              { key: 'reference', label: 'Mandatsreferenz', value: mandate.reference }, { key: 'grantedAt', label: 'Unterschriftsdatum', value: mandate.grantedAt ?? '', type: 'date' },
              { key: 'validFrom', label: 'Gültig ab', value: mandate.validFrom ?? '', type: 'date' }, { key: 'sourceIndicator', label: 'Mandatsmerkmal', value: mandate.sourceIndicator ?? '' },
              { key: 'requiresReview', label: 'Prüfstatus', value: String(mandate.requiresReview), type: 'boolean' },
            ]} />}
            {direct && <MandateDocumentView memberId={memberId} mandateId={mandate.id} storedDocument={mandate.document ?? null} canEdit={canEdit} onChanged={() => setRevision((current) => current + 1)} />}
          </li>)}</ul>}
      </div>
      <div className="finance-group">
        <h3>Quellhistorie</h3>
        {details.sources.length === 0 ? <p className="finance-empty">Keine Quelldaten vorhanden.</p> : details.sources.map((source, index) => <details className="finance-source" key={`${source.importedAt}-${index}`}>
          <summary className="finance-source__summary">Quelldaten vom {new Date(source.importedAt).toLocaleString('de-DE')}</summary>
          <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Feld</th><th>Wert</th></tr></thead><tbody>
            {Object.entries(source.fields).filter(([, value]) => value.trim()).map(([key, value]) => <tr key={key}><th scope="row">{key}</th><td>{value}</td></tr>)}
          </tbody></table></div>
        </details>)}
      </div>
    </>}
  </>

  if (direct) return <section className="profile-section profile-section--first finance-history finance-history--direct">
    <div className="finance-history__body">{content}</div>
  </section>

  return <details className="profile-section finance-history" onToggle={(event) => {
    if (event.target !== event.currentTarget) return
    setOpen(event.currentTarget.open); setError(''); setDetails(null)
  }}>
    <summary className="profile-section__toggle">Finanzdaten und Quellhistorie anzeigen</summary>
    <div className="finance-history__body">{content}</div>
  </details>
}
