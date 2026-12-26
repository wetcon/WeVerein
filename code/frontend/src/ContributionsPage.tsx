import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type Rule = 'FullYear' | 'MonthlyProrated' | 'NextYear'
type ContributionScope = 'Main' | 'Group'
type AgeTier = { ageFrom: number; ageTo: number | null; annualAmount: number }
type AgeTierDraft = { ageFrom: string; ageTo: string; annualAmount: string }
type Group = { contributionGroupId: string; name: string; annualAmount: number | null; currency: string; entryRule: Rule; isActive: boolean; scope: ContributionScope; isMandatory: boolean; isFamilyContribution?: boolean; maxAdults?: number | null; maxPersonsUpTo18?: number | null; ageTiers: AgeTier[]; groupId?: string | null; groupName?: string | null }
type Assignment = {
  assignmentId: string
  contributionGroupId: string
  groupName: string
  validFrom: string
  validUntil: string | null
  firstYearAmount: number | null
  currency: string
  departmentGroupId: string | null
  departmentGroupName: string | null
}
type DepartmentGroup = { groupId: string; name: string; isMainGroup: boolean; isActive: boolean }
type Member = { memberId: string; firstName: string | null; lastName: string | null; companyName: string | null }
type Payer = { payerMemberId: string | null; externalPayerId: string | null }
type ExternalPayer = { externalPayerId: string; name: string }
type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canWrite: boolean
  canReadContacts: boolean
  canReadAdministration: boolean
  permissions: string[]
  busy: boolean
  onLogout: () => void
  onNavigateMembers: () => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
}

const ruleLabels: Record<Rule, string> = {
  FullYear: 'Voller Jahresbeitrag',
  MonthlyProrated: 'Monatsanteilig einschließlich Eintrittsmonat',
  NextYear: 'Erster Beitrag im Folgejahr',
}

/** Liest eine verständliche Fehlermeldung aus einer API-Antwort. */
async function errorMessage(response: Response) {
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

/** Führt eine API-Anfrage aus und meldet HTTP-Fehler sichtbar. */
async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) throw new Error(await errorMessage(response))
  return await response.json() as T
}

/** Formatiert einen Geldbetrag im deutschen Anzeigeformat. */
function money(amount: number | null, currency: string) {
  return amount === null ? 'Offen' : new Intl.NumberFormat('de-DE', { style: 'currency', currency }).format(amount)
}

/** Formatiert ein Kalenderdatum ohne Zeitzonenverschiebung. */
function dateLabel(date: string | null) {
  return date ? new Intl.DateTimeFormat('de-DE').format(new Date(`${date}T00:00:00`)) : 'offen'
}

/** Gibt den lesbaren Namen eines Mitglieds zurück. */
function memberLabel(member: Member) {
  return member.companyName || [member.firstName, member.lastName].filter(Boolean).join(' ')
}

/** Verwaltet Beitragsgruppen und direkte Zahlendenzuordnungen. */
function ContributionsPage({ email, organizationName, organizationLogoUrl, organizationLogoError, canWrite, permissions, busy, onLogout, onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration }: Props) {
  const [groups, setGroups] = useState<Group[]>([])
  const [departmentGroups, setDepartmentGroups] = useState<DepartmentGroup[]>([])
  const [externalPayers, setExternalPayers] = useState<ExternalPayer[]>([])
  const [members, setMembers] = useState<Member[]>([])
  const [search, setSearch] = useState('')
  const [selectedMemberId, setSelectedMemberId] = useState('')
  const [assignments, setAssignments] = useState<Assignment[]>([])
  const [payer, setPayer] = useState<Payer>({ payerMemberId: null, externalPayerId: null })
  const [payerKind, setPayerKind] = useState<'self' | 'member' | 'external'>('self')
  const [selectedPayer, setSelectedPayer] = useState('')
  const [groupToAssign, setGroupToAssign] = useState('')
  const [assignmentDepartmentGroupId, setAssignmentDepartmentGroupId] = useState('')
  const [changeFrom, setChangeFrom] = useState('')
  const [changeTo, setChangeTo] = useState('')
  const [changeDepartmentGroupId, setChangeDepartmentGroupId] = useState('')
  const [externalName, setExternalName] = useState('')
  const [externalEmail, setExternalEmail] = useState('')
  const [editing, setEditing] = useState<Group | 'new' | null>(null)
  const [deleting, setDeleting] = useState<Group | null>(null)
  const [groupName, setGroupName] = useState('')
  const [amount, setAmount] = useState('')
  const [rule, setRule] = useState<Rule>('FullYear')
  const [scope, setScope] = useState<ContributionScope>('Main')
  const [ageTiers, setAgeTiers] = useState<AgeTierDraft[]>([])
  const [isActive, setIsActive] = useState(true)
  const [isMandatory, setIsMandatory] = useState(false)
  const [isFamilyContribution, setIsFamilyContribution] = useState(false)
  const [maxAdults, setMaxAdults] = useState('')
  const [maxPersonsUpTo18, setMaxPersonsUpTo18] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [working, setWorking] = useState(false)
  const [version, setVersion] = useState(0)
  const [memberVersion, setMemberVersion] = useState(0)
  const [memberLoadedFor, setMemberLoadedFor] = useState('')
  const [memberLoadFailed, setMemberLoadFailed] = useState(false)

  useEffect(() => {
    const abort = new AbortController()
    Promise.all([
      requestJson<Group[]>('/api/contributions/groups', { signal: abort.signal }),
      requestJson<ExternalPayer[]>('/api/contributions/external-payers', { signal: abort.signal }),
      requestJson<DepartmentGroup[]>('/api/member-groups', { signal: abort.signal }),
    ]).then(([nextGroups, payers, departmentGroupList]) => {
      const nextDepartmentGroups = departmentGroupList.filter((group) => group.isActive)
      setGroups(nextGroups)
      setExternalPayers(payers)
      setDepartmentGroups(nextDepartmentGroups)
    })
      .catch((cause: unknown) => { if (!abort.signal.aborted) setError(cause instanceof Error ? cause.message : 'Beitragsdaten konnten nicht geladen werden.') })
    return () => abort.abort()
  }, [version])

  useEffect(() => {
    if (!selectedMemberId) return
    const abort = new AbortController()
    Promise.all([
      requestJson<Assignment[]>(`/api/contributions/members/${encodeURIComponent(selectedMemberId)}/assignments`, { signal: abort.signal }),
      requestJson<Payer>(`/api/contributions/members/${encodeURIComponent(selectedMemberId)}/payer`, { signal: abort.signal }),
    ]).then(([nextAssignments, nextPayer]) => {
      setAssignments(nextAssignments)
      setPayer(nextPayer)
      setPayerKind(nextPayer.payerMemberId ? 'member' : nextPayer.externalPayerId ? 'external' : 'self')
      setSelectedPayer(nextPayer.payerMemberId || nextPayer.externalPayerId || '')
      setMemberLoadedFor(selectedMemberId)
      setMemberLoadFailed(false)
    }).catch((cause: unknown) => { if (!abort.signal.aborted) { setMemberLoadFailed(true); setError(cause instanceof Error ? cause.message : 'Mitgliedsdaten konnten nicht geladen werden.') } })
    return () => abort.abort()
  }, [selectedMemberId, memberVersion])

  useEffect(() => {
    if (!editing && !deleting) return
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !working) {
        setEditing(null)
        setDeleting(null)
      }
    }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [editing, deleting, working])

  /** Sucht Mitglieder anhand der sichtbaren Mitgliederlistenfelder. */
  async function searchMembers(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    setNotice('')
    try {
      const query = new URLSearchParams({ search, pageSize: '100' })
      const result = await requestJson<{ items: Member[]; totalCount: number }>(`/api/members?${query}`)
      setMembers((previous) => {
        const selected = previous.find((item) => item.memberId === selectedMemberId)
        return selected && !result.items.some((item) => item.memberId === selected.memberId)
          ? [selected, ...result.items] : result.items
      })
      if (result.totalCount > result.items.length) setNotice('Bitte verfeinern Sie die Suche, um alle Treffer zu sehen.')
      else if (!result.items.length) setNotice('Keine Mitglieder gefunden.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Mitgliedersuche ist fehlgeschlagen.')
    }
  }

  /** Öffnet den Dialog für eine neue oder vorhandene Beitragsgruppe. */
  function editGroup(group?: Group) {
    setError('')
    setNotice('')
    setGroupName(group?.name ?? '')
    setAmount(group?.annualAmount != null ? String(group.annualAmount).replace('.', ',') : '')
    setRule(group?.entryRule ?? 'FullYear')
    setScope(group?.scope ?? 'Main')
    setAgeTiers((group?.ageTiers ?? []).map((tier) => ({
      ageFrom: String(tier.ageFrom),
      ageTo: tier.ageTo === null ? '' : String(tier.ageTo),
      annualAmount: String(tier.annualAmount).replace('.', ','),
    })))
    setIsActive(group?.isActive ?? true)
    setIsMandatory(group?.isMandatory ?? false)
    setIsFamilyContribution(group?.isFamilyContribution ?? false)
    setMaxAdults(group?.maxAdults != null ? String(group.maxAdults) : '')
    setMaxPersonsUpTo18(group?.maxPersonsUpTo18 != null ? String(group.maxPersonsUpTo18) : '')
    setEditing(group ?? 'new')
  }

  /** Speichert einen Gruppenentwurf nach serverseitiger Prüfung. */
  async function saveGroup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!editing) return
    const parsedAmount = Number(amount.replace(',', '.'))
    if (!amount.trim() || !Number.isFinite(parsedAmount)) { setError('Bitte geben Sie einen gültigen Jahresbetrag ein.'); return }
    const parsedTiers: AgeTier[] = []
    for (const [index, tier] of ageTiers.entries()) {
      if (!/^\d+$/.test(tier.ageFrom.trim())) { setError(`Bitte geben Sie für Altersstufe ${index + 1} ein gültiges Von-Alter ein.`); return }
      const ageFrom = Number(tier.ageFrom)
      const ageTo = tier.ageTo.trim() === '' ? null : Number(tier.ageTo)
      if (ageTo !== null && (!/^\d+$/.test(tier.ageTo.trim()) || ageTo < ageFrom)) {
        setError(`Das Bis-Alter der Altersstufe ${index + 1} muss leer oder mindestens das Von-Alter sein.`); return
      }
      const tierAmount = Number(tier.annualAmount.replace(',', '.'))
      if (!tier.annualAmount.trim() || !Number.isFinite(tierAmount) || tierAmount < 0) {
        setError(`Bitte geben Sie für Altersstufe ${index + 1} einen gültigen Jahresbetrag ein.`); return
      }
      parsedTiers.push({ ageFrom, ageTo, annualAmount: tierAmount })
    }
    const showFamilyLimits = isFamilyContribution && parsedAmount > 0
    let parsedMaxAdults: number | null = null
    let parsedMaxPersonsUpTo18: number | null = null
    if (showFamilyLimits) {
      if (maxAdults.trim() !== '') {
        if (!/^\d+$/.test(maxAdults.trim())) { setError('Bitte geben Sie für die maximale Anzahl Erwachsene eine nichtnegative ganze Zahl ein.'); return }
        parsedMaxAdults = Number(maxAdults)
      }
      if (maxPersonsUpTo18.trim() !== '') {
        if (!/^\d+$/.test(maxPersonsUpTo18.trim())) { setError('Bitte geben Sie für die maximale Anzahl Personen bis einschließlich 18 Jahre eine nichtnegative ganze Zahl ein.'); return }
        parsedMaxPersonsUpTo18 = Number(maxPersonsUpTo18)
      }
    }
    setWorking(true)
    setError('')
    try {
      await requestJson(editing === 'new' ? '/api/contributions/groups' : `/api/contributions/groups/${encodeURIComponent(editing.contributionGroupId)}`, {
        method: editing === 'new' ? 'POST' : 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          name: groupName, annualAmount: parsedAmount, currency: 'EUR', entryRule: rule, isActive, scope,
          isMandatory: scope === 'Group' && isMandatory, ageTiers: parsedTiers,
          isFamilyContribution, maxAdults: parsedMaxAdults, maxPersonsUpTo18: parsedMaxPersonsUpTo18,
        }),
      })
      setEditing(null)
      setNotice('Die Beitragsgruppe wurde gespeichert.')
      setVersion((value) => value + 1)
      setMemberLoadedFor('')
      setMemberVersion((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Beitragsgruppe konnte nicht gespeichert werden.')
    } finally { setWorking(false) }
  }

  /** Löscht eine Beitragsgruppe nach Bestätigung und zeigt Backend-Konflikte an. */
  async function confirmDeleteGroup() {
    if (!deleting) return
    setWorking(true)
    setError('')
    setNotice('')
    try {
      const response = await fetch(`/api/contributions/groups/${encodeURIComponent(deleting.contributionGroupId)}`, { method: 'DELETE' })
      if (!response.ok) throw new Error(await errorMessage(response))
      setDeleting(null)
      setNotice('Die Beitragsgruppe wurde gelöscht.')
      setVersion((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Beitragsgruppe konnte nicht gelöscht werden.')
    } finally { setWorking(false) }
  }

  /** Ordnet dem ausgewählten Mitglied eine zusätzliche Beitragsgruppe zu. */
  async function assignGroup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const selectedGroup = groups.find((group) => group.contributionGroupId === groupToAssign)
    if (selectedGroup?.scope === 'Group' && !assignmentDepartmentGroupId) {
      setError('Bei einem Gruppenbeitrag muss eine Gruppe oder Abteilung gewählt werden.')
      setNotice('')
      return
    }
    const previousGroup = groupToAssign
    const previousDepartment = assignmentDepartmentGroupId
    setGroupToAssign('')
    setAssignmentDepartmentGroupId('')
    if (!(await changeMemberData('assignments', {
      contributionGroupId: previousGroup,
      groupId: previousDepartment || null,
    }, 'Die Beitragsgruppe wurde zugeordnet.'))) {
      setGroupToAssign(previousGroup)
      setAssignmentDepartmentGroupId(previousDepartment)
    }
  }

  /** Plant einen Beitragsgruppenwechsel für das nächste Kalenderjahr. */
  async function scheduleChange(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const selectedGroup = groups.find((group) => group.contributionGroupId === changeTo)
    if (selectedGroup?.scope === 'Group' && !changeDepartmentGroupId) {
      setError('Bei einem Gruppenbeitrag muss eine Gruppe oder Abteilung gewählt werden.')
      setNotice('')
      return
    }
    const previousFrom = changeFrom
    const previousTo = changeTo
    const previousDepartment = changeDepartmentGroupId
    setChangeFrom('')
    setChangeTo('')
    setChangeDepartmentGroupId('')
    if (!(await changeMemberData('changes', {
      fromGroupId: previousFrom,
      toGroupId: previousTo,
      groupId: previousDepartment || null,
    }, 'Der Beitragsgruppenwechsel wurde zum Jahresbeginn vorgemerkt.'))) {
      setChangeFrom(previousFrom)
      setChangeTo(previousTo)
      setChangeDepartmentGroupId(previousDepartment)
    }
  }

  /** Speichert eine neue direkte Zahlendenzuordnung. */
  async function savePayer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    await changeMemberData('payer', {
      payerMemberId: payerKind === 'member' ? selectedPayer : null,
      externalPayerId: payerKind === 'external' ? selectedPayer : null,
    }, 'Die Zahlendenzuordnung wurde gespeichert.', 'PUT')
  }

  /** Führt eine mitgliederbezogene Änderung aus und lädt den aktuellen Stand. */
  async function changeMemberData(resource: string, value: object, success: string, method = 'POST') {
    setWorking(true)
    setError('')
    setNotice('')
    try {
      await requestJson(`/api/contributions/members/${encodeURIComponent(selectedMemberId)}/${resource}`, {
        method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(value),
      })
      setNotice(success)
      setMemberLoadedFor('')
      setMemberLoadFailed(false)
      setMemberVersion((current) => current + 1)
      return true
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Änderung konnte nicht gespeichert werden.')
      return false
    } finally { setWorking(false) }
  }

  /** Legt einen externen Zahler ohne Bankdaten an. */
  async function createExternalPayer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setWorking(true)
    setError('')
    try {
      const result = await requestJson<ExternalPayer>('/api/contributions/external-payers', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ name: externalName, email: externalEmail }),
      })
      setExternalName('')
      setExternalEmail('')
      setPayerKind('external')
      setSelectedPayer(result.externalPayerId)
      setNotice('Der externe Zahler wurde angelegt.')
      setVersion((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der externe Zahler konnte nicht angelegt werden.')
    } finally { setWorking(false) }
  }

  const parsedAmountForFamilyLimits = amount.trim() === '' ? null : Number(amount.replace(',', '.'))
  const showFamilyLimits = isFamilyContribution && parsedAmountForFamilyLimits !== null &&
    Number.isFinite(parsedAmountForFamilyLimits) && parsedAmountForFamilyLimits > 0

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      administrationSection="contributions"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={() => undefined}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar"><div><p className="dt-kicker">Mitgliederverwaltung</p><h1>Beiträge<span className="dt-dot">.</span></h1></div>{canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editGroup()}>Beitragsgruppe anlegen</button>}</header>
      <div className="dt-content">
        {!editing && !deleting && error && <p className="dt-error" role="alert">{error}</p>}
        {notice && <p className="dt-success" role="status">{notice}</p>}
        <section className="dt-tablecard" aria-label="Beitragsgruppen"><div className="dt-tablecard__head"><span>Beitragsgruppen</span></div><div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Name</th><th>Geltungsbereich</th><th>Gruppe/Abteilung</th><th>Zuordnung</th><th>Jahresbetrag</th><th>Altersstaffelung</th><th>Eintrittsregel</th><th>Status</th><th>Aktionen</th></tr></thead><tbody>
          {groups.map((group) => <tr key={group.contributionGroupId}><td>{group.name}</td><td>{group.scope === 'Main' ? 'Hauptverein' : 'Gruppe'}</td><td>{group.groupName ?? '–'}</td><td>{group.scope === 'Group' ? group.isMandatory ? 'Obligatorisch' : 'Selektiv' : '–'}</td><td>{money(group.annualAmount, group.currency)}</td><td>{group.ageTiers?.length ? `${group.ageTiers.length} Stufen` : 'Grundbetrag'}</td><td>{ruleLabels[group.entryRule]}</td><td>{group.annualAmount === null ? 'Unvollständig' : group.isActive ? 'Aktiv' : 'Inaktiv'}</td><td>{canWrite && <><button className="dt-btn dt-btn--secondary" type="button" onClick={() => editGroup(group)}>Bearbeiten</button><button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setNotice(''); setDeleting(group) }}>Löschen</button></>}</td></tr>)}
        </tbody></table></div></section>
        <section className="dt-card" aria-label="Mitglied für Beitragsverwaltung"><h2>Mitglied auswählen<span className="dt-dot">.</span></h2>
          <form className="member-search" onSubmit={(event) => void searchMembers(event)}><label className="dt-field"><span className="dt-field__label">Mitglied suchen</span><input className="dt-input" value={search} onChange={(event) => setSearch(event.target.value)} /></label><button className="dt-btn dt-btn--secondary" type="submit">Mitglieder suchen</button></form>
          <label className="dt-field"><span className="dt-field__label">Mitglied</span><select className="dt-select" value={selectedMemberId} onChange={(event) => { setSelectedMemberId(event.target.value); setMemberLoadedFor(''); setMemberLoadFailed(false); setAssignments([]); setPayer({ payerMemberId: null, externalPayerId: null }); setNotice(''); setError('') }}><option value="">Bitte auswählen</option>{members.map((member) => <option key={member.memberId} value={member.memberId}>{memberLabel(member)}</option>)}</select></label>
        </section>
        {selectedMemberId && memberLoadedFor !== selectedMemberId && (memberLoadFailed
          ? <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setMemberLoadFailed(false); setError(''); setMemberVersion((value) => value + 1) }}>Beitragsdaten erneut laden</button>
          : <p role="status">Beitragsdaten werden geladen.</p>)}
        {selectedMemberId && memberLoadedFor === selectedMemberId && <>
          <section className="dt-tablecard" aria-label="Zugeordnete Beitragsgruppen"><div className="dt-tablecard__head"><span>Beitragszuordnungen</span></div><div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Beitragsgruppe</th><th>Gruppe/Abteilung</th><th>Gültig ab</th><th>Gültig bis</th><th>Erster Jahresbeitrag</th></tr></thead><tbody>{assignments.map((item) => <tr key={item.assignmentId}><td>{item.groupName}</td><td>{item.departmentGroupName ?? '–'}</td><td>{dateLabel(item.validFrom)}</td><td>{dateLabel(item.validUntil)}</td><td>{money(item.firstYearAmount, item.currency)}</td></tr>)}</tbody></table></div></section>
          {canWrite && <section className="dt-card" aria-label="Beitragsgruppen zuordnen">
            <h2>Beitragsgruppen zuordnen<span className="dt-dot">.</span></h2>
            <form className="dt-form" onSubmit={(event) => void assignGroup(event)}>
              <label className="dt-field"><span className="dt-field__label">Zusätzliche Beitragsgruppe</span><select className="dt-select" required value={groupToAssign} onChange={(event) => setGroupToAssign(event.target.value)}><option value="">Bitte auswählen</option>{groups.filter((group) => group.isActive).map((group) => <option key={group.contributionGroupId} value={group.contributionGroupId}>{group.name}</option>)}</select></label>
              <label className="dt-field"><span className="dt-field__label">Gruppe/Abteilung</span><select className="dt-select" aria-label="Gruppe/Abteilung" required={groups.find((group) => group.contributionGroupId === groupToAssign)?.scope === 'Group'} value={assignmentDepartmentGroupId} onChange={(event) => setAssignmentDepartmentGroupId(event.target.value)}><option value="">Keine Zuordnung</option>{departmentGroups.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}</select></label>
              <div><button className="dt-btn dt-btn--primary" type="submit" disabled={working}>Gruppe zuordnen</button></div>
            </form>
            <form className="dt-form" onSubmit={(event) => void scheduleChange(event)}>
              <label className="dt-field"><span className="dt-field__label">Bisherige Beitragsgruppe</span><select className="dt-select" required value={changeFrom} onChange={(event) => setChangeFrom(event.target.value)}><option value="">Bitte auswählen</option>{assignments.filter((item) => !item.validUntil).map((item) => <option key={item.assignmentId} value={item.contributionGroupId}>{item.groupName}</option>)}</select></label>
              <label className="dt-field"><span className="dt-field__label">Neue Beitragsgruppe</span><select className="dt-select" required value={changeTo} onChange={(event) => setChangeTo(event.target.value)}><option value="">Bitte auswählen</option>{groups.filter((group) => group.isActive).map((group) => <option key={group.contributionGroupId} value={group.contributionGroupId}>{group.name}</option>)}</select></label>
              <label className="dt-field"><span className="dt-field__label">Gruppe/Abteilung</span><select className="dt-select" aria-label="Gruppe/Abteilung für Wechsel" required={groups.find((group) => group.contributionGroupId === changeTo)?.scope === 'Group'} value={changeDepartmentGroupId} onChange={(event) => setChangeDepartmentGroupId(event.target.value)}><option value="">Keine Zuordnung</option>{departmentGroups.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}</select></label>
              <div><button className="dt-btn dt-btn--secondary" type="submit" disabled={working}>Wechsel zum Jahresbeginn vormerken</button></div>
            </form>
          </section>}
          <section className="dt-card" aria-label="Zahlendenzuordnung"><h2>Zahlender<span className="dt-dot">.</span></h2>
            {!canWrite ? <p>{payer.payerMemberId ? 'Abweichendes Mitglied' : payer.externalPayerId ? 'Externer Zahler' : 'Mitglied zahlt selbst'}</p> : <form className="dt-form" onSubmit={(event) => void savePayer(event)}>
              <label className="dt-field"><span className="dt-field__label">Zahlungszuordnung</span><select className="dt-select" value={payerKind} onChange={(event) => { setPayerKind(event.target.value as typeof payerKind); setSelectedPayer('') }}><option value="self">Mitglied zahlt selbst</option><option value="member">Anderes Mitglied</option><option value="external">Externer Zahler</option></select></label>
              {payerKind !== 'self' && <label className="dt-field"><span className="dt-field__label">Zahler auswählen</span><select className="dt-select" required value={selectedPayer} onChange={(event) => setSelectedPayer(event.target.value)}><option value="">Bitte auswählen</option>{payerKind === 'member' ? <>{selectedPayer && !members.some((item) => item.memberId === selectedPayer) && <option value={selectedPayer}>Bisherige Zuordnung</option>}{members.filter((item) => item.memberId !== selectedMemberId).map((item) => <option key={item.memberId} value={item.memberId}>{memberLabel(item)}</option>)}</> : <>{selectedPayer && !externalPayers.some((item) => item.externalPayerId === selectedPayer) && <option value={selectedPayer}>Ausgewählter externer Zahler</option>}{externalPayers.map((item) => <option key={item.externalPayerId} value={item.externalPayerId}>{item.name}</option>)}</>}</select></label>}
              <div><button className="dt-btn dt-btn--primary" type="submit" disabled={working}>Zahler speichern</button></div>
            </form>}
            {canWrite && <form className="dt-form" onSubmit={(event) => void createExternalPayer(event)}><label className="dt-field"><span className="dt-field__label">Name des externen Zahlers</span><input className="dt-input" required maxLength={200} value={externalName} onChange={(event) => setExternalName(event.target.value)} /></label><label className="dt-field"><span className="dt-field__label">E-Mail des externen Zahlers</span><input className="dt-input" type="email" maxLength={320} value={externalEmail} onChange={(event) => setExternalEmail(event.target.value)} /></label><div><button className="dt-btn dt-btn--secondary" type="submit" disabled={working}>Externen Zahler anlegen</button></div></form>}
          </section>
        </>}
      </div>
    </main>
    {editing && <div className="dt-backdrop" onClick={(event) => { if (event.target === event.currentTarget && !working) setEditing(null) }}><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="contribution-title"><div className="dt-modal__head"><h2 id="contribution-title">{editing === 'new' ? 'Beitragsgruppe anlegen' : 'Beitragsgruppe bearbeiten'}</h2><button className="dt-modal__close" type="button" aria-label="Schließen" disabled={working} onClick={() => setEditing(null)}>×</button></div>
      <form onSubmit={(event) => void saveGroup(event)}><div className="dt-modal__body"><div className="dt-form"><label className="dt-field"><span className="dt-field__label">Name</span><input className="dt-input" required maxLength={200} value={groupName} onChange={(event) => setGroupName(event.target.value)} /></label><label className="dt-field"><span className="dt-field__label">Geltungsbereich</span><select className="dt-select" aria-label="Geltungsbereich" required value={scope} onChange={(event) => { const nextScope = event.target.value as ContributionScope; setScope(nextScope); if (nextScope === 'Main') setIsMandatory(false) }}><option value="Main">Beitrag für den Hauptverein</option><option value="Group">Gruppenbeitrag</option></select></label>{scope === 'Group' && <label className="dt-check"><input type="checkbox" aria-label="Obligatorischer Gruppenbeitrag" checked={isMandatory} onChange={(event) => setIsMandatory(event.target.checked)} />Obligatorischer Gruppenbeitrag (wird bei Gruppenzuordnung automatisch zugewiesen)</label>}<label className="dt-field"><span className="dt-field__label">Jahresbetrag in Euro</span><input className="dt-input" inputMode="decimal" required value={amount} onChange={(event) => setAmount(event.target.value)} /></label><label className="dt-check"><input type="checkbox" aria-label="Familienbeitrag" checked={isFamilyContribution} onChange={(event) => setIsFamilyContribution(event.target.checked)} />Familienbeitrag</label><label className="dt-field"><span className="dt-field__label">Eintrittsregel</span><select className="dt-select" value={rule} onChange={(event) => setRule(event.target.value as Rule)}>{Object.entries(ruleLabels).map(([value, label]) => <option value={value} key={value}>{label}</option>)}</select></label>
        {showFamilyLimits && <>
          <label className="dt-field"><span className="dt-field__label">Maximale Erwachsene</span><input className="dt-input" type="number" min={0} step={1} placeholder="Keine Begrenzung" value={maxAdults} onChange={(event) => setMaxAdults(event.target.value)} /></label>
          <label className="dt-field"><span className="dt-field__label">Maximale Personen bis einschließlich 18 Jahre</span><input className="dt-input" type="number" min={0} step={1} placeholder="Keine Begrenzung" value={maxPersonsUpTo18} onChange={(event) => setMaxPersonsUpTo18(event.target.value)} /></label>
          <p className="dt-muted dt-field--12">Leer lassen bedeutet keine Begrenzung. Der Wert 0 bedeutet, dass keine Person dieser Altersgruppe zugelassen ist. Die zulässige Personenzahl kann je Familienbeitrag unterschiedlich sein.</p>
        </>}
        <div className="dt-field dt-field--12">
          <span className="dt-field__label">Altersstaffelung</span>
          <p className="dt-muted">Ohne Altersstufen gilt der Jahresbetrag für alle Mitglieder. Altersstufen müssen ab 0 lückenlos sein; die letzte Stufe hat kein Bis-Alter.</p>
          {ageTiers.length === 0 && <p className="dt-muted">Keine Altersstufen definiert.</p>}
          {ageTiers.map((tier, index) => <div className="age-tier-row" key={index}>
            <label className="dt-field"><span className="dt-field__label">Von Alter</span><input className="dt-input" aria-label={`Von Alter Stufe ${index + 1}`} type="number" min="0" step="1" required value={tier.ageFrom} onChange={(event) => setAgeTiers((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, ageFrom: event.target.value } : item))} /></label>
            <label className="dt-field"><span className="dt-field__label">Bis Alter (optional)</span><input className="dt-input" aria-label={`Bis Alter Stufe ${index + 1}`} type="number" min="0" step="1" value={tier.ageTo} onChange={(event) => setAgeTiers((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, ageTo: event.target.value } : item))} /></label>
            <label className="dt-field"><span className="dt-field__label">Jahresbetrag</span><input className="dt-input" aria-label={`Jahresbetrag Stufe ${index + 1}`} inputMode="decimal" required value={tier.annualAmount} onChange={(event) => setAgeTiers((current) => current.map((item, itemIndex) => itemIndex === index ? { ...item, annualAmount: event.target.value } : item))} /></label>
            <button className="dt-btn dt-btn--secondary" type="button" aria-label={`Altersstufe ${index + 1} entfernen`} onClick={() => setAgeTiers((current) => current.filter((_, itemIndex) => itemIndex !== index))}>Entfernen</button>
          </div>)}
          <div><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setAgeTiers((current) => [...current, { ageFrom: current.length === 0 ? '0' : '', ageTo: '', annualAmount: '' }])}>Altersstufe hinzufügen</button></div>
        </div>
        <label className="dt-check"><input type="checkbox" checked={isActive} onChange={(event) => setIsActive(event.target.checked)} />Aktiv</label>{error && <p className="dt-error" role="alert">{error}</p>}</div></div><div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setEditing(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="submit" disabled={working}>Beitragsgruppe speichern</button></div></form>
    </section></div>}
    {deleting && <div className="dt-backdrop" onClick={() => { if (!working) setDeleting(null) }}><section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-contribution-title" onClick={(event) => event.stopPropagation()}>
      <header className="dt-modal__head"><h2 id="delete-contribution-title">Beitragsgruppe löschen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" disabled={working} onClick={() => setDeleting(null)}>Schließen</button></header>
      <div className="dt-modal__body"><p>Möchten Sie „{deleting.name}“ löschen? Zugeordnete Beitragsgruppen können nicht gelöscht werden.</p>{error && <p className="dt-error" role="alert">{error}</p>}</div>
      <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={working} onClick={() => setDeleting(null)}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="button" disabled={working} onClick={() => void confirmDeleteGroup()}>Beitragsgruppe löschen</button></footer>
    </section></div>}
  </div>
}

export default ContributionsPage
