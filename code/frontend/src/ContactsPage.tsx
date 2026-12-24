import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type Contact = {
  contactId: string
  contactType: 'Person' | 'Company'
  firstName: string | null
  lastName: string | null
  companyName: string | null
  email: string | null
  phone: string | null
  address: string | null
  notes: string | null
  memberId: string | null
  emailConsentStatus: string
}

type Draft = Omit<Contact, 'contactId'>
type ContactList = { items: Contact[]; totalCount: number }
type Member = { memberId: string; firstName: string | null; lastName: string | null; companyName: string | null }
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canWrite: boolean
  canReadMembers: boolean
  canReadAdministration: boolean
  permissions: string[]
  busy: boolean
  onLogout: () => void
  onNavigateMembers: () => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onOpenMember: (id: string) => void
}

/** Stellt Fehlermeldungen des Backends mit einem verständlichen Ersatztext bereit. */
async function errorMessage(response: Response): Promise<string> {
  const fallback = `Die Anfrage ist fehlgeschlagen (${response.status}).`
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length) return String(errors[0])
    }
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') return body.title
  } catch {
    return fallback
  }
  return fallback
}

/** Erstellt einen leeren Kontaktentwurf. */
function emptyDraft(): Draft {
  return { contactType: 'Person', firstName: '', lastName: '', companyName: '', email: '', phone: '', address: '', notes: '', memberId: null, emailConsentStatus: 'Unknown' }
}

/** Liefert die deutsche Bezeichnung eines E-Mail-Einwilligungsstatus. */
function consentLabel(value: string) {
  return value === 'Granted' ? 'Zugestimmt' : value === 'Revoked' ? 'Widerrufen' : 'Unbekannt'
}

/** Zeigt das berechtigungsgeschützte Adressbuch mit Pflege und gefiltertem Export. */
function ContactsPage({ email, organizationName, organizationLogoUrl, organizationLogoError, canWrite, canReadMembers, permissions, busy, onLogout, onNavigateMembers, onNavigateEvents, onNavigateMeetings, onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration, onNavigateCommunication, onOpenMember }: Props) {
  const [name, setName] = useState('')
  const [contactType, setContactType] = useState('')
  const [emailFilter, setEmailFilter] = useState('')
  const [filters, setFilters] = useState({ name: '', contactType: '', email: '' })
  const [page, setPage] = useState(1)
  const [contacts, setContacts] = useState<Contact[]>([])
  const [total, setTotal] = useState(0)
  const [refresh, setRefresh] = useState(0)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [draft, setDraft] = useState<Draft | null>(null)
  const [editingId, setEditingId] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [memberSearch, setMemberSearch] = useState('')
  const [memberResults, setMemberResults] = useState<Member[]>([])
  const [selectedMemberLabel, setSelectedMemberLabel] = useState('')
  const [searching, setSearching] = useState(false)

  /** Erstellt die gemeinsamen Filterparameter für Liste und Export. */
  function filterQuery() {
    const query = new URLSearchParams()
    if (filters.name.trim()) query.set('name', filters.name.trim())
    if (filters.contactType) query.set('contactType', filters.contactType)
    if (filters.email.trim()) query.set('email', filters.email.trim())
    return query
  }

  useEffect(() => {
    const abort = new AbortController()
    const query = new URLSearchParams({ page: String(page), pageSize: '25' })
    if (filters.name.trim()) query.set('name', filters.name.trim())
    if (filters.contactType) query.set('contactType', filters.contactType)
    if (filters.email.trim()) query.set('email', filters.email.trim())
    fetch(`/api/contacts?${query}`, { signal: abort.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error(await errorMessage(response))
        return await response.json() as ContactList
      })
      .then((result) => { setContacts(result.items); setTotal(result.totalCount); setError('') })
      .catch((cause: unknown) => { if (!abort.signal.aborted) setError(cause instanceof Error ? cause.message : 'Kontakte konnten nicht geladen werden.') })
      .finally(() => { if (!abort.signal.aborted) setLoading(false) })
    return () => abort.abort()
  }, [filters, page, refresh])

  useEffect(() => {
    if (!draft) return
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !saving) setDraft(null)
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [draft, saving])

  /** Übernimmt die Eingaben als aktive Suchfilter. */
  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setLoading(true)
    setPage(1)
    setFilters({ name, contactType, email: emailFilter })
  }

  /** Öffnet einen neuen oder vorhandenen Kontakt zur Bearbeitung. */
  function editContact(contact?: Contact) {
    setError('')
    setNotice('')
    setEditingId(contact?.contactId ?? null)
    setDraft(contact ? { ...contact } : emptyDraft())
    setMemberSearch('')
    setMemberResults([])
    setSelectedMemberLabel(contact?.memberId ? 'Bisherige Verknüpfung' : '')
  }

  /** Sucht Mitglieder, die für eine Kontaktverknüpfung ausgewählt werden können. */
  async function findMembers() {
    setSearching(true)
    setError('')
    try {
      const query = new URLSearchParams({ search: memberSearch, pageSize: '100' })
      const response = await fetch(`/api/members?${query}`)
      if (!response.ok) throw new Error(await errorMessage(response))
      const result = await response.json() as { items: Member[]; totalCount: number }
      setMemberResults(result.items)
      if (result.totalCount > result.items.length) setNotice('Bitte verfeinern Sie die Mitgliedersuche, um alle Treffer zu sehen.')
      else if (!result.items.length) setNotice('Keine Mitglieder gefunden.')
      else setNotice('')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Mitglieder konnten nicht gesucht werden.')
    } finally {
      setSearching(false)
    }
  }

  /** Speichert den bearbeiteten Kontakt nach serverseitiger Validierung. */
  async function saveContact(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!draft) return
    setSaving(true)
    setError('')
    try {
      const response = await fetch(editingId ? `/api/contacts/${encodeURIComponent(editingId)}` : '/api/contacts', {
        method: editingId ? 'PUT' : 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(draft),
      })
      if (!response.ok) throw new Error(await errorMessage(response))
      setDraft(null)
      setNotice('Der Kontakt wurde gespeichert.')
      setLoading(true)
      setRefresh((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Kontakt konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Lädt die gefilterten Kontakte als CSV herunter. */
  async function exportContacts() {
    setError('')
    try {
      const response = await fetch(`/api/contacts/export?${filterQuery()}`)
      if (!response.ok) throw new Error(await errorMessage(response))
      const url = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = url
      link.download = 'kontakte.csv'
      link.click()
      URL.revokeObjectURL(url)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Export konnte nicht erstellt werden.')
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
      communicationActive="contacts"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={() => undefined}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar"><div><p className="dt-kicker">Kommunikation</p><h1>Adressen<span className="dt-dot">.</span></h1></div>{canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editContact()}>Kontakt anlegen</button>}</header>
      <div className="dt-content">
        {!draft && error && <p className="dt-error" role="alert">{error}</p>}
        {!draft && notice && <p className="dt-success" role="status">{notice}</p>}
        <section className="dt-card" aria-label="Kontakte filtern">
          <form className="dt-form" onSubmit={applyFilters}>
            <label className="dt-field"><span className="dt-field__label">Name</span><input className="dt-input" value={name} onChange={(event) => setName(event.target.value)} /></label>
            <label className="dt-field"><span className="dt-field__label">Kontaktart</span><select className="dt-select" value={contactType} onChange={(event) => setContactType(event.target.value)}><option value="">Alle</option><option value="Person">Person</option><option value="Company">Firma</option></select></label>
            <label className="dt-field"><span className="dt-field__label">E-Mail</span><input className="dt-input" value={emailFilter} onChange={(event) => setEmailFilter(event.target.value)} /></label>
            <div><button className="dt-btn dt-btn--secondary" type="submit">Filtern</button>{' '}<button className="dt-btn dt-btn--secondary" type="button" onClick={() => void exportContacts()}>Kontakte exportieren</button></div>
          </form>
        </section>
        <section className="dt-tablecard" aria-label="Kontaktliste">
          <div className="dt-tablecard__head"><span>{total} Kontakte</span></div>
          {loading ? <p role="status">Kontakte werden geladen.</p> : <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Name</th><th>Kontaktart</th><th>E-Mail</th><th>Telefon</th><th>Einwilligung</th><th>Mitglied</th><th>Aktionen</th></tr></thead><tbody>
            {contacts.map((contact) => <tr key={contact.contactId}><td>{contact.contactType === 'Company' ? contact.companyName : [contact.firstName, contact.lastName].filter(Boolean).join(' ')}</td><td>{contact.contactType === 'Company' ? 'Firma' : 'Person'}</td><td>{contact.email}</td><td>{contact.phone}</td><td>{consentLabel(contact.emailConsentStatus)}</td><td>{contact.memberId ? canReadMembers ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenMember(contact.memberId!)}>Mitglied öffnen</button> : 'Verknüpft' : '–'}</td><td>{canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => editContact(contact)}>Bearbeiten</button>}</td></tr>)}
          </tbody></table></div>}
          <div className="dt-tablecard__head"><button className="dt-btn dt-btn--secondary" type="button" disabled={page <= 1 || loading} onClick={() => { setLoading(true); setPage((value) => value - 1) }}>Zurück</button><span>Seite {page} von {Math.max(1, Math.ceil(total / 25))}</span><button className="dt-btn dt-btn--secondary" type="button" disabled={page * 25 >= total || loading} onClick={() => { setLoading(true); setPage((value) => value + 1) }}>Weiter</button></div>
        </section>
      </div>
    </main>
    {draft && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !saving) setDraft(null) }}><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="contact-title">
      <div className="dt-modal__head"><h2 id="contact-title">{editingId ? 'Kontakt bearbeiten' : 'Kontakt anlegen'}</h2><button className="dt-modal__close" type="button" aria-label="Schließen" disabled={saving} onClick={() => setDraft(null)}>×</button></div>
      <form onSubmit={saveContact}><div className="dt-modal__body"><div className="dt-form">
        <label className="dt-field"><span className="dt-field__label">Kontaktart</span><select className="dt-select" value={draft.contactType} onChange={(event) => setDraft({ ...draft, contactType: event.target.value as Draft['contactType'] })}><option value="Person">Person</option><option value="Company">Firma</option></select></label>
        {draft.contactType === 'Company' ? <label className="dt-field"><span className="dt-field__label">Firmenname</span><input className="dt-input" required maxLength={200} value={draft.companyName ?? ''} onChange={(event) => setDraft({ ...draft, companyName: event.target.value })} /></label> : <>
          <label className="dt-field"><span className="dt-field__label">Vorname</span><input className="dt-input" maxLength={100} value={draft.firstName ?? ''} onChange={(event) => setDraft({ ...draft, firstName: event.target.value })} /></label>
          <label className="dt-field"><span className="dt-field__label">Nachname</span><input className="dt-input" maxLength={100} value={draft.lastName ?? ''} onChange={(event) => setDraft({ ...draft, lastName: event.target.value })} /></label></>}
        <label className="dt-field"><span className="dt-field__label">E-Mail</span><input className="dt-input" type="email" maxLength={320} value={draft.email ?? ''} onChange={(event) => setDraft({ ...draft, email: event.target.value })} /></label>
        <label className="dt-field"><span className="dt-field__label">Telefon</span><input className="dt-input" maxLength={100} value={draft.phone ?? ''} onChange={(event) => setDraft({ ...draft, phone: event.target.value })} /></label>
        <label className="dt-field"><span className="dt-field__label">Adresse</span><input className="dt-input" maxLength={1000} value={draft.address ?? ''} onChange={(event) => setDraft({ ...draft, address: event.target.value })} /></label>
        <label className="dt-field"><span className="dt-field__label">Notizen</span><textarea className="dt-input" maxLength={5000} value={draft.notes ?? ''} onChange={(event) => setDraft({ ...draft, notes: event.target.value })} /></label>
        <label className="dt-field"><span className="dt-field__label">Einwilligung zum Versand</span><select className="dt-select" value={draft.emailConsentStatus} onChange={(event) => setDraft({ ...draft, emailConsentStatus: event.target.value })}><option value="Unknown">Unbekannt</option><option value="Granted">Zugestimmt</option><option value="Revoked">Widerrufen</option></select></label>
        {canReadMembers && <><label className="dt-field"><span className="dt-field__label">Mitglied suchen</span><input className="dt-input" value={memberSearch} onChange={(event) => setMemberSearch(event.target.value)} /></label><button className="dt-btn dt-btn--secondary" type="button" disabled={searching} onClick={() => void findMembers()}>Mitglieder suchen</button>
          <label className="dt-field"><span className="dt-field__label">Mitgliedsverknüpfung</span><select className="dt-select" value={draft.memberId ?? ''} onChange={(event) => { const member = memberResults.find((item) => item.memberId === event.target.value); setSelectedMemberLabel(member ? [member.firstName, member.lastName, member.companyName].filter(Boolean).join(' ') : ''); setDraft({ ...draft, memberId: event.target.value || null }) }}><option value="">Keine Verknüpfung</option>{draft.memberId && !memberResults.some((item) => item.memberId === draft.memberId) && <option value={draft.memberId}>{selectedMemberLabel}</option>}{memberResults.map((member) => <option key={member.memberId} value={member.memberId}>{[member.firstName, member.lastName, member.companyName].filter(Boolean).join(' ')}</option>)}</select></label></>}
        {error && <p className="dt-error" role="alert">{error}</p>}
        {notice && <p role="status">{notice}</p>}
      </div></div><div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setDraft(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Kontakt speichern</button></div></form>
    </section></div>}
  </div>
}

export default ContactsPage
