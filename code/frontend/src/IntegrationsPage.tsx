import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'
import type { IntegrationSection } from './IntegrationsNavigation'
import EmailLogsPanel from './EmailLogsPanel'

type AdmissionField = { key: string; label: string; required: boolean; type: string }
type AdmissionForm = {
  admissionFormId: string; name: string; fields: AdmissionField[]; freeText: string | null
  targetGroupId: string | null; targetGroupName: string | null; isPublished: boolean; confirmationTemplateId: string | null
}
type FormDraft = {
  admissionFormId?: string; name: string; freeText: string
  selected: Record<string, { label: string; required: boolean }>
  targetGroupId: string; isPublished: boolean
}
type GroupOption = { groupId: string; name: string; isMainGroup?: boolean }

type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  permissions: string[]
  busy: boolean
  initialSection: IntegrationSection
  onLogout: () => void
  onNavigateMembers: () => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateTasks?: () => void
  onNavigateFiles?: () => void
  onNavigateIntegrations: (section: IntegrationSection) => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onOpenAdmissions: () => void
}

const fieldCatalog: { key: string; label: string; type: string }[] = [
  { key: 'firstName', label: 'Vorname', type: 'text' },
  { key: 'lastName', label: 'Nachname', type: 'text' },
  { key: 'companyName', label: 'Firma', type: 'text' },
  { key: 'birthDate', label: 'Geburtsdatum', type: 'date' },
  { key: 'primaryEmail', label: 'E-Mail-Adresse', type: 'email' },
  { key: 'phone', label: 'Telefon', type: 'text' },
  { key: 'mobile', label: 'Mobil', type: 'text' },
  { key: 'street', label: 'Straße', type: 'text' },
  { key: 'city', label: 'Ort', type: 'text' },
  { key: 'postalCode', label: 'Postleitzahl', type: 'text' },
  { key: 'freeText', label: 'Freitext', type: 'textarea' },
  { key: 'iban', label: 'IBAN', type: 'iban' },
  { key: 'accountHolder', label: 'Kontoinhaber', type: 'text' },
  { key: 'bic', label: 'BIC', type: 'bic' },
  { key: 'sepaMandateConsent', label: 'Zustimmung als SEPA-Mandat', type: 'checkbox' },
]

const sectionTitles: Record<IntegrationSection, string> = {
  admissionForm: 'Aufnahmeformular',
  emailLogs: 'Email Logs',
}

/** Führt eine JSON-Anfrage aus und liefert strukturierte Fehlermeldungen. */
async function api<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    try {
      const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
      message = Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? message
    } catch { /* Standardmeldung verwenden */ }
    throw new Error(message)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Erzeugt den direkten Formularlink auf der normalen Adresse des Dienstes. */
function publicFormUrl(formId: string) {
  return `${window.location.origin}/?aufnahme=${encodeURIComponent(formId)}`
}

/** Zeigt Aufnahmeformulare und Email Logs der Online-Aufnahme. */
export default function IntegrationsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, permissions, busy, initialSection, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateTasks, onNavigateFiles, onNavigateIntegrations, onNavigateGroups, onNavigateAdministration,
  onNavigateContributions, onNavigateContributionRuns, onOpenAdmissions,
}: Props) {
  const canRead = permissions.includes('administration.read') || permissions.includes('administration.write')
  const canWrite = permissions.includes('administration.write')
  const [section, setSection] = useState<IntegrationSection>(initialSection)
  const [forms, setForms] = useState<AdmissionForm[]>([])
  const [groups, setGroups] = useState<GroupOption[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [saving, setSaving] = useState(false)
  const [formDraft, setFormDraft] = useState<FormDraft | null>(null)

  useEffect(() => { setSection(initialSection) }, [initialSection])

  useEffect(() => {
    if (!canRead) return
    let active = true
    setLoading(true)
    Promise.all([
      api<AdmissionForm[]>('/api/admission-forms').catch(() => []),
      api<GroupOption[]>('/api/groups').catch(() => []),
    ]).then(([nextForms, nextGroups]) => {
      if (!active) return
      setForms(nextForms); setGroups(nextGroups)
    }).finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [canRead])

  /** Lädt die Aufnahmeformulare nach einer Änderung neu. */
  async function refresh() {
    const nextForms = await api<AdmissionForm[]>('/api/admission-forms').catch(() => [])
    setForms(nextForms)
  }

  /** Öffnet ein neues oder bestehendes Aufnahmeformular zur Bearbeitung. */
  function editForm(form?: AdmissionForm) {
    setError(''); setNotice('')
    const selected: FormDraft['selected'] = {}
    for (const field of form?.fields ?? []) {
      selected[field.key] = { label: field.label, required: field.required }
    }
    setFormDraft(form
      ? {
          admissionFormId: form.admissionFormId, name: form.name, freeText: form.freeText ?? '',
          selected, targetGroupId: form.targetGroupId ?? '', isPublished: form.isPublished,
        }
      : {
          name: '', freeText: '',
          selected: {
            primaryEmail: { label: 'E-Mail-Adresse', required: true },
            firstName: { label: 'Vorname', required: true },
            lastName: { label: 'Nachname', required: true },
            freeText: { label: 'Freitext', required: false },
            iban: { label: 'IBAN', required: false },
            accountHolder: { label: 'Kontoinhaber', required: false },
            bic: { label: 'BIC', required: false },
            sepaMandateConsent: { label: 'Zustimmung als SEPA-Mandat', required: false },
          },
          targetGroupId: '', isPublished: false,
        })
  }

  /** Speichert ein Aufnahmeformular nach serverseitiger Prüfung von Identitätsfeldern und Veröffentlichung. */
  async function saveForm(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!formDraft) return
    setSaving(true); setError(''); setNotice('')
    try {
      const fields = fieldCatalog.filter((field) => formDraft.selected[field.key]).map((field) => ({
        key: field.key, label: formDraft.selected[field.key].label || field.label,
        required: formDraft.selected[field.key].required, type: field.type,
      }))
      const payload = {
        name: formDraft.name, freeText: formDraft.freeText, fields,
        targetGroupId: formDraft.targetGroupId || null,
        isPublished: formDraft.isPublished, confirmationTemplateId: null,
      }
      await api(formDraft.admissionFormId ? `/api/admission-forms/${formDraft.admissionFormId}` : '/api/admission-forms', {
        method: formDraft.admissionFormId ? 'PATCH' : 'POST',
        headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload),
      })
      setFormDraft(null); setNotice('Das Aufnahmeformular wurde gespeichert.'); await refresh()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Das Aufnahmeformular konnte nicht gespeichert werden.')
    } finally { setSaving(false) }
  }

  /** Veröffentlicht ein Formular oder zieht die Veröffentlichung direkt aus der Liste zurück. */
  async function togglePublished(form: AdmissionForm) {
    setSaving(true); setError(''); setNotice('')
    try {
      await api(`/api/admission-forms/${form.admissionFormId}`, {
        method: 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ isPublished: !form.isPublished }),
      })
      setNotice(form.isPublished
        ? 'Die Veröffentlichung wurde zurückgezogen.'
        : 'Das Aufnahmeformular wurde veröffentlicht.')
      await refresh()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Veröffentlichungsstatus konnte nicht geändert werden.')
    } finally { setSaving(false) }
  }

  return <div className="dt-app">
    <AppSidebar
      email={email} organizationName={organizationName} organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError} permissions={permissions} busy={busy} onLogout={onLogout}
      integrationsActive={section} onNavigateIntegrations={onNavigateIntegrations}
      onNavigateMembers={onNavigateMembers} onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication} onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings} onNavigateTasks={onNavigateTasks} onNavigateFiles={onNavigateFiles}
      onNavigateGroups={onNavigateGroups} onNavigateAdministration={onNavigateAdministration}
      onNavigateContributions={onNavigateContributions} onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Online-Aufnahme</p>
          <h1>{sectionTitles[section]}<span className="dt-dot">.</span></h1></div>
      </header>
      <div className="dt-content">
        {!canRead && <section className="dt-card"><p role="alert">Keine Berechtigung für die Online-Aufnahme.</p></section>}
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {error && <p className="dt-error" role="alert">{error}</p>}

        {canRead && section === 'admissionForm' && <>
          <div className="member-result-count">
            <span>{forms.length} Aufnahmeformulare</span>
            {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editForm()}>Aufnahmeformular anlegen</button>}
          </div>
          {formDraft && <section className="dt-card" aria-label="Aufnahmeformular bearbeiten">
            <h2>{formDraft.admissionFormId ? 'Aufnahmeformular bearbeiten' : 'Aufnahmeformular anlegen'}<span className="dt-dot">.</span></h2>
            <form className="dt-form" onSubmit={(event) => void saveForm(event)}>
              <label className="dt-field"><span className="dt-field__label">Name</span>
                <input className="dt-input" required maxLength={200} value={formDraft.name} onChange={(event) => setFormDraft({ ...formDraft, name: event.target.value })} /></label>
              <label className="dt-field"><span className="dt-field__label">Freitext (im Formular schreibgeschützt)</span>
                <textarea className="dt-input" rows={3} maxLength={4000} value={formDraft.freeText}
                  onChange={(event) => setFormDraft({ ...formDraft, freeText: event.target.value })} /></label>
              <p className="dt-muted">Die Abteilungsauswahl wird im veröffentlichten Formular als Mehrfachauswahl angeboten; aktivierbar ist dies je Gruppe unter Administration → Gruppen.</p>
              <label className="dt-field"><span className="dt-field__label">Zielgruppe</span>
                <select className="dt-select" value={formDraft.targetGroupId} onChange={(event) => setFormDraft({ ...formDraft, targetGroupId: event.target.value })}>
                  <option value="">Keine Zielgruppe</option>
                  {groups.filter((group) => !group.isMainGroup).map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}
                </select></label>
              <fieldset className="member-export-fields">
                <legend>Felder und Pflichtangaben</legend>
                {fieldCatalog.map((field) => <div key={field.key} className="member-table-actions">
                  <label className="dt-check"><input type="checkbox" checked={Boolean(formDraft.selected[field.key])} onChange={(event) => {
                    const next = { ...formDraft.selected }
                    if (event.target.checked) next[field.key] = { label: field.label, required: false }
                    else delete next[field.key]
                    setFormDraft({ ...formDraft, selected: next })
                  }} />{field.label}</label>
                  {formDraft.selected[field.key] && <label className="dt-check"><input type="checkbox"
                    checked={formDraft.selected[field.key].required}
                    onChange={(event) => setFormDraft({
                      ...formDraft,
                      selected: { ...formDraft.selected, [field.key]: { ...formDraft.selected[field.key], required: event.target.checked } },
                    })} />Pflichtfeld</label>}
                </div>)}
              </fieldset>
              <label className="dt-check"><input type="checkbox" checked={formDraft.isPublished} onChange={(event) => setFormDraft({ ...formDraft, isPublished: event.target.checked })} />Formular veröffentlichen</label>
              <div className="profile-actions">
                <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Formular speichern</button>
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setFormDraft(null)}>Abbrechen</button>
              </div>
            </form>
          </section>}
          <section className="dt-tablecard" aria-label="Aufnahmeformulare">
            {loading ? <p role="status">Aufnahmeformulare werden geladen.</p> : <div className="dt-table-scroll"><table className="dt-table">
              <thead><tr><th>Name</th><th>Felder</th><th>Zielgruppe</th><th>Status</th><th>Aktionen</th></tr></thead>
              <tbody>
                {forms.length === 0 && <tr><td colSpan={5}>Noch keine Aufnahmeformulare angelegt.</td></tr>}
                {forms.map((form) => <tr key={form.admissionFormId}>
                  <td>{form.name}</td>
                  <td>{form.fields.filter((field) => field.required).map((field) => field.label).join(', ') || '–'}</td>
                  <td>{form.targetGroupName ?? '–'}</td>
                  <td><span className={`dt-badge ${form.isPublished ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{form.isPublished ? 'Veröffentlicht' : 'Entwurf'}</span></td>
                  <td className="member-table-actions">
                    {form.isPublished ? <a className="dt-btn dt-btn--secondary" href={publicFormUrl(form.admissionFormId)} target="_blank" rel="noreferrer">Formular testen</a>
                      : <span className="dt-muted">Link nach Veröffentlichung verfügbar</span>}
                    {canWrite && <button className="dt-btn dt-btn--primary" type="button" disabled={saving} onClick={() => void togglePublished(form)}>
                      {form.isPublished ? 'Veröffentlichung zurückziehen' : 'Veröffentlichen'}
                    </button>}
                    {canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => editForm(form)}>Bearbeiten</button>}
                  </td>
                </tr>)}
              </tbody>
            </table></div>}
          </section>
          {forms.some((form) => form.isPublished) && <section className="dt-card" aria-label="Link und Einbettung">
            <h2>Link und Einbettung<span className="dt-dot">.</span></h2>
            <p>Der Link wird pro veröffentlichtem Formular auf der normalen Adresse des Dienstes ausgegeben und kann zum Testen sowie direkt oder als iframe-Einbettung verwendet werden. Es werden keine API-Zugänge oder Drittanbieter-Integration benötigt.</p>
            {forms.filter((form) => form.isPublished).map((form) => {
              const link = publicFormUrl(form.admissionFormId)
              const embed = `<iframe src="${link}" title="${form.name}" style="width:100%;min-height:720px;border:0"></iframe>`
              return <div key={form.admissionFormId} className="member-portal-item">
                <h3>{form.name}</h3>
                <label className="dt-field"><span className="dt-field__label">Direktlink zum Testen und Einbetten</span>
                  <input className="dt-input" readOnly aria-label={`Direktlink für ${form.name}`} value={link}
                    onFocus={(event) => event.currentTarget.select()} /></label>
                <label className="dt-field"><span className="dt-field__label">iframe-Einbettungscode</span>
                  <textarea className="dt-input" readOnly rows={3} aria-label={`iframe-Code für ${form.name}`} value={embed}
                    onFocus={(event) => event.currentTarget.select()} /></label>
                <div className="profile-actions">
                  <a className="dt-btn dt-btn--secondary" href={link} target="_blank" rel="noreferrer">Formular testen</a>
                </div>
              </div>
            })}
          </section>}
        </>}

        {canRead && section === 'emailLogs' && <EmailLogsPanel module="integrations" canRead={canRead}
          onOpenRelated={(type) => { if (type === 'AdmissionRequest') onOpenAdmissions() }} />}
      </div>
    </main>
  </div>
}
