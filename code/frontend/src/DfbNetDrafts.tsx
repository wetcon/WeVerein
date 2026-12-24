import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'

type Summary = { id: string; externalNumber: string; firstName: string | null; lastName: string | null; issues: string[] }
type Draft = { id: string; externalNumber: string; fields: Record<string, string>; issues: string[]; version: string }
type Props = { version: number; onPrepareFile: (file: File, draft: { id: string; version: string }) => void }

/** Führt eine geschützte Entwurfsanfrage aus und zeigt fachliche Fehler an. */
async function draftRequest<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, { ...init, cache: 'no-store' })
  if (!response.ok) {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const messages = Object.values(body.errors).flat()
      if (messages.length) throw new Error(String(messages[0]))
    }
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') throw new Error(body.title)
    throw new Error(`Die Entwurfsanfrage ist fehlgeschlagen (${response.status}).`)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Kodiert unveränderte Quellspalten und überarbeitete Werte wieder als DFBNet-CSV. */
function draftFile(draft: Draft): File {
  const entries = Object.entries(draft.fields)
  /** Schützt Trennzeichen, Zeilenumbrüche und Anführungszeichen in einem CSV-Feld. */
  const quote = (value: string) => `"${value.replaceAll('"', '""')}"`
  const csv = `${entries.map(([key]) => quote(key)).join(';')}\r\n${entries.map(([, value]) => quote(value)).join(';')}\r\n`
  return new File([csv], 'dfbnet-entwurf.csv', { type: 'text/csv' })
}

/** Ergänzt im Editor fehlende Pflichtspalten, ohne die gespeicherte Fassung zu verändern. */
function editableFields(draft: Draft): Record<string, string> {
  const editable = { ...draft.fields }
  for (const required of ['Vorname', 'Nachname', 'Geburtsdatum', 'Straße', 'Ort', 'PLZ']) {
    if (!Object.keys(editable).some((key) => key.toLowerCase() === required.toLowerCase())) editable[required] = ''
  }
  return editable
}

/** Verwaltet vertrauliche DFBNet-Entwürfe bis zur erneuten Vorschau oder bestätigten Löschung. */
export default function DfbNetDrafts({ version, onPrepareFile }: Props) {
  const [summaries, setSummaries] = useState<Summary[]>([])
  const [draft, setDraft] = useState<Draft | null>(null)
  const [fields, setFields] = useState<Record<string, string>>({})
  const [dirty, setDirty] = useState(false)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [refresh, setRefresh] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    draftRequest<Summary[]>('/api/imports/dfbnet/drafts', { signal: controller.signal })
      .then(setSummaries)
      .catch((cause: unknown) => { if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Entwürfe konnten nicht geladen werden.') })
    return () => controller.abort()
  }, [version, refresh])

  /** Lädt die aktuelle Fassung eines ausgewählten Entwurfs. */
  async function open(id: string) {
    setLoading(true); setError(''); setNotice(''); setConfirmDelete(false)
    try {
      const current = await draftRequest<Draft>(`/api/imports/dfbnet/drafts/${encodeURIComponent(id)}`)
      setDraft(current); setFields(editableFields(current)); setDirty(false)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Entwurf konnte nicht geladen werden.')
    } finally { setLoading(false) }
  }

  /** Speichert alle vorhandenen Quellfelder gegen die geladene Version. */
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setLoading(true); setError(''); setNotice('')
    try {
      const saved = await draftRequest<Draft>(`/api/imports/dfbnet/drafts/${encodeURIComponent(draft.id)}`, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ version: draft.version, fields }),
      })
      setDraft(saved); setFields(saved.fields); setDirty(false)
      setNotice('Der Entwurf wurde gespeichert. Prüfen Sie ihn erneut vor der Übernahme.')
      setRefresh((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Entwurf konnte nicht gespeichert werden.')
    } finally { setLoading(false) }
  }

  /** Löscht nur die ausdrücklich bestätigte, unveränderte Fassung. */
  async function remove() {
    if (!draft) return
    setLoading(true); setError(''); setNotice('')
    try {
      await draftRequest<void>(`/api/imports/dfbnet/drafts/${encodeURIComponent(draft.id)}`, {
        method: 'DELETE', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ version: draft.version }),
      })
      setDraft(null); setConfirmDelete(false); setDirty(false)
      setNotice('Der Entwurf wurde gelöscht.')
      setRefresh((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Entwurf konnte nicht gelöscht werden.')
    } finally { setLoading(false) }
  }

  return <details>
    <summary>Importentwürfe ({summaries.length})</summary>
    {error && <p className="dt-error" role="alert">{error}</p>}
    {notice && <p role="status">{notice}</p>}
    {summaries.length === 0 && <p>Es sind keine Importentwürfe gespeichert.</p>}
    <ul>{summaries.map((item) => <li key={item.id}>
      {[item.firstName, item.lastName].filter(Boolean).join(' ') || 'Ohne Namen'} ({item.externalNumber}){' '}
      <button className="dt-btn dt-btn--secondary" type="button" disabled={loading || dirty} onClick={() => void open(item.id)}>Entwurf öffnen</button>
    </li>)}</ul>
    {draft && <div>
      <p>Entwurf {draft.externalNumber}. Speichern Sie Änderungen und prüfen Sie die Daten erneut vor der Übernahme.</p>
      <ul>{draft.issues.map((issue) => <li key={issue}>{issue}</li>)}</ul>
      <form onSubmit={(event) => void save(event)}>
        <div className="dt-table-scroll"><table className="dt-table" aria-label="Entwurfsfelder">
          <thead><tr><th>Feld</th><th>Wert</th></tr></thead>
          <tbody>{Object.entries(fields).map(([key, value]) => <tr key={key}><th scope="row">{key}</th><td>
            <textarea className="dt-input" aria-label={key} value={value} disabled={loading || key.toLowerCase() === 'mitglieds-nr'} onChange={(event) => {
              setFields((current) => ({ ...current, [key]: event.target.value })); setDirty(true)
            }} />
          </td></tr>)}</tbody>
        </table></div>
        <button className="dt-btn dt-btn--secondary" type="submit" disabled={loading || !dirty}>Entwurf speichern</button>
        {dirty && <button className="dt-btn dt-btn--secondary" type="button" disabled={loading} onClick={() => { setFields(editableFields(draft)); setDirty(false) }}>Änderungen verwerfen</button>}
      </form>
      <button className="dt-btn dt-btn--primary" type="button" disabled={loading || dirty} onClick={() => onPrepareFile(draftFile(draft), { id: draft.id, version: draft.version })}>Vorschau des Entwurfs erstellen</button>{' '}
      {!confirmDelete
        ? <button className="dt-btn dt-btn--danger" type="button" disabled={loading} onClick={() => setConfirmDelete(true)}>Entwurf löschen</button>
        : <div role="alert"><p>Dieser Entwurf wird dauerhaft gelöscht.</p>
          <button className="dt-btn dt-btn--danger" type="button" disabled={loading} onClick={() => void remove()}>Löschung bestätigen</button>{' '}
          <button className="dt-btn dt-btn--secondary" type="button" disabled={loading} onClick={() => setConfirmDelete(false)}>Abbrechen</button>
        </div>}
    </div>}
  </details>
}
