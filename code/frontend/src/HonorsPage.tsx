import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type FeeExemptionScope = 'None' | 'Main' | 'All'
type AnniversaryStages = {
  ageEnabled: boolean
  ageStages: number[]
  membershipYearsEnabled: boolean
  membershipYearStages: number[]
}
type Honor = {
  honorId: string
  name: string
  description: string | null
  feeExemptionScope: FeeExemptionScope
  isActive: boolean
}
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canWrite: boolean
  permissions: string[]
  busy: boolean
  onLogout: () => void
  onNavigateMembers: () => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
}

const scopeLabels: Record<FeeExemptionScope, string> = {
  None: 'Keine Beitragsbefreiung',
  Main: 'Beiträge des Hauptvereins',
  All: 'Alle Beiträge',
}

/** Liest eine verständliche Fehlermeldung aus einer API-Antwort. */
async function errorMessage(response: Response) {
  const fallback = `Die Anfrage ist fehlgeschlagen (${response.status}).`
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length > 0) return String(errors[0])
    }
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') return body.title
  } catch {
    return fallback
  }
  return fallback
}

/** Führt eine API-Anfrage aus und meldet HTTP-Fehler sichtbar. */
async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) throw new Error(await errorMessage(response))
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Zerlegt eine durch Leerzeichen getrennte Jahresliste in Zahlen; ungültige Eingaben liefern null. */
function parseStageList(value: string): number[] | null {
  const tokens = value.trim().split(/\s+/).filter(Boolean)
  const stages: number[] = []
  for (const token of tokens) {
    if (!/^\d+$/.test(token)) return null
    const stage = Number(token)
    if (!Number.isSafeInteger(stage)) return null
    stages.push(stage)
  }
  return stages
}

/** Verwaltet den organisationsgebundenen Katalog der Ehrungen einschließlich Beitragsbefreiung und Aktivstatus. */
function HonorsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canWrite, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [honors, setHonors] = useState<Honor[]>([])
  const [loading, setLoading] = useState(true)
  const [working, setWorking] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [editing, setEditing] = useState<Honor | 'new' | null>(null)
  const [deleting, setDeleting] = useState<Honor | null>(null)
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [scope, setScope] = useState<FeeExemptionScope>('None')
  const [isActive, setIsActive] = useState(true)
  const [modalError, setModalError] = useState('')
  const [version, setVersion] = useState(0)
  const [stages, setStages] = useState<AnniversaryStages | null>(null)
  const [ageStagesInput, setAgeStagesInput] = useState('')
  const [membershipYearStagesInput, setMembershipYearStagesInput] = useState('')
  const [stagesSaving, setStagesSaving] = useState(false)
  const [stagesError, setStagesError] = useState('')
  const [stagesNotice, setStagesNotice] = useState('')

  useEffect(() => {
    const abort = new AbortController()
    setLoading(true)
    requestJson<Honor[]>('/api/honors', { signal: abort.signal })
      .then((items) => {
        setHonors(items)
        setError('')
      })
      .catch((cause: unknown) => {
        if (!abort.signal.aborted) setError(cause instanceof Error ? cause.message : 'Ehrungen konnten nicht geladen werden.')
      })
      .finally(() => { if (!abort.signal.aborted) setLoading(false) })
    requestJson<AnniversaryStages>('/api/organization/anniversary-stages', { signal: abort.signal })
      .then((items) => {
        if (abort.signal.aborted) return
        setStages(items)
        setAgeStagesInput(items.ageStages.join(' '))
        setMembershipYearStagesInput(items.membershipYearStages.join(' '))
      })
      .catch((cause: unknown) => {
        if (!abort.signal.aborted) setStagesError(cause instanceof Error ? cause.message : 'Jubiläumsstufen konnten nicht geladen werden.')
      })
    return () => abort.abort()
  }, [version])

  useEffect(() => {
    if (!editing && !deleting) return
    function closeOnEscape(event: KeyboardEvent) {
      if (event.key !== 'Escape' || working) return
      setEditing(null)
      setDeleting(null)
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [editing, deleting, working])

  /** Öffnet den Dialog für eine neue oder vorhandene Ehrung. */
  function openEditor(honor?: Honor) {
    setError('')
    setNotice('')
    setModalError('')
    setName(honor?.name ?? '')
    setDescription(honor?.description ?? '')
    setScope(honor?.feeExemptionScope ?? 'None')
    setIsActive(honor?.isActive ?? true)
    setEditing(honor ?? 'new')
  }

  /** Speichert eine neue Ehrung oder Änderungen am Katalog nach serverseitiger Prüfung. */
  async function saveHonor(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!editing) return
    setWorking(true)
    setModalError('')
    try {
      const body = JSON.stringify({
        name: name.trim(),
        description: description.trim() || null,
        feeExemptionScope: scope,
        isActive,
      })
      if (editing === 'new') {
        await requestJson<Honor>('/api/honors', {
          method: 'POST', headers: { 'Content-Type': 'application/json' }, body,
        })
        setNotice('Die Ehrung wurde angelegt.')
      } else {
        await requestJson<Honor>(`/api/honors/${encodeURIComponent(editing.honorId)}`, {
          method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body,
        })
        setNotice('Die Ehrung wurde gespeichert.')
      }
      setEditing(null)
      setVersion((value) => value + 1)
    } catch (cause) {
      setModalError(cause instanceof Error ? cause.message : 'Die Ehrung konnte nicht gespeichert werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Deaktiviert oder aktiviert eine Ehrung. */
  async function toggleActive(honor: Honor) {
    setWorking(true)
    setError('')
    setNotice('')
    try {
      await requestJson<Honor>(`/api/honors/${encodeURIComponent(honor.honorId)}`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ isActive: !honor.isActive }),
      })
      setNotice(honor.isActive ? 'Die Ehrung wurde deaktiviert.' : 'Die Ehrung wurde aktiviert.')
      setVersion((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Status konnte nicht geändert werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Speichert die Jubiläumsstufen nach Prüfung durch das Backend. */
  async function saveStages() {
    if (!stages) return
    setStagesSaving(true)
    setStagesError('')
    setStagesNotice('')
    try {
      const ageStages = parseStageList(ageStagesInput)
      const membershipYearStages = parseStageList(membershipYearStagesInput)
      if (!ageStages || !membershipYearStages) {
        setStagesError('Bitte geben Sie die Jubiläumsjahre als ganze Zahlen durch Leerzeichen getrennt ein.')
        return
      }
      const saved = await requestJson<AnniversaryStages>('/api/organization/anniversary-stages', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          ageStages,
          ageEnabled: stages.ageEnabled,
          membershipYearStages,
          membershipYearsEnabled: stages.membershipYearsEnabled,
        }),
      })
      setStages(saved)
      setAgeStagesInput(saved.ageStages.join(' '))
      setMembershipYearStagesInput(saved.membershipYearStages.join(' '))
      setStagesNotice('Die Jubiläumsstufen wurden gespeichert.')
    } catch (cause) {
      setStagesError(cause instanceof Error ? cause.message : 'Die Jubiläumsstufen konnten nicht gespeichert werden.')
    } finally {
      setStagesSaving(false)
    }
  }

  /** Ändert einen Wert der Jubiläumsstufen im lokalen Formularzustand. */
  function updateStages(patch: Partial<AnniversaryStages>) {
    setStages((current) => current ? { ...current, ...patch } : current)
  }

  /** Löscht eine Ehrung nach ausdrücklicher Bestätigung und zeigt Backend-Konflikte im Dialog. */
  async function confirmDelete() {
    if (!deleting) return
    setWorking(true)
    setModalError('')
    try {
      await requestJson<void>(`/api/honors/${encodeURIComponent(deleting.honorId)}`, { method: 'DELETE' })
      setDeleting(null)
      setNotice('Die Ehrung wurde gelöscht.')
      setVersion((value) => value + 1)
    } catch (cause) {
      setModalError(cause instanceof Error ? cause.message : 'Die Ehrung konnte nicht gelöscht werden.')
    } finally {
      setWorking(false)
    }
  }

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      administrationSection="honors"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
      onNavigateHonors={() => undefined}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Administration</p><h1>Ehrungen<span className="dt-dot">.</span></h1></div>
        {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => openEditor()}>Ehrung anlegen</button>}
      </header>
      <div className="dt-content">
        {!editing && !deleting && error && <p className="dt-error" role="alert">{error}</p>}
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {!loading && !canWrite && <p className="dt-muted" role="status">Sie können diese Daten lesen, aber nicht bearbeiten.</p>}
        {loading && <p role="status">Ehrungen werden geladen.</p>}
        {!loading && <section className="dt-tablecard" aria-label="Ehrungen">
          <div className="dt-tablecard__head"><span>Ehrungen</span></div>
          {honors.length === 0
            ? <p className="dt-muted">Keine Ehrungen angelegt.</p>
            : <div className="dt-table-scroll">
              <table className="dt-table">
                <thead><tr>
                  <th>Name</th><th>Beschreibung</th><th>Beitragsbefreiung</th><th>Status</th>
                  {canWrite && <th>Aktionen</th>}
                </tr></thead>
                <tbody>
                  {honors.map((honor) => <tr key={honor.honorId}>
                    <td>{honor.name}</td>
                    <td>{honor.description || '–'}</td>
                    <td>{scopeLabels[honor.feeExemptionScope] ?? honor.feeExemptionScope}</td>
                    <td><span className={`dt-badge ${honor.isActive ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{honor.isActive ? 'Aktiv' : 'Deaktiviert'}</span></td>
                    {canWrite && <td>
                      <div className="profile-actions">
                        <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => openEditor(honor)}>Bearbeiten</button>
                        <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => void toggleActive(honor)}>
                          {honor.isActive ? 'Deaktivieren' : 'Aktivieren'}
                        </button>
                        <button className="dt-btn dt-btn--danger" type="button" disabled={working} onClick={() => { setError(''); setNotice(''); setModalError(''); setDeleting(honor) }}>Löschen</button>
                      </div>
                    </td>}
                  </tr>)}
                </tbody>
              </table>
            </div>}
        </section>}
        <p className="dt-muted">Eine deaktivierte Ehrung bleibt bestehenden Zuordnungen erhalten, kann aber nicht neu zugeordnet werden.</p>
        <section className="dt-card" aria-label="Jubiläumsstufen" style={{ marginTop: 24 }}>
          <div className="anniversary-stages__head">
            <h2>Jubiläumsstufen</h2>
            <span className="dt-badge dt-badge--neutral">Für den Jubilarenfilter</span>
          </div>
          <p className="dt-muted">Legt fest, welche Jubiläumsjahre der Jubilarenfilter der Mitgliederliste berücksichtigt. Geben Sie die Jahre jeweils durch Leerzeichen getrennt ein; die Basisarten lassen sich einzeln ein- und ausschalten.</p>
          {stagesError && <p className="dt-error" role="alert">{stagesError}</p>}
          {stagesNotice && <p className="dt-success" role="status">{stagesNotice}</p>}
          {!stages && !stagesError && <p role="status">Jubiläumsstufen werden geladen.</p>}
          {stages && <div className="anniversary-stages">
            <fieldset className="member-filter-group">
              <legend>Altersjubiläen (Geburtstag)</legend>
              <label className="dt-check">
                <input type="checkbox" checked={stages.ageEnabled} disabled={!canWrite || stagesSaving}
                  onChange={(event) => updateStages({ ageEnabled: event.target.checked })} />
                Altersjubiläen einbeziehen
              </label>
              <label className="dt-field">
                <span className="dt-field__label">Altersjahre</span>
                <input className="dt-input" type="text" inputMode="numeric" placeholder="z. B. 30 35 40"
                  value={ageStagesInput}
                  disabled={!canWrite || stagesSaving}
                  onChange={(event) => setAgeStagesInput(event.target.value)} />
              </label>
              <span className="dt-muted">Mehrere Jahre mit Leerzeichen trennen, z. B. 30 35 40.</span>
            </fieldset>
            <fieldset className="member-filter-group">
              <legend>Mitgliedschaftsjubiläen (Mitgliedsjahre)</legend>
              <label className="dt-check">
                <input type="checkbox" checked={stages.membershipYearsEnabled} disabled={!canWrite || stagesSaving}
                  onChange={(event) => updateStages({ membershipYearsEnabled: event.target.checked })} />
                Mitgliedschaftsjubiläen einbeziehen
              </label>
              <label className="dt-field">
                <span className="dt-field__label">Mitgliedsjahre</span>
                <input className="dt-input" type="text" inputMode="numeric" placeholder="z. B. 10 15 20"
                  value={membershipYearStagesInput}
                  disabled={!canWrite || stagesSaving}
                  onChange={(event) => setMembershipYearStagesInput(event.target.value)} />
              </label>
              <span className="dt-muted">Mehrere Jahre mit Leerzeichen trennen, z. B. 10 15 20.</span>
            </fieldset>
          </div>}
          {canWrite && stages && <div className="dt-form__actions" style={{ marginTop: 16 }}>
            <button className="dt-btn dt-btn--primary" type="button" disabled={stagesSaving} onClick={() => void saveStages()}>
              {stagesSaving ? 'Speichern läuft' : 'Jubiläumsstufen speichern'}
            </button>
          </div>}
        </section>
      </div>
    </main>
    {editing && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !working) setEditing(null) }}>
      <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="honor-title">
        <div className="dt-modal__head">
          <h2 id="honor-title">{editing === 'new' ? 'Ehrung anlegen' : 'Ehrung bearbeiten'}</h2>
          <button className="dt-modal__close" type="button" aria-label="Schließen" disabled={working} onClick={() => setEditing(null)}>×</button>
        </div>
        <form onSubmit={(event) => void saveHonor(event)}>
          <div className="dt-modal__body">
            <div className="dt-form">
              <label className="dt-field">
                <span className="dt-field__label">Bezeichnung</span>
                <input className="dt-input" required maxLength={200} value={name} onChange={(event) => setName(event.target.value)} />
              </label>
              <label className="dt-field">
                <span className="dt-field__label">Beschreibung</span>
                <textarea className="dt-input" rows={3} value={description} onChange={(event) => setDescription(event.target.value)} />
              </label>
              <label className="dt-field">
                <span className="dt-field__label">Beitragsbefreiung</span>
                <select className="dt-select" value={scope} onChange={(event) => setScope(event.target.value as FeeExemptionScope)}>
                  {Object.entries(scopeLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
                </select>
              </label>
              <label className="dt-check"><input type="checkbox" checked={isActive} onChange={(event) => setIsActive(event.target.checked)} />Aktiv</label>
              {modalError && <p className="dt-error" role="alert">{modalError}</p>}
            </div>
          </div>
          <div className="dt-modal__foot">
            <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setEditing(null)}>Abbrechen</button>
            <button className="dt-btn dt-btn--primary" type="submit" disabled={working}>{working ? 'Speichern läuft' : 'Ehrung speichern'}</button>
          </div>
        </form>
      </section>
    </div>}
    {deleting && <div className="dt-backdrop" onClick={() => { if (!working) setDeleting(null) }}>
      <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-honor-title" onClick={(event) => event.stopPropagation()}>
        <header className="dt-modal__head">
          <h2 id="delete-honor-title">Ehrung löschen</h2>
          <button className="dt-modal__close" type="button" aria-label="Schließen" disabled={working} onClick={() => setDeleting(null)}>Schließen</button>
        </header>
        <div className="dt-modal__body">
          <p>Möchten Sie „{deleting.name}“ endgültig löschen? Zugeordnete Ehrungen und Ehrungen mit Bezug in Beitragsforderungen können nicht gelöscht werden.</p>
          {modalError && <p className="dt-error" role="alert">{modalError}</p>}
        </div>
        <footer className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setDeleting(null)}>Abbrechen</button>
          <button className="dt-btn dt-btn--danger" type="button" disabled={working} onClick={() => void confirmDelete()}>Ehrung löschen</button>
        </footer>
      </section>
    </div>}
  </div>
}

export default HonorsPage
