import { useEffect, useState } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type GroupSummary = {
  groupId: string
  name: string
  description: string | null
  parentGroupId: string | null
  isActive: boolean
  isMainGroup: boolean
  memberCount: number
  contributionGroupId: string | null
  contributionGroupName: string | null
  contributionGroupIds?: string[] | null
  contributionGroupNames?: string[] | null
}

type GroupMember = {
  groupAssignmentId: string
  memberId: string
  personName: string
  memberNumber: number | null
  validFrom: string | null
  validUntil: string | null
  isCurrent: boolean
  contributionGroupId: string | null
  contributionGroupName: string | null
}

type ContributionGroup = {
  contributionGroupId: string
  name: string
  annualAmount: number | null
  isActive: boolean
  scope: 'Main' | 'Group'
}

type MemberColumnFilter = {
  name: string
  memberNumber: string
  validFrom: string
  validUntil: string
  status: string
  contributionGroupId: string
}

const emptyMemberFilter: MemberColumnFilter = {
  name: '',
  memberNumber: '',
  validFrom: '',
  validUntil: '',
  status: '',
  contributionGroupId: '',
}

type GroupsPageProps = {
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
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
  onOpenMember: (memberId: string) => void
}

/** Liefert das heutige Datum als lokalen ISO-Tag für Eingabefelder. */
function localToday() {
  const date = new Date()
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

/** Formatiert ein optionales ISO-Datum in der deutschen Anzeige. */
function displayDate(value: string | null) {
  if (!value) return '–'
  return new Intl.DateTimeFormat('de-DE').format(new Date(`${value}T00:00:00`))
}

/** Liest eine Fehlermeldung aus einer API-Antwort. */
async function readError(response: Response) {
  try {
    const body: unknown = await response.json()
    if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
      const errors = Object.values(body.errors).flat()
      if (errors.length > 0) return String(errors[0])
    }
    if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') return body.title
  } catch {
    return `Die Anfrage ist fehlgeschlagen (${response.status}).`
  }
  return `Die Anfrage ist fehlgeschlagen (${response.status}).`
}

/** Führt eine JSON-Anfrage aus und wirft die strukturierte Fehlermeldung des Backends. */
async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) throw new Error(await readError(response))
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Stellt die Gruppen- und Abteilungsübersicht mit Mitgliederzahlen und filterbaren Mitgliederlisten im Hauptbereich dar. */
function GroupsPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canWrite,
  permissions, busy, onLogout, onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents,
  onNavigateMeetings, onNavigateContributions, onNavigateContributionRuns, onNavigateAdministration, onOpenMember,
}: GroupsPageProps) {
  const [groups, setGroups] = useState<GroupSummary[]>([])
  const [contributionGroups, setContributionGroups] = useState<ContributionGroup[]>([])
  const [selectedGroupId, setSelectedGroupId] = useState<string | null>(null)
  const [members, setMembers] = useState<GroupMember[]>([])
  const [memberFilter, setMemberFilter] = useState<MemberColumnFilter>(emptyMemberFilter)
  const [loading, setLoading] = useState(true)
  const [membersLoading, setMembersLoading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  /** Aktualisiert die Gruppenübersicht mit den aktuellen Mitgliederzahlen. */
  async function refreshGroups() {
    try {
      const [nextGroups, nextContributionGroups] = await Promise.all([
        requestJson<GroupSummary[]>('/api/member-groups'),
        requestJson<ContributionGroup[]>('/api/contributions/groups'),
      ])
      setGroups(nextGroups)
      setContributionGroups(nextContributionGroups)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Gruppen konnten nicht geladen werden.')
    }
  }

  /** Lädt die Mitgliederliste der ausgewählten Gruppe. */
  async function loadMembers(groupId: string) {
    setMembersLoading(true)
    try {
      setMembers(await requestJson<GroupMember[]>(`/api/member-groups/${encodeURIComponent(groupId)}/members`))
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Mitglieder der Gruppe konnten nicht geladen werden.')
    } finally {
      setMembersLoading(false)
    }
  }

  /** Wählt eine Gruppe aus und lädt ihre Mitgliederliste mit zurückgesetzten Spaltenfiltern. */
  async function openGroup(group: GroupSummary) {
    setSelectedGroupId(group.groupId)
    setError('')
    setNotice('')
    setMembers([])
    setMemberFilter(emptyMemberFilter)
    await loadMembers(group.groupId)
  }

  useEffect(() => {
    let active = true
    async function loadInitialGroups() {
      try {
        const [result, nextContributionGroups] = await Promise.all([
          requestJson<GroupSummary[]>('/api/member-groups'),
          requestJson<ContributionGroup[]>('/api/contributions/groups'),
        ])
        if (active) {
          setGroups(result)
          setContributionGroups(nextContributionGroups)
        }
      } catch (cause) {
        if (active) setError(cause instanceof Error ? cause.message : 'Gruppen konnten nicht geladen werden.')
      } finally {
        if (active) setLoading(false)
      }
    }
    void loadInitialGroups()
    return () => { active = false }
  }, [])

  /** Ändert die Beitragsgruppe eines Mitglieds für die aktuelle Gruppe. */
  async function changeGroupContribution(member: GroupMember, contributionGroupId: string) {
    if (!selectedGroupId) return
    setSaving(true)
    setError('')
    setNotice('')
    try {
      await requestJson<unknown>(
        `/api/member-groups/${encodeURIComponent(selectedGroupId)}/members/${encodeURIComponent(member.memberId)}/contribution`,
        {
          method: 'PUT',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ contributionGroupId: contributionGroupId || null }),
        },
      )
      setNotice('Die Beitragsgruppe wurde gespeichert.')
      await Promise.all([loadMembers(selectedGroupId), refreshGroups()])
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Beitragsgruppe konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  const selectedGroup = groups.find((group) => group.groupId === selectedGroupId) ?? null
  const today = localToday()

  /** Prüft eine Mitgliedszeile gegen die aktiven Spaltenfilter. */
  function matchesMemberFilter(member: GroupMember) {
    const normalize = (value: string) => value.trim().toLocaleLowerCase('de-DE')
    const name = normalize(memberFilter.name)
    const memberNumber = normalize(memberFilter.memberNumber)
    const validFrom = normalize(memberFilter.validFrom)
    const validUntil = normalize(memberFilter.validUntil)
    const fromText = normalize(`${member.validFrom ?? ''} ${displayDate(member.validFrom)}`)
    const untilText = normalize(`${member.validUntil ?? ''} ${displayDate(member.validUntil)}`)
    if (name && !normalize(member.personName).includes(name)) return false
    if (memberNumber && !(member.memberNumber?.toString() ?? '').includes(memberNumber)) return false
    if (validFrom && !fromText.includes(validFrom)) return false
    if (validUntil && !untilText.includes(validUntil)) return false
    if (memberFilter.status && assignmentStatus(member) !== memberFilter.status) return false
    if (memberFilter.contributionGroupId === '__none__' && member.contributionGroupId) return false
    if (memberFilter.contributionGroupId && memberFilter.contributionGroupId !== '__none__' &&
        member.contributionGroupId !== memberFilter.contributionGroupId) return false
    return true
  }

  const filteredMembers = members.filter(matchesMemberFilter)

  /** Bestimmt die fachliche Statusbezeichnung einer Gruppenzuordnung. */
  function assignmentStatus(member: GroupMember) {
    if (member.isCurrent) return 'Aktiv'
    if (member.validFrom && member.validFrom > today) return 'Geplant'
    return 'Beendet'
  }

  return (
    <div className="dt-app">
      <AppSidebar
        email={email}
        organizationName={organizationName}
        organizationLogoUrl={organizationLogoUrl}
        organizationLogoError={organizationLogoError}
        permissions={permissions}
        busy={busy}
        onLogout={onLogout}
        groupsActive
        onNavigateMembers={onNavigateMembers}
        onNavigateContacts={onNavigateContacts}
        onNavigateCommunication={onNavigateCommunication}
        onNavigateEvents={onNavigateEvents}
        onNavigateMeetings={onNavigateMeetings}
        onNavigateGroups={() => undefined}
        onNavigateAdministration={(section) => onNavigateAdministration(section)}
        onNavigateContributions={onNavigateContributions}
        onNavigateContributionRuns={onNavigateContributionRuns}
      />
      <main className="dt-main">
        <header className="dt-topbar">
          <div>
            <p className="dt-kicker">Mitgliederverwaltung</p>
            <h1>Gruppen/Abteilungen<span className="dt-dot">.</span></h1>
          </div>
        </header>
        <div className="dt-content">
          {notice && <p className="dt-success" role="status">{notice}</p>}
          {error && <p className="dt-error" role="alert">{error}</p>}
          {loading ? <p role="status">Gruppen werden geladen.</p> : (
            <>
              <section className="dt-tablecard" aria-label="Gruppenliste">
                <div className="dt-tablecard__head"><span>Gruppen und Abteilungen</span><span>{groups.length} Gruppen</span></div>
                <div className="dt-table-scroll">
                  <table className="dt-table">
                    <thead>
                      <tr>
                        <th>Name</th>
                        <th>Beschreibung</th>
                        <th>Übergeordnet</th>
                        <th>Status</th>
                        <th>Beitragsgruppen</th>
                        <th>Mitglieder</th>
                        <th>Aktion</th>
                      </tr>
                    </thead>
                    <tbody>
                      {groups.map((group) => (
                        <tr key={group.groupId}>
                          <td>{group.name}{group.isMainGroup && <span className="dt-muted"> (Vereinsmitgliedschaft)</span>}</td>
                          <td>{group.description || '–'}</td>
                          <td>{groups.find((item) => item.groupId === group.parentGroupId)?.name ?? '–'}</td>
                          <td>{group.isActive ? 'Aktiv' : 'Deaktiviert'}</td>
                          <td>{group.contributionGroupNames?.length ? group.contributionGroupNames.join(', ') : group.contributionGroupName ?? contributionGroups.find((item) => item.contributionGroupId === group.contributionGroupId)?.name ?? '–'}</td>
                          <td>{group.memberCount}</td>
                          <td>
                            <button
                              className="dt-btn dt-btn--secondary"
                              type="button"
                              onClick={() => void openGroup(group)}
                            >
                              Mitglieder anzeigen
                            </button>
                          </td>
                        </tr>
                      ))}
                      {groups.length === 0 && <tr><td colSpan={7}>Keine Gruppen angelegt.</td></tr>}
                    </tbody>
                  </table>
                </div>
              </section>
              {selectedGroup && (
                <section className="dt-tablecard" aria-label={`Mitglieder der Gruppe ${selectedGroup.name}`}>
                  <div className="dt-tablecard__head">
                    <h2>Mitglieder: {selectedGroup.name}</h2>
                    <span>{filteredMembers.length} von {members.length} Mitgliedern</span>
                  </div>
                  {selectedGroup.isMainGroup && (
                    <p className="dt-hint">Die Zugehörigkeit zum Hauptverein entsteht mit dem Eintrittsdatum und endet mit dem Austritt. Sie wird im Mitgliederprofil gepflegt.</p>
                  )}
                  {membersLoading ? <p role="status">Mitglieder werden geladen.</p> : (
                    <div className="dt-table-scroll">
                      <table className="dt-table">
                        <thead>
                          <tr>
                            <th>Name</th>
                            <th>Mitgliedsnummer</th>
                            <th>Gültig ab</th>
                            <th>Gültig bis</th>
                            <th>Status</th>
                            <th>Beitragsgruppe</th>
                          </tr>
                          <tr className="member-filter-row">
                            <th><input className="dt-input member-column-filter" type="search" aria-label="Name filtern" placeholder="Filtern…" value={memberFilter.name} onChange={(event) => setMemberFilter({ ...memberFilter, name: event.target.value })} /></th>
                            <th><input className="dt-input member-column-filter" type="search" aria-label="Mitgliedsnummer filtern" placeholder="Filtern…" value={memberFilter.memberNumber} onChange={(event) => setMemberFilter({ ...memberFilter, memberNumber: event.target.value })} /></th>
                            <th><input className="dt-input member-column-filter" type="search" aria-label="Gültig ab filtern" placeholder="Filtern…" value={memberFilter.validFrom} onChange={(event) => setMemberFilter({ ...memberFilter, validFrom: event.target.value })} /></th>
                            <th><input className="dt-input member-column-filter" type="search" aria-label="Gültig bis filtern" placeholder="Filtern…" value={memberFilter.validUntil} onChange={(event) => setMemberFilter({ ...memberFilter, validUntil: event.target.value })} /></th>
                            <th>
                              <select className="dt-input member-column-filter" aria-label="Status filtern" value={memberFilter.status} onChange={(event) => setMemberFilter({ ...memberFilter, status: event.target.value })}>
                                <option value="">Alle</option>
                                <option value="Aktiv">Aktiv</option>
                                <option value="Geplant">Geplant</option>
                                <option value="Beendet">Beendet</option>
                              </select>
                            </th>
                            <th>
                              <select className="dt-input member-column-filter" aria-label="Beitragsgruppe filtern" value={memberFilter.contributionGroupId} onChange={(event) => setMemberFilter({ ...memberFilter, contributionGroupId: event.target.value })}>
                                <option value="">Alle</option>
                                <option value="__none__">Keine Beitragsgruppe</option>
                                {contributionGroups.map((item) => (
                                  <option key={item.contributionGroupId} value={item.contributionGroupId}>{item.name}</option>
                                ))}
                              </select>
                            </th>
                          </tr>
                        </thead>
                        <tbody>
                          {filteredMembers.map((member) => (
                            <tr key={member.groupAssignmentId}>
                              <td>
                                <button className="member-link" type="button" onClick={() => onOpenMember(member.memberId)}>{member.personName}</button>
                              </td>
                              <td>{member.memberNumber ?? '–'}</td>
                              <td>{displayDate(member.validFrom)}</td>
                              <td>{displayDate(member.validUntil)}</td>
                              <td>{assignmentStatus(member)}</td>
                              <td>
                                {canWrite ? (() => {
                                  const expectedScope = selectedGroup?.isMainGroup ? 'Main' : 'Group'
                                  const matching = contributionGroups.filter((item) => item.scope === expectedScope)
                                  return (
                                    <select
                                      className="dt-input member-contribution-select"
                                      aria-label={`Beitragsgruppe für ${member.personName}`}
                                      disabled={saving}
                                      value={member.contributionGroupId ?? ''}
                                      onChange={(event) => void changeGroupContribution(member, event.target.value)}
                                    >
                                      <option value="">Keine Beitragsgruppe</option>
                                      {member.contributionGroupId && !matching.some((item) => item.contributionGroupId === member.contributionGroupId) && (
                                        <option value={member.contributionGroupId}>{member.contributionGroupName ?? 'Bisherige Beitragsgruppe'}</option>
                                      )}
                                      {matching.map((item) => (
                                        <option key={item.contributionGroupId} value={item.contributionGroupId}>{item.name}</option>
                                      ))}
                                    </select>
                                  )
                                })() : member.contributionGroupName ?? '–'}
                              </td>
                            </tr>
                          ))}
                          {members.length === 0 && <tr><td colSpan={6}>Keine Mitglieder in dieser Gruppe.</td></tr>}
                          {members.length > 0 && filteredMembers.length === 0 && <tr><td colSpan={6}>Keine Mitglieder für die Filter gefunden.</td></tr>}
                        </tbody>
                      </table>
                    </div>
                  )}
                </section>
              )}
            </>
          )}
        </div>
      </main>
    </div>
  )
}

export default GroupsPage
