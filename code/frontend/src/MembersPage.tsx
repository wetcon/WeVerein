import { startTransition, useEffect, useRef, useState } from 'react'
import type { FormEvent, KeyboardEvent as ReactKeyboardEvent } from 'react'
import AppSidebar from './AppSidebar'
import NavigationIcon from './NavigationIcon'
import OrganizationBrand from './OrganizationBrand'
import Sidebar from './Sidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'
import type { MembersSection } from './MembersNavigation'
import DfbNetPreview from './DfbNetPreview'
import DfbNetPaymentDetails from './DfbNetPaymentDetails'
import EmailLogsPanel from './EmailLogsPanel'
import { MemberAccessManagement, MemberAccessOverview } from './MemberAccess'
import { MemberInvitationDialogPanel, MemberInvitationRuns, type MemberInvitationSelection } from './MemberInvitations'
import AdmissionRequestsPanel from './AdmissionRequestsPanel'
import FamilyGroupsPanel from './FamilyGroupsPanel'

type Member = {
  memberId: string
  memberNumber: number | null
  memberType: 'Person' | 'Company'
  firstName: string | null
  lastName: string | null
  companyName: string | null
  primaryEmail: string | null
  entryDate: string | null
  exitDate: string | null
  status: string
  paysForOthers: boolean
  hasNoBankAccount: boolean
}

type Membership = {
  membershipId: string
  startDate: string
  endDate: string | null
  status: string
  groupIds: string[]
  feePlanId: string | null
}

type MemberAddress = {
  street: string
  city: string
  postalCode: string
}

type MemberGroup = {
  groupId: string
  name: string
  validFrom: string | null
  validUntil: string | null
  groupAssignmentId: string | null
  contributionGroupId: string | null
  contributionGroupName: string | null
}

type ContributionGroup = {
  contributionGroupId: string
  name: string
  annualAmount: number | null
  isActive: boolean
  scope: 'Main' | 'Group'
  isMandatory?: boolean
  groupId?: string | null
}

type MemberContributionClaim = {
  contributionClaimId: string
  groupId: string | null
  groupName: string | null
  contributionYear: number
  contributionGroupName: string
  amount: number
  currency: string
  status: string
  paidAt: string | null
  returnedAt: string | null
  failureReason: string | null
}

type MemberContributionPayment = {
  contributionClaimEventId: string
  contributionClaimId: string
  kind: string
  groupName: string | null
  contributionYear: number
  contributionGroupName: string
  amount: number
  currency: string
  occurredAt: string
  reason: string | null
  source?: string
}

type MemberPaymentHistory = {
  claims: MemberContributionClaim[]
  payments: MemberContributionPayment[]
}

type MemberHonor = {
  honorId: string
  name: string
  description: string | null
  feeExemptionScope: 'None' | 'Main' | 'All'
  isActive: boolean
  awardedAt: string | null
  comment: string | null
}

type AnniversaryStages = {
  ageEnabled: boolean
  ageStages: number[]
  membershipYearsEnabled: boolean
  membershipYearStages: number[]
}

type HonorCatalogItem = {
  honorId: string
  name: string
  description: string | null
  feeExemptionScope: 'None' | 'Main' | 'All'
  isActive: boolean
}

type MemberProfile = Member & {
  oldMemberNumberFieldId: string | null
  oldMemberNumberConflict: boolean
  birthDate: string | null
  gender: string | null
  phone: string | null
  mobile: string | null
  address: MemberAddress | null
  memberships: Membership[]
  groupIds: string[]
  customFieldValues: Record<string, string | null>
  honors: MemberHonor[]
  paysForOthers: boolean
  emailConsentStatus: string
  automatedEmailsEnabled: boolean
  paidForMembers: { memberId: string; name: string }[]
  payerMemberId: string | null
  payerMemberName: string | null
  externalPayerId: string | null
  externalPayerName: string | null
  mainMembership: {
    validFrom: string | null
    validUntil: string | null
    groupId: string | null
    groupAssignmentId: string | null
    contributionGroupId: string | null
    contributionGroupName: string | null
  } | null
  groups: MemberGroup[]
  paymentHistory: MemberPaymentHistory
}

type MemberResponse = {
  items: Member[]
  totalCount: number
  page: number
  pageSize: number
}

type TablePreference = {
  visibleColumns: string[]
  sortField: string
  sortDirection: 'asc' | 'desc'
  pageSize: number
  frozenColumn: string | null
}

type BulkExitResponse = {
  batchId: string
  totalCount: number
  successCount: number
  failedCount: number
  items: { memberId: string; succeeded: boolean; error: string | null }[]
}

type BulkMemberDeleteResponse = {
  batchId: string
  totalCount: number
  successCount: number
  failedCount: number
  items: { memberId: string; succeeded: boolean; error: string | null }[]
}

type MemberDraft = {
  memberType: 'Person' | 'Company'
  firstName: string
  lastName: string
  companyName: string
  birthDate: string
  gender: string
  addressStreet: string
  addressCity: string
  addressPostalCode: string
  primaryEmail: string
  phone: string
  mobile: string
  entryDate: string
  status: string
  hasNoBankAccount: boolean
  oldMemberNumber: string
  resolveOldNumberConflict: boolean
  emailConsentStatus: string
  automatedEmailsEnabled: boolean
}

type ProfileTab = 'master' | 'membership' | 'honors' | 'payments' | 'finance' | 'access'

type MembersPageProps = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canRead: boolean
  canWrite: boolean
  canDeleteMember: boolean
  canPreviewDfbNet: boolean
  canReadAdministration: boolean
  canReadAdministrationData: boolean
  canReadContacts: boolean
  canReadFinance: boolean
  permissions: string[]
  busy: boolean
  onLogout: () => void
  onOpenMember: (memberId: string) => void
  onCloseMember: () => void
  onNavigateAdministration: (section?: AdministrationSection) => void
  onNavigateContacts: () => void
  onNavigateCommunication: (section: CommunicationSection) => void
  onComposeMemberEmail: (memberIds: string[]) => void
  onNavigateEvents: () => void
  onNavigateMeetings: () => void
  onNavigateContributions: () => void
  onNavigateContributionRuns: () => void
  onNavigateGroups: () => void
  initialMemberId: string | null
  initialRequestId: string | null
  createOnOpen?: boolean
}

const columnLabels: Record<string, string> = {
  memberNumber: 'Mitgliedsnummer',
  firstName: 'Vorname',
  lastName: 'Nachname',
  primaryEmail: 'E-Mail',
  entryDate: 'Eintritt',
  exitDate: 'Austritt',
  status: 'Status',
}

const additionalExportFields: Record<string, string> = {
  memberId: 'Mitglieds-ID', memberType: 'Profiltyp', companyName: 'Verein / Firma', birthDate: 'Geburtsdatum',
  addressStreet: 'Straße und Hausnummer', addressCity: 'Ort', addressPostalCode: 'Postleitzahl',
  customFieldValues: 'Individuelle Felder',
  phone: 'Telefon', mobile: 'Mobil',
}

const defaultPreference: TablePreference = {
  visibleColumns: ['firstName', 'lastName', 'primaryEmail', 'status'],
  sortField: 'lastName',
  sortDirection: 'asc',
  pageSize: 25,
  frozenColumn: null,
}

/** Entfernt nicht mehr unterstützte Spalten aus gespeicherten Tabelleneinstellungen. */
function normalizePreference(preference: TablePreference): TablePreference {
  const visibleColumns = preference.visibleColumns.filter((column) => column in columnLabels)
  const columns = visibleColumns.length > 0 ? visibleColumns : defaultPreference.visibleColumns
  const sortField = columns.includes(preference.sortField) ? preference.sortField : columns[0]
  return {
    ...preference,
    visibleColumns: columns,
    sortField,
    frozenColumn: preference.frozenColumn && columns.includes(preference.frozenColumn)
      ? preference.frozenColumn
      : null,
  }
}

const today = () => {
  const date = new Date()
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

function displayName(member: Pick<Member, 'memberType' | 'firstName' | 'lastName' | 'companyName'>) {
  return member.memberType === 'Company'
    ? member.companyName || 'Ohne Firmennamen'
    : [member.firstName, member.lastName].filter(Boolean).join(' ')
}

function displayDate(value: string | null) {
  if (!value) return '–'
  return new Intl.DateTimeFormat('de-DE').format(new Date(`${value}T00:00:00`))
}

/** Formatiert einen ISO-Zeitpunkt in deutscher Datums- und Zeitdarstellung. */
function displayDateTime(value: string | null) {
  if (!value) return '–'
  return new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
}

/** Formatiert einen Geldbetrag in der angegebenen Währung. */
function displayMoney(value: number, currency: string) {
  return new Intl.NumberFormat('de-DE', { style: 'currency', currency }).format(value)
}

/** Liefert die deutsche Statusbezeichnung einer Beitragsforderung im Mitgliederprofil. */
function claimStatusLabel(status: string) {
  return status === 'Open' ? 'Offen'
    : status === 'Included' ? 'In Datei aufgenommen'
      : status === 'Paid' ? 'Bezahlt'
        : status === 'Failed' ? 'Storniert'
          : status
}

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

async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) throw new Error(await readError(response))
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Sucht einen vereinsinternen Zahler und speichert die direkte Zuordnung oder Selbstzahlung. */
function MemberPayerEditor({ member, onSaved }: {
  member: MemberProfile
  onSaved: (payerMemberId: string | null, payerMemberName: string | null) => void
}) {
  const [open, setOpen] = useState(false)
  const [search, setSearch] = useState('')
  const [matches, setMatches] = useState<Member[]>([])
  const [selection, setSelection] = useState('')
  const [searchMessage, setSearchMessage] = useState('')
  const [error, setError] = useState('')
  const [working, setWorking] = useState(false)
  const [saved, setSaved] = useState(false)

  /** Lädt passende Mitglieder über die vorhandene Mitgliedersuche. */
  async function searchPayers(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setWorking(true)
    setError('')
    setSearchMessage('')
    setMatches([])
    setSelection('')
    try {
      const query = new URLSearchParams({ search: search.trim(), pageSize: '100' })
      const result = await requestJson<MemberResponse>(`/api/members?${query}`)
      const candidates = result.items.filter((item) => item.memberId !== member.memberId)
      setMatches(candidates)
      if (result.totalCount > result.items.length) {
        setSearchMessage('Verfeinern Sie die Suche, um weitere passende Mitglieder zu finden.')
      } else if (candidates.length === 0) {
        setSearchMessage('Keine anderen Mitglieder gefunden.')
      }
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Mitglieder konnten nicht gesucht werden.')
    } finally {
      setWorking(false)
    }
  }

  /** Speichert erst nach ausdrücklicher Auswahl; das Backend prüft die Zuordnung. */
  async function savePayer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const payer = matches.find((item) => item.memberId === selection)
    if (working || (!payer && selection !== 'self')) return
    setWorking(true)
    setError('')
    try {
      const result = await requestJson<{ payerMemberId: string | null }>(`/api/contributions/members/${encodeURIComponent(member.memberId)}/payer`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ payerMemberId: payer?.memberId ?? null, externalPayerId: null }),
      })
      onSaved(result.payerMemberId, payer ? displayName(payer) : null)
      setOpen(false)
      setSaved(true)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Zahler konnte nicht gespeichert werden.')
    } finally {
      setWorking(false)
    }
  }

  return <>
    <div><button className="dt-btn dt-btn--secondary" type="button" aria-expanded={open} disabled={working} onClick={() => {
      setOpen(!open)
      setSearch('')
      setMatches([])
      setSelection('')
      setSearchMessage('')
      setError('')
      setSaved(false)
    }}>{open ? 'Zahlerbearbeitung schließen' : 'Zahlendes Mitglied ändern'}</button></div>
    {open && <>
      <form className="member-inline-form" onSubmit={(event) => void searchPayers(event)}>
        <label className="dt-field">
          <span className="dt-field__label">Zahlendes Mitglied suchen</span>
          <input className="dt-input" type="search" value={search} disabled={working} onChange={(event) => setSearch(event.target.value)} />
        </label>
        <div><button className="dt-btn dt-btn--secondary" type="submit" disabled={working}>Mitglieder suchen</button></div>
      </form>
      {searchMessage && <p role="status">{searchMessage}</p>}
      <form className="member-inline-form" onSubmit={(event) => void savePayer(event)}>
        <label className="dt-field">
          <span className="dt-field__label">Zahler auswählen</span>
          <select className="dt-select" required value={selection} disabled={working} onChange={(event) => setSelection(event.target.value)}>
            <option value="">Bitte auswählen</option>
            {(member.payerMemberId || member.externalPayerId) && <option value="self">Selbstzahlung</option>}
            {matches.map((item) => <option key={item.memberId} value={item.memberId}>
              {displayName(item)}{item.memberNumber !== null ? ` · Nr. ${item.memberNumber}` : ''}
            </option>)}
          </select>
        </label>
        <div><button className="dt-btn dt-btn--primary" type="submit" disabled={working || !selection}>Zahler speichern</button></div>
      </form>
      {error && <p className="dt-error" role="alert">{error}</p>}
    </>}
    {saved && <p className="dt-success" role="status">Die Zahlendenzuordnung wurde gespeichert.</p>}
  </>
}

function addQueryValues(query: URLSearchParams, name: string, values: string[]) {
  for (const value of values) query.append(name, value)
}

/** Erzeugt den direkt aufrufbaren Link zum Mitgliederprofil mit Bereich und Mitglieds-ID. */
function memberProfileHref(memberId: string) {
  const url = new URL(window.location.href)
  url.searchParams.set('bereich', 'mitglieder')
  url.searchParams.set('mitglied', memberId)
  return `${url.pathname}${url.search}${url.hash}`
}

/** Stellt die Mitgliederverwaltung und ihre geschützten Arbeitsbereiche dar. */
function MembersPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canRead, canWrite, canDeleteMember, canPreviewDfbNet, canReadAdministrationData, canReadContacts, canReadFinance, permissions, busy, onLogout, onOpenMember, onCloseMember, onNavigateAdministration, onNavigateContacts, onNavigateCommunication, onComposeMemberEmail, onNavigateEvents, onNavigateMeetings, onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, initialMemberId, initialRequestId, createOnOpen,
}: MembersPageProps) {
  const [preference, setPreference] = useState<TablePreference | null>(null)
  const [members, setMembers] = useState<Member[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [appliedSearch, setAppliedSearch] = useState('')
  const [statuses, setStatuses] = useState<string[]>([])
  const [memberTypes, setMemberTypes] = useState<string[]>([])
  const [allowOrganizationMembers, setAllowOrganizationMembers] = useState(false)
  const [accessStatus, setAccessStatus] = useState('')
  const [groupFilter, setGroupFilter] = useState('')
  const [honorFilter, setHonorFilter] = useState<string[]>([])
  const [filterGroups, setFilterGroups] = useState<{ groupId: string; name: string }[]>([])
  const [noBankAccountFilter, setNoBankAccountFilter] = useState(false)
  const [anniversaryYear, setAnniversaryYear] = useState('')
  const [anniversaryBasis, setAnniversaryBasis] = useState('Both')
  const [anniversaryStages, setAnniversaryStages] = useState<AnniversaryStages | null>(null)
  const [filterPanelOpen, setFilterPanelOpen] = useState(false)
  const [selectedIds, setSelectedIds] = useState<string[]>([])
  const [allSelected, setAllSelected] = useState(false)
  const [excludedIds, setExcludedIds] = useState<string[]>([])
  const [preparingMemberEmail, setPreparingMemberEmail] = useState(false)
  const memberEmailRequest = useRef<AbortController | null>(null)
  const [exportFields, setExportFields] = useState<string[]>([])
  const [exportFormat, setExportFormat] = useState<'csv' | 'xml'>('xml')
  const [exportConfirmed, setExportConfirmed] = useState(false)
  const [exportError, setExportError] = useState('')
  const [exporting, setExporting] = useState(false)
  const [dialog, setDialog] = useState<'create' | 'bulkExit' | 'bulkDelete' | 'delete' | 'export' | 'invite' | null>(null)
  const [inviteSelection, setInviteSelection] = useState<MemberInvitationSelection | null>(null)
  const [inviteBatchId, setInviteBatchId] = useState<string | null>(null)
  const [profile, setProfile] = useState<MemberProfile | null>(null)
  const [editing, setEditing] = useState(false)
  const [profileTab, setProfileTab] = useState<ProfileTab>('master')
  const [honorCatalog, setHonorCatalog] = useState<HonorCatalogItem[]>([])
  const [honorDialog, setHonorDialog] = useState<
    { mode: 'assign' } | { mode: 'edit'; honorId: string } | { mode: 'remove'; honorId: string } | null
  >(null)
  const [honorForm, setHonorForm] = useState({ honorId: '', awardedAt: '', comment: '' })
  const [honorMenuFor, setHonorMenuFor] = useState<string | null>(null)
  const [honorDialogError, setHonorDialogError] = useState('')
  const [honorSaving, setHonorSaving] = useState(false)
  const honorMenuRef = useRef<HTMLDivElement | null>(null)
  const [availableGroups, setAvailableGroups] = useState<{ groupId: string; name: string; isActive: boolean; isMainGroup: boolean; contributionGroupId: string | null }[]>([])
  const [contributionGroups, setContributionGroups] = useState<ContributionGroup[]>([])
  const [groupToAssign, setGroupToAssign] = useState('')
  const [groupContributionToAssign, setGroupContributionToAssign] = useState('')
  const [groupValidFrom, setGroupValidFrom] = useState(today())
  const [draft, setDraft] = useState<MemberDraft>({
    memberType: 'Person',
    firstName: '',
    lastName: '',
    companyName: '',
    birthDate: '',
    gender: '',
    addressStreet: '',
    addressCity: '',
    addressPostalCode: '',
    primaryEmail: '',
    phone: '',
    mobile: '',
    entryDate: today(),
    status: 'Active',
    hasNoBankAccount: false,
    oldMemberNumber: '',
    resolveOldNumberConflict: false,
    emailConsentStatus: 'Unknown',
    automatedEmailsEnabled: false,
  })
  const [addMembershipOnCreate, setAddMembershipOnCreate] = useState(true)
  const [membershipStartDate, setMembershipStartDate] = useState(today())
  const [membershipEndDate, setMembershipEndDate] = useState('')
  const [membershipStatus, setMembershipStatus] = useState('Active')
  const [exitDate, setExitDate] = useState(today())
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')
  const [listError, setListError] = useState('')
  const [loading, setLoading] = useState(true)
  useEffect(() => {
    if (!initialMemberId || !canRead) {
      if (!initialMemberId) { setProfile(null); setEditing(false) }
      return
    }
    let active = true
    setProfile(null)
    setEditing(false)
    setProfileTab(initialRequestId ? 'access' : 'master')
    setGroupToAssign('')
    setGroupValidFrom(today())
    setHonorDialog(null)
    setHonorMenuFor(null)
    setHonorDialogError('')
    setError('')
    setNotice('')
    requestJson<MemberProfile>(`/api/members/${encodeURIComponent(initialMemberId)}`)
      .then((member) => {
        if (!active) return
        setProfile(member)
        if (canWrite) fillDraft(member)
      })
      .catch((cause: unknown) => { if (active) setError(cause instanceof Error ? cause.message : 'Mitgliederprofil konnte nicht geladen werden.') })
    return () => { active = false }
  }, [initialMemberId, initialRequestId, canRead, canWrite])

  useEffect(() => {
    if (!canRead) return
    let active = true
    requestJson<{ groupId: string; name: string }[]>('/api/member-groups')
      .then((items) => { if (active) setFilterGroups(items) })
      .catch(() => { if (active) setFilterGroups([]) })
    return () => { active = false }
  }, [canRead])

  useEffect(() => {
    if (!canRead) return
    let active = true
    requestJson<HonorCatalogItem[]>('/api/honors')
      .then((items) => { if (active) setHonorCatalog(items) })
      .catch(() => { if (active) setHonorCatalog([]) })
    requestJson<AnniversaryStages>('/api/organization/anniversary-stages')
      .then((stages) => { if (active) setAnniversaryStages(stages) })
      .catch(() => { if (active) setAnniversaryStages(null) })
    requestJson<{ allowOrganizationMembers: boolean }>('/api/members/options')
      .then((options) => { if (active) setAllowOrganizationMembers(options.allowOrganizationMembers) })
      .catch(() => { if (active) setAllowOrganizationMembers(false) })
    return () => { active = false }
  }, [canRead])
  const [saving, setSaving] = useState(false)
  const [section, setSection] = useState<MembersSection>(() => {
    const requested = new URLSearchParams(window.location.search).get('mitgliederabschnitt')
    if (requested === 'exits' || requested === 'emailLogs' || requested === 'admissions') return requested
    if (requested === 'familyGroups' && canRead && canReadAdministrationData) return requested
    if (requested === 'import' && canWrite && canPreviewDfbNet) return requested
    return 'members'
  })
  const [refreshVersion, setRefreshVersion] = useState(0)
  const latestListRequest = useRef(0)
  const preferenceSaveQueue = useRef<Promise<void>>(Promise.resolve())
  const latestPreferenceSave = useRef(0)
  const pageSelectionRef = useRef<HTMLInputElement>(null)

  const columns = preference?.visibleColumns ?? defaultPreference.visibleColumns
  const pageSize = preference?.pageSize ?? defaultPreference.pageSize
  const pageCount = Math.max(1, Math.ceil(totalCount / pageSize))
  const xmlMissingPermissions = [
    ...(canReadContacts ? [] : ['Kontakte (contacts.read)']),
    ...(canReadFinance ? [] : ['Finanzen (finance.read)']),
    ...(canReadAdministrationData ? [] : ['Administration (administration.read)']),
  ]
  const canInvite = permissions.includes('members.write') && permissions.includes('administration.write')
  const canComposeMemberEmail = permissions.includes('communications.read') && permissions.includes('communications.write')
  const activeFilterCount = statuses.length + memberTypes.length + honorFilter.length +
    (accessStatus ? 1 : 0) + (groupFilter ? 1 : 0) + (noBankAccountFilter ? 1 : 0) + (anniversaryYear ? 1 : 0)
  const anniversaryBasisLabel = anniversaryBasis === 'Birthday' ? 'Geburtstag' : anniversaryBasis === 'Membership' ? 'Mitgliedschaft' : 'Beide'
  const anniversaryYears = Array.from({ length: 61 }, (_, index) => 1995 + index)
  const selectedCount = allSelected ? Math.max(0, totalCount - excludedIds.length) : selectedIds.length
  const isMemberSelected = (memberId: string) => allSelected ? !excludedIds.includes(memberId) : selectedIds.includes(memberId)
  const allVisibleSelected = members.length > 0 && members.every((member) => isMemberSelected(member.memberId))
  const someVisibleSelected = members.some((member) => isMemberSelected(member.memberId))

  useEffect(() => {
    if (pageSelectionRef.current) pageSelectionRef.current.indeterminate = someVisibleSelected && !allVisibleSelected
  }, [allVisibleSelected, someVisibleSelected])

  useEffect(() => {
    if (!canRead) return
    let active = true
    async function loadPreference() {
      try {
        const result = await requestJson<TablePreference>('/api/members/table-preference')
        if (active) startTransition(() => setPreference(normalizePreference(result)))
      } catch (requestError) {
        if (!active) return
        setListError(requestError instanceof Error ? requestError.message : 'Tabelleneinstellungen konnten nicht geladen werden.')
        setPreference(defaultPreference)
      }
    }
    void loadPreference()
    return () => { active = false }
  }, [canRead])

  useEffect(() => {
    if (!canRead || !preference) return
    const currentPreference = preference
    let active = true
    const requestId = ++latestListRequest.current
    async function loadMembers() {
      try {
        const query = new URLSearchParams({
          Page: String(page),
          PageSize: String(currentPreference.pageSize),
          SortField: currentPreference.sortField,
          SortDirection: currentPreference.sortDirection,
        })
        addQueryValues(query, 'VisibleColumns', currentPreference.visibleColumns)
        addQueryValues(query, 'Status', section === 'exits' ? ['Former'] : statuses)
        addQueryValues(query, 'MemberType', memberTypes)
        if (accessStatus) query.set('AccessStatus', accessStatus)
        if (groupFilter) query.set('GroupId', groupFilter)
        addQueryValues(query, 'HonorIds', honorFilter)
        if (noBankAccountFilter) query.set('HasNoBankAccount', 'true')
        if (anniversaryYear) {
          query.set('AnniversaryYear', anniversaryYear)
          query.set('AnniversaryBasis', anniversaryBasis)
        }
        if (appliedSearch.trim()) query.set('Search', appliedSearch.trim())
        const result = await requestJson<MemberResponse>(`/api/members?${query.toString()}`)
        if (!active || requestId !== latestListRequest.current) return
        setMembers(result.items)
        setTotalCount(result.totalCount)
        setListError('')
      } catch (requestError) {
        if (!active || requestId !== latestListRequest.current) return
        setListError(requestError instanceof Error ? requestError.message : 'Mitglieder konnten nicht geladen werden.')
      } finally {
        if (active && requestId === latestListRequest.current) setLoading(false)
      }
    }
    void loadMembers()
    return () => { active = false }
  }, [accessStatus, anniversaryBasis, anniversaryYear, appliedSearch, canRead, groupFilter, honorFilter, memberTypes, noBankAccountFilter, page, preference, refreshVersion, section, statuses])

  useEffect(() => {
    if (!dialog) return
    function closeOnEscape(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        setDialog(null)
        setEditing(false)
      }
    }
    document.addEventListener('keydown', closeOnEscape)
    return () => document.removeEventListener('keydown', closeOnEscape)
  }, [dialog])

  useEffect(() => {
    if (!initialMemberId || profileTab !== 'membership' || !canWrite) return
    let active = true
    Promise.all([
      requestJson<{ groupId: string; name: string; isActive: boolean; isMainGroup: boolean; contributionGroupId: string | null }[]>('/api/member-groups'),
      requestJson<ContributionGroup[]>('/api/contributions/groups'),
    ])
      .then(([groups, nextContributionGroups]) => {
        if (!active) return
        setAvailableGroups(groups.filter((group) => group.isActive && !group.isMainGroup))
        setContributionGroups(nextContributionGroups)
      })
      .catch((requestError: unknown) => {
        if (active) setError(requestError instanceof Error ? requestError.message : 'Gruppen konnten nicht geladen werden.')
      })
    return () => { active = false }
  }, [initialMemberId, profileTab, canWrite])

  useEffect(() => () => memberEmailRequest.current?.abort(), [])

  /** Erzeugt das aktuelle Filterobjekt für Auswahlaktionen. */
  function currentMemberFilter() {
    return {
      visibleColumns: preference?.visibleColumns ?? defaultPreference.visibleColumns,
      status: section === 'exits' ? ['Former'] : statuses,
      memberType: memberTypes,
      ...(accessStatus ? { accessStatus } : {}),
      ...(groupFilter ? { groupId: groupFilter } : {}),
      honorIds: honorFilter,
      ...(noBankAccountFilter ? { hasNoBankAccount: true } : {}),
      ...(anniversaryYear ? { anniversaryYear: Number(anniversaryYear), anniversaryBasis } : {}),
      search: appliedSearch.trim(),
    }
  }

  /** Übernimmt die aktuelle Auswahl als feste Empfängerliste für einen Kampagnenentwurf. */
  async function composeMemberEmail() {
    if (memberEmailRequest.current || selectedCount === 0) return
    const request = new AbortController()
    memberEmailRequest.current = request
    setPreparingMemberEmail(true)
    setError('')
    setNotice('')
    try {
      const memberIds = await requestJson<string[]>('/api/members/email-recipient-selection', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        signal: request.signal,
        body: JSON.stringify({
          filter: currentMemberFilter(),
          selectAll: allSelected,
          memberIds: allSelected ? null : selectedIds,
          excludedMemberIds: allSelected ? excludedIds : null,
        }),
      })
      if (request.signal.aborted) return
      if (memberIds.length === 0) {
        setError('Die Auswahl enthält keine verfügbaren Mitglieder mehr.')
        return
      }
      onComposeMemberEmail(memberIds)
    } catch (cause) {
      if (!request.signal.aborted) setError(cause instanceof Error ? cause.message : 'Die Mitgliederauswahl konnte nicht übernommen werden.')
    } finally {
      memberEmailRequest.current = null
      if (!request.signal.aborted) setPreparingMemberEmail(false)
    }
  }

  /** Öffnet den Exportdialog standardmäßig mit dem vollständigen XML-Export. */
  function openExport() {
    setExportFormat('xml')
    setExportConfirmed(false)
    setExportError('')
    setExporting(false)
    setDialog('export')
  }

  /** Öffnet die Vorschau der Massen-Einladung für die aktuelle Mitgliederauswahl. */
  function openInviteDialog() {
    setInviteSelection({
      filter: currentMemberFilter(),
      selectAll: allSelected,
      memberIds: allSelected ? null : [...selectedIds],
      excludedMemberIds: allSelected ? [...excludedIds] : null,
    })
    setInviteBatchId(null)
    setError('')
    setNotice('')
    setDialog('invite')
  }

  /** Öffnet die Ergebnisansicht eines bestehenden Einladungslaufs. */
  function openInvitationBatch(batchId: string) {
    setInviteSelection(null)
    setInviteBatchId(batchId)
    setError('')
    setNotice('')
    setDialog('invite')
  }

  /** Exportiert ausgewählte Mitglieder mit aktuellen Filtern als CSV oder vollständiges XML. */
  async function exportMembers() {
    if (!preference || selectedCount === 0) return false
    setExportError('')
    setExporting(true)
    try {
      const filter = currentMemberFilter()
      const selection = allSelected
        ? { selectAll: true, excludedMemberIds: excludedIds }
        : { selectAll: false, memberIds: selectedIds }
      const response = exportFormat === 'xml'
        ? await fetch('/api/members/export/xml', {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ filter, ...selection, confirmed: exportConfirmed }),
          })
        : await fetch('/api/members/export', {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
              filter,
              ...selection, fields: [...preference.visibleColumns, ...exportFields],
            }),
          })
      if (!response.ok) throw new Error(await readError(response))
      const url = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = url
      link.download = exportFormat === 'xml' ? 'mitglieder.xml' : 'mitglieder.csv'
      link.click()
      URL.revokeObjectURL(url)
      return true
    } catch (cause) {
      setExportError(cause instanceof Error ? cause.message : 'Der Export konnte nicht erstellt werden.')
      return false
    } finally {
      setExporting(false)
    }
  }

  async function savePreference(next: TablePreference) {
    setPreference(next)
    const saveId = ++latestPreferenceSave.current
    const save = preferenceSaveQueue.current.then(async () => {
      try {
        const saved = await requestJson<TablePreference>('/api/members/table-preference', {
          method: 'PUT',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(next),
        })
        if (saveId === latestPreferenceSave.current) setPreference(normalizePreference(saved))
      } catch (requestError) {
        setError(requestError instanceof Error ? requestError.message : 'Tabelleneinstellungen konnten nicht gespeichert werden.')
      }
    })
    preferenceSaveQueue.current = save
    await save
  }

  useEffect(() => {
    if (createOnOpen && canWrite && canRead) openCreate()
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [createOnOpen, canWrite, canRead])

  function openCreate() {
    setDraft({
      memberType: 'Person',
      firstName: '',
      lastName: '',
      companyName: '',
      birthDate: '',
      gender: '',
      addressStreet: '',
      addressCity: '',
      addressPostalCode: '',
      primaryEmail: '',
      phone: '',
      mobile: '',
      entryDate: today(),
      status: 'Active',
      hasNoBankAccount: false,
      oldMemberNumber: '',
      resolveOldNumberConflict: false,
      emailConsentStatus: 'Unknown',
      automatedEmailsEnabled: false,
    })
    setAddMembershipOnCreate(true)
    setMembershipStartDate(today())
    setMembershipEndDate('')
    setMembershipStatus('Active')
    setEditing(false)
    setDialog('create')
    setError('')
  }

  /** Öffnet das Mitgliederprofil als eigene Seite im aktuellen Tab. */
  function openProfile(memberId: string) {
    onOpenMember(memberId)
  }

  /** Überträgt die Profilwerte in den bearbeitbaren Entwurf, ohne den Bearbeitungsmodus zu öffnen. */
  function fillDraft(source: MemberProfile) {
    setDraft({
      memberType: source.memberType,
      firstName: source.firstName ?? '',
      lastName: source.lastName ?? '',
      companyName: source.companyName ?? '',
      birthDate: source.birthDate ?? '',
      gender: source.gender ?? '',
      addressStreet: source.address?.street ?? '',
      addressCity: source.address?.city ?? '',
      addressPostalCode: source.address?.postalCode ?? '',
      primaryEmail: source.primaryEmail ?? '',
      phone: source.phone ?? '',
      mobile: source.mobile ?? '',
      entryDate: source.entryDate ?? '',
      status: source.status,
      hasNoBankAccount: source.hasNoBankAccount,
      oldMemberNumber: source.oldMemberNumberFieldId ? source.customFieldValues[source.oldMemberNumberFieldId] ?? '' : '',
      resolveOldNumberConflict: false,
      emailConsentStatus: source.emailConsentStatus ?? 'Unknown',
      automatedEmailsEnabled: source.automatedEmailsEnabled ?? false,
    })
  }

  function startEditing() {
    if (!profile) return
    fillDraft(profile)
    setEditing(true)
    setError('')
  }

  async function saveMember(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSaving(true)
    setError('')
    setNotice('')
    const body = {
      memberType: draft.memberType,
      firstName: draft.memberType === 'Person' ? draft.firstName : null,
      lastName: draft.memberType === 'Person' ? draft.lastName : null,
      companyName: draft.memberType === 'Company' ? draft.companyName : null,
      birthDate: draft.memberType === 'Person' ? draft.birthDate || null : null,
      gender: draft.memberType === 'Person' ? draft.gender : null,
      address: {
        street: draft.addressStreet,
        city: draft.addressCity,
        postalCode: draft.addressPostalCode,
      },
      primaryEmail: draft.primaryEmail,
      phone: draft.phone,
      mobile: draft.mobile,
      entryDate: draft.entryDate || null,
      status: draft.status,
      hasNoBankAccount: draft.hasNoBankAccount,
      emailConsentStatus: draft.emailConsentStatus,
      automatedEmailsEnabled: draft.automatedEmailsEnabled,
      ...(profile?.oldMemberNumberFieldId ? {
        customFieldValues: { ...profile.customFieldValues, [profile.oldMemberNumberFieldId]: draft.oldMemberNumber.trim() || null },
        resolveOldNumberConflict: draft.resolveOldNumberConflict,
      } : {}),
      ...(dialog === 'create' && addMembershipOnCreate
        ? {
            memberships: [{
              startDate: membershipStartDate || null,
              endDate: membershipEndDate || null,
              status: membershipStatus,
              groupIds: [],
              feePlanId: null,
            }],
          }
        : {}),
    }
    try {
      if (dialog === 'create') {
        await requestJson<MemberProfile>('/api/members', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(body),
        })
        setNotice('Mitglied wurde angelegt.')
      } else if (profile) {
        const updated = await requestJson<MemberProfile>(`/api/members/${profile.memberId}`, {
          method: 'PATCH',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(body),
        })
        setProfile(updated)
        if (canWrite) fillDraft(updated)
        setNotice('Mitgliederprofil wurde gespeichert.')
        setEditing(false)
      }
      if (dialog === 'create') setDialog(null)
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Mitglied konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Schließt das offene Drei-Punkte-Menü bei Klick außerhalb oder Escape und führt den Fokus zurück. */
  useEffect(() => {
    if (!honorMenuFor) return
    function handlePointer(event: MouseEvent) {
      if (honorMenuRef.current && !honorMenuRef.current.contains(event.target as Node)) setHonorMenuFor(null)
    }
    function handleKey(event: KeyboardEvent) {
      if (event.key !== 'Escape') return
      const trigger = document.getElementById(`honor-menu-button-${honorMenuFor}`)
      setHonorMenuFor(null)
      trigger?.focus()
    }
    document.addEventListener('mousedown', handlePointer)
    document.addEventListener('keydown', handleKey)
    return () => {
      document.removeEventListener('mousedown', handlePointer)
      document.removeEventListener('keydown', handleKey)
    }
  }, [honorMenuFor])

  /** Schließt den offenen Ehrungsdialog per Escape, solange nicht gespeichert wird. */
  useEffect(() => {
    if (!honorDialog) return
    function handleKey(event: KeyboardEvent) {
      if (event.key === 'Escape' && !honorSaving) closeHonorDialog()
    }
    window.addEventListener('keydown', handleKey)
    return () => window.removeEventListener('keydown', handleKey)
  }, [honorDialog, honorSaving])

  /** Schließt den aktuellen Ehrungsdialog und setzt dessen Fehlermeldung zurück. */
  function closeHonorDialog() {
    setHonorDialog(null)
    setHonorDialogError('')
  }

  /** Öffnet den Dialog zum Zuweisen einer aktiven Katalog-Ehrung. */
  function openAssignHonorDialog() {
    setHonorForm({ honorId: '', awardedAt: '', comment: '' })
    setHonorDialogError('')
    setHonorDialog({ mode: 'assign' })
  }

  /** Öffnet den Bearbeiten-Dialog für Verleihdatum und Kommentar einer Zuordnung. */
  function openEditHonorDialog(honor: MemberHonor) {
    setHonorForm({ honorId: honor.honorId, awardedAt: honor.awardedAt ?? '', comment: honor.comment ?? '' })
    setHonorMenuFor(null)
    setHonorDialogError('')
    setHonorDialog({ mode: 'edit', honorId: honor.honorId })
  }

  /** Öffnet den Bestätigungsdialog zum Entfernen einer Zuordnung. */
  function openRemoveHonorDialog(honor: MemberHonor) {
    setHonorForm({ honorId: honor.honorId, awardedAt: '', comment: '' })
    setHonorMenuFor(null)
    setHonorDialogError('')
    setHonorDialog({ mode: 'remove', honorId: honor.honorId })
  }

  /** Speichert die vollständige Ehrungsliste des Mitglieds und meldet Fehler im Dialog. */
  async function persistHonors(
    next: { honorId: string; awardedAt: string | null; comment: string | null }[],
    successMessage: string,
  ) {
    if (!profile) return false
    setHonorSaving(true)
    setHonorDialogError('')
    setError('')
    setNotice('')
    try {
      const saved = await requestJson<MemberHonor[]>(`/api/members/${encodeURIComponent(profile.memberId)}/honors`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ honors: next }),
      })
      setProfile((current) => current ? { ...current, honors: saved } : current)
      setNotice(successMessage)
      setRefreshVersion((version) => version + 1)
      return true
    } catch (requestError) {
      setHonorDialogError(requestError instanceof Error ? requestError.message : 'Die Ehrungen konnten nicht gespeichert werden.')
      return false
    } finally {
      setHonorSaving(false)
    }
  }

  /** Weist dem Mitglied eine ausgewählte aktive Ehrung mit Datum und Kommentar zu. */
  async function submitAssignHonor(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!profile || !honorForm.honorId || honorSaving) return
    const selected = honorCatalog.find((honor) => honor.honorId === honorForm.honorId && honor.isActive)
    if (!selected) {
      setHonorDialogError('Die ausgewählte Ehrung ist nicht verfügbar.')
      return
    }
    if (profile.honors.some((honor) => honor.honorId === selected.honorId)) {
      setHonorDialogError('Diese Ehrung ist dem Mitglied bereits zugeordnet.')
      return
    }
    const next = [
      ...profile.honors.map((honor) => ({
        honorId: honor.honorId, awardedAt: honor.awardedAt, comment: honor.comment,
      })),
      {
        honorId: honorForm.honorId,
        awardedAt: honorForm.awardedAt || null,
        comment: honorForm.comment.trim() || null,
      },
    ]
    if (await persistHonors(next, 'Die Ehrung wurde zugewiesen.')) closeHonorDialog()
  }

  /** Speichert geändertes Verleihdatum und geänderten Kommentar einer Zuordnung. */
  async function submitEditHonor(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!profile || honorSaving) return
    const next = profile.honors.map((honor) => honor.honorId === honorForm.honorId
      ? {
          honorId: honor.honorId,
          awardedAt: honorForm.awardedAt || null,
          comment: honorForm.comment.trim() || null,
        }
      : { honorId: honor.honorId, awardedAt: honor.awardedAt, comment: honor.comment })
    if (await persistHonors(next, 'Die Ehrung wurde gespeichert.')) closeHonorDialog()
  }

  /** Entfernt die bestätigte Zuordnung unmittelbar aus der Ehrungsliste des Mitglieds. */
  async function confirmRemoveHonor() {
    if (!profile || honorSaving) return
    const next = profile.honors
      .filter((honor) => honor.honorId !== honorForm.honorId)
      .map((honor) => ({ honorId: honor.honorId, awardedAt: honor.awardedAt, comment: honor.comment }))
    if (await persistHonors(next, 'Die Ehrung wurde entfernt.')) closeHonorDialog()
  }

  /** Ordnet das angezeigte Mitglied einer ausgewählten Gruppe zu und aktualisiert das Profil. */
  async function addGroupAssignment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!profile || !groupToAssign || !groupValidFrom) return
    setSaving(true)
    setError('')
    setNotice('')
    try {
      await requestJson<unknown>(`/api/member-groups/${encodeURIComponent(groupToAssign)}/members`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          memberId: profile.memberId,
          validFrom: groupValidFrom,
          contributionGroupId: groupContributionToAssign || null,
        }),
      })
      setProfile(await requestJson<MemberProfile>(`/api/members/${profile.memberId}`))
      setGroupToAssign('')
      setGroupContributionToAssign('')
      setNotice('Gruppe wurde zugeordnet.')
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Gruppe konnte nicht zugeordnet werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Ändert die Beitragsgruppe des angezeigten Mitglieds für den Hauptverein oder eine Gruppe. */
  async function changeGroupContribution(groupId: string, contributionGroupId: string) {
    if (!profile) return
    setSaving(true)
    setError('')
    setNotice('')
    try {
      await requestJson<unknown>(
        `/api/member-groups/${encodeURIComponent(groupId)}/members/${encodeURIComponent(profile.memberId)}/contribution`,
        {
          method: 'PUT',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ contributionGroupId: contributionGroupId || null }),
        },
      )
      setProfile(await requestJson<MemberProfile>(`/api/members/${profile.memberId}`))
      setNotice('Die Beitragsgruppe wurde gespeichert.')
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Die Beitragsgruppe konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Rendert alle auswählbaren Beitragsgruppen passenden Geltungsbereichs und erhält eine bisherige Auswahl. */
  function renderContributionOptions(currentId: string | null, currentName: string | null, scope: 'Main' | 'Group') {
    const matching = contributionGroups.filter((group) => group.scope === scope)
    return <>
      {currentId && !matching.some((group) => group.contributionGroupId === currentId) && (
        <option value={currentId}>{currentName ?? 'Bisherige Beitragsgruppe'}</option>
      )}
      {matching.map((group) => (
        <option key={group.contributionGroupId} value={group.contributionGroupId}>{group.name}</option>
      ))}
    </>
  }

  async function addMembership(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!profile) return
    setSaving(true)
    setError('')
    setNotice('')
    try {
      await requestJson<Membership>(`/api/members/${profile.memberId}/memberships`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          startDate: membershipStartDate || null,
          endDate: membershipEndDate || null,
          status: membershipStatus,
          groupIds: [],
          feePlanId: null,
        }),
      })
      setProfile(await requestJson<MemberProfile>(`/api/members/${profile.memberId}`))
      setMembershipEndDate('')
      setNotice('Mitgliedschaft wurde gespeichert.')
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Mitgliedschaft konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  async function submitExit(memberIds: string[]) {
    const returnToProfile = Boolean(initialMemberId)
    setSaving(true)
    setError('')
    setNotice('')
    try {
      const result = await requestJson<BulkExitResponse>('/api/members/bulk-exit', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ memberIds, endDate: exitDate }),
      })
      const failedItems = result.items.filter((item) => !item.succeeded)
      setNotice(`${result.successCount} von ${result.totalCount} Austritten gespeichert.`)
      if (failedItems.length > 0) {
        setError(failedItems.map((item) => {
          const member = members.find((candidate) => candidate.memberId === item.memberId)
          return `${member ? displayName(member) : 'Mitglied'}: ${item.error}`
        }).join(' '))
      }
      clearSelection()
      setDialog(null)
      if (returnToProfile && profile) setProfile(await requestJson<MemberProfile>(`/api/members/${profile.memberId}`))
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Austritte konnten nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Löscht das bestätigte Mitglied endgültig und aktualisiert die Mitgliederliste. */
  async function deleteMember() {
    if (!profile) return
    setSaving(true)
    setError('')
    setNotice('')
    try {
      const response = await fetch(`/api/recycle-bin/Member/${encodeURIComponent(profile.memberId)}`, {
        method: 'DELETE', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmed: true }),
      })
      if (!response.ok) throw new Error(await readError(response))
      setSelectedIds((current) => current.filter((id) => id !== profile.memberId))
      setProfile(null)
      setDialog(null)
      setNotice('Das Mitglied wurde endgültig gelöscht.')
      onCloseMember()
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Das Mitglied konnte nicht gelöscht werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Löscht die bestätigte Auswahl endgültig und lässt fehlgeschlagene Einträge ausgewählt. */
  async function deleteSelectedMembers() {
    const memberIds = [...selectedIds]
    setSaving(true)
    setError('')
    setNotice('')
    try {
      const response = await fetch('/api/recycle-bin/Member/bulk', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ memberIds, confirmed: true }),
      })
      if (!response.ok) throw new Error(await readError(response))
      const result = await response.json() as BulkMemberDeleteResponse
      const failedItems = result.items.filter((item) => !item.succeeded)
      setSelectedIds(failedItems.map((item) => item.memberId))
      if (failedItems.length > 0) {
        setError(failedItems.map((item) => {
          const member = members.find((candidate) => candidate.memberId === item.memberId)
          return `${member ? displayName(member) : 'Ausgewähltes Mitglied'}: ${item.error ?? 'Löschen nicht möglich.'}`
        }).join(' '))
      }
      setNotice(`${result.successCount} von ${result.totalCount} Mitgliedern wurden endgültig gelöscht.`)
      setDialog(null)
      setRefreshVersion((version) => version + 1)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Die ausgewählten Mitglieder konnten nicht gelöscht werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Hebt die gesamte Auswahl einschließlich der Alle-Auswahl und Ausschlüsse auf. */
  function clearSelection() {
    setSelectedIds([])
    setAllSelected(false)
    setExcludedIds([])
  }

  /** Wählt alle Mitglieder der aktuellen gefilterten Ergebnismenge unabhängig von der Seite aus. */
  function selectAllMembers() {
    if (totalCount === 0) return
    setSelectedIds([])
    setAllSelected(true)
    setExcludedIds([])
  }

  /** Schaltet die Auswahl eines einzelnen Mitglieds um und berücksichtigt dabei die Alle-Auswahl. */
  function toggleSelected(memberId: string) {
    if (allSelected) {
      setExcludedIds((current) => current.includes(memberId)
        ? current.filter((id) => id !== memberId)
        : [...current, memberId])
      return
    }
    setSelectedIds((current) => current.includes(memberId)
      ? current.filter((id) => id !== memberId)
      : [...current, memberId])
  }

  /** Wählt alle sichtbaren Mitglieder der aktuellen Seite aus oder hebt deren Auswahl auf. */
  function togglePageSelection() {
    const pageIds = members.map((member) => member.memberId)
    if (allSelected) {
      setExcludedIds((current) => {
        const next = new Set(current)
        if (allVisibleSelected) pageIds.forEach((id) => next.add(id))
        else pageIds.forEach((id) => next.delete(id))
        return [...next]
      })
      return
    }
    setSelectedIds((current) => {
      const next = new Set(current)
      if (allVisibleSelected) pageIds.forEach((id) => next.delete(id))
      else pageIds.forEach((id) => next.add(id))
      return [...next]
    })
  }

  async function sortBy(field: string) {
    if (!preference) return
    const direction = preference.sortField === field && preference.sortDirection === 'asc' ? 'desc' : 'asc'
    setPage(1)
    await savePreference({ ...preference, sortField: field, sortDirection: direction })
  }

  function changeVisibleColumn(field: string, checked: boolean) {
    if (!preference) return
    const visibleColumns = checked
      ? [...preference.visibleColumns, field]
      : preference.visibleColumns.filter((column) => column !== field)
    if (visibleColumns.length === 0) return
    const sortField = visibleColumns.includes(preference.sortField) ? preference.sortField : visibleColumns[0]
    void savePreference({
      ...preference,
      visibleColumns,
      sortField,
      frozenColumn: preference.frozenColumn && visibleColumns.includes(preference.frozenColumn)
        ? preference.frozenColumn
        : null,
    })
  }

  function toggleFilter(current: string[], value: string, setter: (next: string[]) => void) {
    setPage(1)
    clearSelection()
    setter(current.includes(value) ? current.filter((item) => item !== value) : [...current, value])
  }

  /** Wechselt den Mitgliederbereich und setzt Auswahl, Seitennummer und URL-Abschnitt zurück. */
  function changeSection(next: MembersSection) {
    if (initialMemberId) onCloseMember()
    setPage(1)
    clearSelection()
    setSection(next)
    const url = new URL(window.location.href)
    if (next === 'members') url.searchParams.delete('mitgliederabschnitt')
    else url.searchParams.set('mitgliederabschnitt', next)
    window.history.replaceState(null, '', `${url.pathname}${url.search}${url.hash}`)
  }

  const profileTabs: { id: ProfileTab; label: string }[] = [
    { id: 'master', label: 'Stammdaten' },
    { id: 'membership', label: 'Mitgliedschaft' },
    { id: 'honors', label: 'Ehrungen' },
    ...(canReadFinance ? [{ id: 'payments' as const, label: 'Zahlungen/Forderungen' }] : []),
    ...(canPreviewDfbNet ? [{ id: 'finance' as const, label: 'Finanzen' }] : []),
    { id: 'access', label: 'Zugang' },
  ]

  /** Wechselt mit den Pfeiltasten zwischen den Profilbereichen und hält den Fokus auf dem Tab. */
  function moveProfileTab(event: ReactKeyboardEvent<HTMLButtonElement>, index: number) {
    if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return
    event.preventDefault()
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? profileTabs.length - 1
      : (index + (event.key === 'ArrowRight' ? 1 : -1) + profileTabs.length) % profileTabs.length
    setProfileTab(profileTabs[next].id)
    const tab = event.currentTarget.parentElement?.children[next]
    if (tab instanceof HTMLElement) tab.focus()
  }

  /** Rendert das Mitgliedsformular für die Anlage oder eingebettet im Stammdaten-Tab. */
  function renderMemberForm(embedded: boolean) {
    return <form className={embedded ? 'dt-form member-form' : 'dt-modal__body dt-form'} onSubmit={(event) => void saveMember(event)}>
      {(allowOrganizationMembers || draft.memberType === 'Company') && <label className="dt-field">
        <span className="dt-field__label">Mitgliedstyp</span>
        <select className="dt-input" value={draft.memberType} onChange={(event) => setDraft({ ...draft, memberType: event.target.value as MemberDraft['memberType'] })}>
          <option value="Person">Person</option>
          <option value="Company">Organisation</option>
        </select>
      </label>}
      {draft.memberType === 'Person' ? (
        <>
          <label className="dt-field"><span className="dt-field__label">Vorname</span><input className="dt-input" aria-label="Vorname" required maxLength={100} value={draft.firstName} onChange={(event) => setDraft({ ...draft, firstName: event.target.value })} /></label>
          <label className="dt-field"><span className="dt-field__label">Nachname</span><input className="dt-input" aria-label="Nachname" required maxLength={100} value={draft.lastName} onChange={(event) => setDraft({ ...draft, lastName: event.target.value })} /></label>
          <label className="dt-field"><span className="dt-field__label">Geburtsdatum</span><input className="dt-input" aria-label="Geburtsdatum" type="date" required value={draft.birthDate} onChange={(event) => setDraft({ ...draft, birthDate: event.target.value })} /></label>
          <label className="dt-field"><span className="dt-field__label">Geschlecht</span><select className="dt-input" aria-label="Geschlecht" value={draft.gender} onChange={(event) => setDraft({ ...draft, gender: event.target.value })}><option value="">Keine Angabe</option><option value="w">Weiblich</option><option value="m">Männlich</option><option value="d">Divers</option></select></label>
        </>
      ) : (
        <label className="dt-field"><span className="dt-field__label">Verein / Firma</span><input className="dt-input" aria-label="Verein / Firma" required maxLength={200} value={draft.companyName} onChange={(event) => setDraft({ ...draft, companyName: event.target.value })} /></label>
      )}
      <label className="dt-field"><span className="dt-field__label">Straße</span><input className="dt-input" aria-label="Straße" required value={draft.addressStreet} onChange={(event) => setDraft({ ...draft, addressStreet: event.target.value })} /></label>
      <label className="dt-field"><span className="dt-field__label">Ort</span><input className="dt-input" aria-label="Ort" required value={draft.addressCity} onChange={(event) => setDraft({ ...draft, addressCity: event.target.value })} /></label>
      <label className="dt-field"><span className="dt-field__label">Postleitzahl</span><input className="dt-input" aria-label="Postleitzahl" required value={draft.addressPostalCode} onChange={(event) => setDraft({ ...draft, addressPostalCode: event.target.value })} /></label>
      <label className="dt-field"><span className="dt-field__label">E-Mail-Adresse</span><input className="dt-input" type="email" maxLength={320} value={draft.primaryEmail} onChange={(event) => setDraft({ ...draft, primaryEmail: event.target.value })} /></label>
      <label className="dt-field"><span className="dt-field__label">Telefon</span><input className="dt-input" type="tel" maxLength={100} value={draft.phone} onChange={(event) => setDraft({ ...draft, phone: event.target.value })} /></label>
      <label className="dt-field"><span className="dt-field__label">Mobil</span><input className="dt-input" type="tel" maxLength={100} value={draft.mobile} onChange={(event) => setDraft({ ...draft, mobile: event.target.value })} /></label>
      {profile?.oldMemberNumberFieldId && <label className="dt-field"><span className="dt-field__label">Alte Mitgliedsnummer</span><input className="dt-input" value={draft.oldMemberNumber} onChange={(event) => setDraft({ ...draft, oldMemberNumber: event.target.value })} /></label>}
      {profile?.oldMemberNumberConflict && profile.oldMemberNumberFieldId && <label className="dt-check"><input type="checkbox" checked={draft.resolveOldNumberConflict} onChange={(event) => setDraft({ ...draft, resolveOldNumberConflict: event.target.checked })} />Migrationskonflikt nach Prüfung als geklärt markieren</label>}
      <label className="dt-field"><span className="dt-field__label">Eintrittsdatum</span><input className="dt-input" type="date" value={draft.entryDate} onChange={(event) => setDraft({ ...draft, entryDate: event.target.value })} /></label>
      <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-input" value={draft.status} onChange={(event) => setDraft({ ...draft, status: event.target.value })}><option value="Active">Aktiv</option><option value="Former">Ausgetreten</option></select></label>
      <label className="dt-check"><input type="checkbox" checked={draft.hasNoBankAccount} onChange={(event) => setDraft({ ...draft, hasNoBankAccount: event.target.checked })} />Keine Bankverbindung</label>
      <label className="dt-field"><span className="dt-field__label">E-Mail-Einwilligung</span><select className="dt-input" value={draft.emailConsentStatus} onChange={(event) => setDraft({ ...draft, emailConsentStatus: event.target.value })}><option value="Unknown">Unbekannt</option><option value="Granted">Zugestimmt</option><option value="Revoked">Widerrufen</option></select></label>
      <label className="dt-check"><input type="checkbox" checked={draft.automatedEmailsEnabled} onChange={(event) => setDraft({ ...draft, automatedEmailsEnabled: event.target.checked })} />Automatisierte Anlassnachrichten erhalten</label>
      {dialog === 'create' && (
        <>
          <label className="dt-check"><input type="checkbox" checked={addMembershipOnCreate} onChange={(event) => setAddMembershipOnCreate(event.target.checked)} />Mitgliedschaft gleich anlegen</label>
          {addMembershipOnCreate && (
            <>
              <label className="dt-field"><span className="dt-field__label">Beginn der Mitgliedschaft</span><input className="dt-input" aria-label="Beginn der Mitgliedschaft" type="date" required value={membershipStartDate} onChange={(event) => setMembershipStartDate(event.target.value)} /></label>
              <label className="dt-field"><span className="dt-field__label">Ende der Mitgliedschaft</span><input className="dt-input" aria-label="Ende der Mitgliedschaft" type="date" value={membershipEndDate} onChange={(event) => setMembershipEndDate(event.target.value)} /></label>
            </>
          )}
        </>
      )}
      <div className="dt-modal__foot">
        <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { if (embedded && profile) { fillDraft(profile); setEditing(false); setError('') } else { setDialog(null); setEditing(false) } }}>Abbrechen</button>
        <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{saving ? 'Speichern läuft' : dialog === 'create' ? 'Mitglied speichern' : 'Änderungen speichern'}</button>
      </div>
    </form>
  }

  /** Rendert einen Mitgliedsnamen als Link auf das Mitgliederprofil; Strg-Klick oder mittlere Maustaste öffnen einen neuen Tab. */
  function renderMemberProfileLink(memberId: string, name: string) {
    return <a
      className="member-link"
      href={memberProfileHref(memberId)}
      title="Profil öffnen (Strg-Klick oder mittlere Maustaste für neuen Tab)"
      onClick={(event) => {
        if (event.button === 0 && !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey) {
          event.preventDefault()
          openProfile(memberId)
        }
      }}
    >{name}</a>
  }

  /** Rendert das Mitgliederprofil als eigene Seite mit Tabs und Aktionen. */
  function renderProfilePage() {
    if (!profile) return null
    return <section className="dt-card member-profile-page" aria-label="Mitgliederprofil">
      {error && <p className="dt-error member-profile-message" role="alert">{error}</p>}
      {notice && <p className="dt-success member-profile-message" role="status">{notice}</p>}
      <div className="profile-tabs" role="tablist" aria-label="Mitgliederdaten">
                        {profileTabs.map((tab, index) => <button
                          key={tab.id}
                          id={`profile-tab-${tab.id}`}
                          className="profile-tab"
                          type="button"
                          role="tab"
                          aria-selected={profileTab === tab.id}
                          aria-controls={`profile-panel-${tab.id}`}
                          tabIndex={profileTab === tab.id ? 0 : -1}
                          onClick={() => setProfileTab(tab.id)}
                          onKeyDown={(event) => moveProfileTab(event, index)}
                        >{tab.label}</button>)}
                      </div>
                      <div className="dt-modal__body profile-panel" role="tabpanel" id={`profile-panel-${profileTab}`} aria-labelledby={`profile-tab-${profileTab}`} tabIndex={0}>
                        {profileTab === 'master' && (editing ? renderMemberForm(true) : (
                          <section className="profile-section profile-section--first">
                            <h3>Stammdaten</h3>
                            <dl className="member-profile-summary">
                              <div><dt>Mitgliedsnummer</dt><dd>{profile.memberNumber ?? '–'}</dd></div>
                              {profile.oldMemberNumberFieldId && <div><dt>Alte Mitgliedsnummer</dt><dd>{profile.customFieldValues[profile.oldMemberNumberFieldId] || '–'}</dd></div>}
                              <div><dt>E-Mail</dt><dd>{profile.primaryEmail || '–'}</dd></div>
                              <div><dt>Telefon</dt><dd>{profile.phone || '–'}</dd></div>
                              <div><dt>Mobil</dt><dd>{profile.mobile || '–'}</dd></div>
                              {profile.memberType === 'Person' && <div><dt>Geburtsdatum</dt><dd>{displayDate(profile.birthDate)}</dd></div>}
                              {profile.memberType === 'Person' && <div><dt>Geschlecht</dt><dd>{profile.gender === 'w' ? 'Weiblich' : profile.gender === 'm' ? 'Männlich' : profile.gender === 'd' ? 'Divers' : 'Keine Angabe'}</dd></div>}
                              <div><dt>Adresse</dt><dd>{profile.address ? `${profile.address.street}, ${profile.address.postalCode} ${profile.address.city}` : '–'}</dd></div>
                              <div><dt>Status</dt><dd>{profile.status === 'Active' ? 'Aktiv' : profile.status === 'Former' ? 'Ausgetreten' : profile.status}</dd></div>
                              <div><dt>Bankverbindung</dt><dd>{profile.hasNoBankAccount ? 'Keine Bankverbindung' : 'Bankverbindung vorhanden'}</dd></div>
                              <div><dt>E-Mail-Einwilligung</dt><dd>{profile.emailConsentStatus === 'Granted' ? 'Zugestimmt' : profile.emailConsentStatus === 'Revoked' ? 'Widerrufen' : 'Unbekannt'}</dd></div>
                              <div><dt>Automatisierte Nachrichten</dt><dd>{profile.automatedEmailsEnabled ? 'Aktiviert' : 'Deaktiviert'}</dd></div>
                              <div><dt>Eintritt</dt><dd>{displayDate(profile.entryDate)}</dd></div>
                              <div><dt>Austritt</dt><dd>{displayDate(profile.exitDate)}</dd></div>
                              <div><dt>Zahlendes Mitglied</dt><dd>{profile.payerMemberId && profile.payerMemberName ? renderMemberProfileLink(profile.payerMemberId, profile.payerMemberName) : profile.externalPayerName ? `${profile.externalPayerName} (extern)` : 'Selbstzahlung'}</dd></div>
                              <div><dt>Zahlt für andere Mitglieder</dt><dd>{profile.paysForOthers ? (profile.paidForMembers.length > 0 ? profile.paidForMembers.map((item, index) => <span key={item.memberId}>{index > 0 && ', '}{renderMemberProfileLink(item.memberId, item.name)}</span>) : 'Ja') : 'Nein'}</dd></div>
                            </dl>
                            {canWrite && <MemberPayerEditor key={profile.memberId} member={profile} onSaved={(payerMemberId, payerMemberName) => {
                              setProfile((current) => current?.memberId === profile.memberId
                                ? { ...current, payerMemberId, payerMemberName, externalPayerId: null, externalPayerName: null }
                                : current)
                              setRefreshVersion((version) => version + 1)
                            }} />}
                            {profile.oldMemberNumberConflict && <p className="dt-error">Für die alte Mitgliedsnummer besteht ein offener Migrationskonflikt. Prüfen Sie die Details unter Datenqualität.</p>}
                          </section>
                        ))}
                        {profileTab === 'membership' && <section className="profile-section profile-section--first">
                          <h3>Mitgliedschaft im Hauptverein</h3>
                          {profile.mainMembership
                            ? <dl className="profile-details">
                                <div><dt>Beginn</dt><dd>{displayDate(profile.mainMembership.validFrom)}</dd></div>
                                <div><dt>Ende</dt><dd>{displayDate(profile.mainMembership.validUntil)}</dd></div>
                                <div className="profile-details__contribution"><dt>Beitragsgruppe</dt><dd>
                                  {canWrite && profile.mainMembership.groupId
                                    ? <select className="dt-input member-contribution-select" aria-label="Beitragsgruppe Hauptverein" disabled={saving} value={profile.mainMembership.contributionGroupId ?? ''} onChange={(event) => void changeGroupContribution(profile.mainMembership!.groupId!, event.target.value)}>
                                        <option value="">Keine Beitragsgruppe</option>
                                        {renderContributionOptions(profile.mainMembership.contributionGroupId, profile.mainMembership.contributionGroupName, 'Main')}
                                      </select>
                                    : profile.mainMembership.contributionGroupName || '–'}
                                </dd></div>
                              </dl>
                            : <p className="profile-section__text">Es besteht keine Zugehörigkeit zum Hauptverein.</p>}
                          <p className="profile-section__text">Die Zugehörigkeit zum Hauptverein entsteht mit dem Eintrittsdatum und endet mit dem Austritt.</p>
                          <h3>Gruppen</h3>
                          {profile.groups.length === 0
                            ? <p className="profile-section__text">Keine weiteren Gruppen zugeordnet.</p>
                            : <ul className="membership-history">{profile.groups.map((group) => (
                                <li key={group.groupId} className="membership-history__group">
                                  <span className="dt-cell-strong">{group.name}</span>
                                  <span className="dt-muted">{group.validFrom || group.validUntil
                                    ? `${group.validFrom ? `ab ${displayDate(group.validFrom)}` : ''}${group.validUntil ? ` bis ${displayDate(group.validUntil)}` : ''}`
                                    : 'Ohne Zeitraum'}</span>
                                  {canWrite
                                    ? <select className="dt-input member-contribution-select" aria-label={`Beitragsgruppe ${group.name}`} disabled={saving} value={group.contributionGroupId ?? ''} onChange={(event) => void changeGroupContribution(group.groupId, event.target.value)}>
                                        <option value="">Keine Beitragsgruppe</option>
                                        {renderContributionOptions(group.contributionGroupId, group.contributionGroupName, 'Group')}
                                      </select>
                                    : <span>{group.contributionGroupName || '–'}</span>}
                                </li>
                              ))}</ul>}
                          {canWrite && <form className="member-inline-form" onSubmit={(event) => void addGroupAssignment(event)}>
                            <h3>Gruppe zuordnen</h3>
                            <label className="dt-field"><span className="dt-field__label">Gruppe</span>
                              <select className="dt-input" aria-label="Gruppe auswählen" value={groupToAssign} onChange={(event) => { setGroupToAssign(event.target.value); const mandatory = contributionGroups.find((group) => group.groupId === event.target.value && group.scope === 'Group' && group.isMandatory); setGroupContributionToAssign(mandatory?.contributionGroupId ?? '') }} required>
                                <option value="">Gruppe auswählen</option>
                                {availableGroups.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}
                              </select>
                            </label>
                            <label className="dt-field"><span className="dt-field__label">Gültig ab</span><input className="dt-input" aria-label="Gültig ab" type="date" required value={groupValidFrom} onChange={(event) => setGroupValidFrom(event.target.value)} /></label>
                            <label className="dt-field"><span className="dt-field__label">Beitragsgruppe</span>
                              <select className="dt-input" aria-label="Beitragsgruppe für Gruppe" value={groupContributionToAssign} onChange={(event) => setGroupContributionToAssign(event.target.value)}>
                                <option value="">Keine Beitragsgruppe</option>
                                {contributionGroups.filter((group) => group.scope === 'Group').map((group) => <option key={group.contributionGroupId} value={group.contributionGroupId}>{group.name}</option>)}
                              </select>
                            </label>
                            <button className="dt-btn dt-btn--primary" type="submit" disabled={saving || !groupToAssign || !groupValidFrom}>Gruppe zuordnen</button>
                          </form>}
                          <h3>Mitgliedschaftshistorie</h3>
                          {profile.memberships.length === 0
                            ? <p className="profile-section__text">Für dieses Mitglied sind keine Mitgliedschaften erfasst.</p>
                            : <ul className="membership-history">{profile.memberships.map((membership) => (
                                <li key={membership.membershipId}>
                                  <span>{displayDate(membership.startDate)} bis {displayDate(membership.endDate)}</span>
                                  <span className={`dt-badge ${membership.status === 'Active' ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{membership.status === 'Active' ? 'Aktiv' : membership.status === 'Ended' ? 'Beendet' : membership.status}</span>
                                </li>
                              ))}</ul>}
                          {canWrite && profile.status !== 'Active' && !profile.memberships.some((membership) => membership.status === 'Active') && <form className="member-inline-form" onSubmit={(event) => void addMembership(event)}>
                            <h3>Mitgliedschaft hinzufügen</h3>
                            <label className="dt-field"><span className="dt-field__label">Beginn</span><input className="dt-input" aria-label="Beginn der Mitgliedschaft" type="date" required value={membershipStartDate} onChange={(event) => setMembershipStartDate(event.target.value)} /></label>
                            <label className="dt-field"><span className="dt-field__label">Ende</span><input className="dt-input" aria-label="Ende der Mitgliedschaft" type="date" value={membershipEndDate} onChange={(event) => setMembershipEndDate(event.target.value)} /></label>
                            <label className="dt-field"><span className="dt-field__label">Status</span><select className="dt-input" aria-label="Status der Mitgliedschaft" value={membershipStatus} onChange={(event) => setMembershipStatus(event.target.value)}><option value="Active">Aktiv</option><option value="Ended">Beendet</option></select></label>
                            <button className="dt-btn dt-btn--secondary" type="submit" disabled={saving}>Mitgliedschaft speichern</button>
                          </form>}
                          {canWrite && profile.status === 'Active' && (
                            <div className="member-exit-action">
                              <label className="dt-field"><span className="dt-field__label">Austrittsdatum</span><input className="dt-input" aria-label="Austrittsdatum" type="date" value={exitDate} onChange={(event) => setExitDate(event.target.value)} /></label>
                              <button className="dt-btn dt-btn--danger" type="button" disabled={saving || !exitDate} onClick={() => void submitExit([profile.memberId])}>Austritt erfassen</button>
                            </div>
                          )}
                        </section>}
                        {profileTab === 'honors' && <section className="profile-section profile-section--first">
                          <div className="profile-section__head">
                            <h3>Ehrungen</h3>
                            {canWrite && <button className="dt-btn dt-btn--primary" type="button" onClick={openAssignHonorDialog}>Ehrung zuweisen</button>}
                          </div>
                          {profile.honors.length === 0
                            ? <p className="profile-section__text">Für dieses Mitglied sind keine Ehrungen erfasst.</p>
                            : <ul className="honor-list">{profile.honors.map((honor) => (
                                <li key={honor.honorId} className="honor-row">
                                  <div className="honor-row__main">
                                    <div className="honor-row__head">
                                      <span className="honor-row__name">{honor.name}</span>
                                      <span className={`dt-badge ${honor.isActive ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{honor.isActive ? 'Aktiv' : 'Deaktiviert'}</span>
                                    </div>
                                    {honor.description && <p className="honor-row__description">{honor.description}</p>}
                                    <div className="honor-row__meta">
                                      <span>{honor.awardedAt ? `Verliehen am ${displayDate(honor.awardedAt)}` : 'Ohne Verleihdatum'}</span>
                                      {honor.feeExemptionScope !== 'None' && <span>{honor.feeExemptionScope === 'Main' ? 'Beitragsbefreiung Hauptverein' : 'Beitragsbefreiung alle Beiträge'}</span>}
                                    </div>
                                    {honor.comment && <div className="honor-row__comment">
                                      <p className="honor-row__comment-label">Interner Kommentar · nicht im Mitgliederbereich sichtbar</p>
                                      <p className="honor-row__comment-text">{honor.comment}</p>
                                    </div>}
                                  </div>
                                  {canWrite && <div className="honor-menu" ref={honorMenuFor === honor.honorId ? honorMenuRef : undefined}>
                                    <button
                                      id={`honor-menu-button-${honor.honorId}`}
                                      className={`dt-iconbtn${honorMenuFor === honor.honorId ? ' is-open' : ''}`}
                                      type="button"
                                      aria-label={`Aktionen für Ehrung ${honor.name}`}
                                      aria-haspopup="menu"
                                      aria-expanded={honorMenuFor === honor.honorId}
                                      onClick={() => setHonorMenuFor((current) => current === honor.honorId ? null : honor.honorId)}
                                    ><NavigationIcon name="more" /></button>
                                    {honorMenuFor === honor.honorId && <div className="honor-menu__list" role="menu">
                                      <button className="honor-menu__item" type="button" role="menuitem" onClick={() => openEditHonorDialog(honor)}>Bearbeiten</button>
                                      <button className="honor-menu__item honor-menu__item--danger" type="button" role="menuitem" onClick={() => openRemoveHonorDialog(honor)}>Entfernen</button>
                                    </div>}
                                  </div>}
                                </li>
                              ))}</ul>}
                        </section>}
                        {profileTab === 'payments' && canReadFinance && (
                          <section className="profile-section profile-section--first">
                            <h3>Zahlungen und Stornierungen</h3>
                            {(profile.paymentHistory?.payments ?? []).length === 0
                              ? <p className="profile-section__text">Für dieses Mitglied sind keine SEPA-Abbuchungen oder Stornierungen erfasst.</p>
                              : <div className="dt-table-scroll">
                                  <table className="dt-table">
                                    <thead>
                                      <tr><th>Datum</th><th>Art</th><th>Jahr</th><th>Bereich</th><th>Beitragsgruppe / Kurs</th><th>Betrag</th><th>Grund</th></tr>
                                    </thead>
                                    <tbody>
                                      {(profile.paymentHistory?.payments ?? []).map((payment) => (
                                        <tr key={payment.contributionClaimEventId}>
                                          <td>{displayDateTime(payment.occurredAt)}</td>
                                          <td>{payment.kind === 'Return' ? 'Stornierung' : 'Abbuchung'}</td>
                                          <td>{payment.contributionYear}</td>
                                          <td>{payment.groupName ?? '–'}</td>
                                          <td>{payment.source === 'Course' ? payment.contributionGroupName : payment.contributionGroupName}</td>
                                          <td>{displayMoney(payment.kind === 'Return' ? -payment.amount : payment.amount, payment.currency)}</td>
                                          <td>{payment.kind === 'Return' ? payment.reason || '–' : 'SEPA-Einzug'}</td>
                                        </tr>
                                      ))}
                                    </tbody>
                                  </table>
                                </div>}
                            <h3>Forderungen</h3>
                            {(profile.paymentHistory?.claims ?? []).length === 0
                              ? <p className="profile-section__text">Für dieses Mitglied sind keine Beitragsforderungen erfasst.</p>
                              : <div className="dt-table-scroll">
                                  <table className="dt-table">
                                    <thead>
                                      <tr><th>Jahr</th><th>Bereich</th><th>Beitragsgruppe</th><th>Betrag</th><th>Status</th><th>Bezahlt am</th><th>Storniert am</th><th>Grund</th></tr>
                                    </thead>
                                    <tbody>
                                      {(profile.paymentHistory?.claims ?? []).map((claim) => (
                                        <tr key={claim.contributionClaimId}>
                                          <td>{claim.contributionYear}</td>
                                          <td>{claim.groupName ?? '–'}</td>
                                          <td>{claim.contributionGroupName}</td>
                                          <td>{displayMoney(claim.amount, claim.currency)}</td>
                                          <td>{claimStatusLabel(claim.status)}</td>
                                          <td>{displayDateTime(claim.paidAt)}</td>
                                          <td>{displayDateTime(claim.returnedAt)}</td>
                                          <td>{claim.failureReason ?? '–'}</td>
                                        </tr>
                                      ))}
                                    </tbody>
                                  </table>
                                </div>}
                          </section>
                        )}
                        {profileTab === 'finance' && canPreviewDfbNet && <DfbNetPaymentDetails memberId={profile.memberId} canEdit={canPreviewDfbNet} direct />}
                        {profileTab === 'access' && <MemberAccessManagement memberId={profile.memberId} canWrite={canWrite} requestId={initialRequestId} />}
                      </div>
      {!editing && (canWrite || canDeleteMember) && (
        <footer className="dt-modal__foot">
          {canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setProfileTab('master'); startEditing() }}>Profil bearbeiten</button>}
          {canWrite && canDeleteMember && <button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setNotice(''); setDialog('delete') }}>Mitglied löschen</button>}
        </footer>
      )}
    </section>
  }

  if (!canRead) {
    return (
      <div className="dt-app">
        <Sidebar>
          <OrganizationBrand
            organizationName={organizationName}
            organizationLogoUrl={organizationLogoUrl}
            organizationLogoError={organizationLogoError}
          />
          <div className="dt-sidebar__account">
            <div><span className="dt-sidebar__label">Angemeldet als</span><span>{email}</span></div>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={onLogout} disabled={busy}>Abmelden</button>
          </div>
        </Sidebar>
        <main className="dt-main">
          <header className="dt-topbar"><p className="dt-kicker">Zugriff</p><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header>
          <div className="dt-content"><section className="dt-card"><p role="alert">Sie besitzen keine Leseberechtigung für die Mitgliederverwaltung.</p></section></div>
        </main>
      </div>
    )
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
        memberSection={section}
        onNavigateMemberSection={changeSection}
        onNavigateMembers={() => changeSection('members')}
        onNavigateContacts={onNavigateContacts}
        onNavigateCommunication={onNavigateCommunication}
        onNavigateEvents={onNavigateEvents}
        onNavigateMeetings={onNavigateMeetings}
        onNavigateGroups={onNavigateGroups}
        onNavigateAdministration={(section) => onNavigateAdministration(section)}
        onNavigateContributions={onNavigateContributions}
        onNavigateContributionRuns={onNavigateContributionRuns}
      />
      <main className="dt-main">
        {initialMemberId ? (
          <>
            <header className="dt-topbar">
              <div>
                <p className="dt-kicker">Mitgliederprofil</p>
                <h1>{profile ? displayName(profile) : 'Mitgliederprofil'}<span className="dt-dot">.</span></h1>
              </div>
              <button className="dt-btn dt-btn--secondary" type="button" onClick={onCloseMember}>Zur Mitgliederliste</button>
            </header>
            <div className="dt-content member-profile-content">
              {!profile && error && <p className="dt-error" role="alert">{error}</p>}
              {!profile && notice && <p className="dt-success" role="status">{notice}</p>}
              {!profile && !error && <p className="dt-muted" role="status">Mitgliederprofil wird geladen.</p>}
              {renderProfilePage()}
            </div>
          </>
        ) : (
        <>
        <header className="dt-topbar">
          <div>
            <p className="dt-kicker">Mitgliederverwaltung</p>
            <h1>{section === 'import' ? 'Import' : section === 'exits' ? 'Austritte' : section === 'admissions' ? 'Aufnahmen' : section === 'familyGroups' ? 'Familiengruppen' : section === 'emailLogs' ? 'Email Logs' : 'Mitglieder'}<span className="dt-dot">.</span></h1>
          </div>
          {canWrite && section !== 'import' && section !== 'emailLogs' && section !== 'admissions' && section !== 'familyGroups' && <button className="dt-btn dt-btn--primary" type="button" onClick={openCreate}>Mitglied anlegen</button>}
        </header>
        <div className="dt-content">
          {section === 'familyGroups' && <FamilyGroupsPanel onOpenMember={openProfile} />}
          {section === 'admissions' && <AdmissionRequestsPanel canWrite={canWrite} onOpenMember={openProfile} />}
          {section === 'import' && canWrite && canPreviewDfbNet && <DfbNetPreview canRestoreMember={canDeleteMember} />}
          {section === 'emailLogs' && <EmailLogsPanel module="member-portal" canRead={canRead} onOpenRelated={(type, _id, recipient) => {
            if (type !== 'MemberAccount') return
            void requestJson<{ memberId: string; email: string }[]>('/api/member-access/members')
              .then((accounts) => {
                const account = accounts.find((item) => item.email.toLowerCase() === recipient.toLowerCase())
                if (account) openProfile(account.memberId)
              })
              .catch(() => setError('Der verknüpfte Mitgliederzugang konnte nicht geöffnet werden.'))
          }} />}
          {(section === 'members' || section === 'exits') && <>
          {notice && <p className="dt-success" role="status">{notice}</p>}
          {listError && <p className="dt-error" role="alert">{listError}</p>}
          {error && <p className="dt-error" role="alert">{error}</p>}
          <section className="member-toolbar" aria-label="Mitglieder suchen und filtern">
            <form className="member-search" onSubmit={(event) => { event.preventDefault(); setPage(1); clearSelection(); setAppliedSearch(search) }}>
              <label className="dt-field">
                <span className="visually-hidden">Mitglieder durchsuchen</span>
                <input className="dt-input" type="search" aria-label="Mitglieder durchsuchen" placeholder="Mitglieder durchsuchen …" value={search} onChange={(event) => setSearch(event.target.value)} />
              </label>
              <button className="visually-hidden" type="submit">Suchen</button>
            </form>
            <button
              className={`dt-btn dt-btn--secondary member-filter-toggle${filterPanelOpen ? ' is-open' : ''}`}
              type="button"
              aria-expanded={filterPanelOpen}
              aria-controls="member-filter-panel"
              onClick={() => setFilterPanelOpen((open) => !open)}
            >
              <NavigationIcon name="filter" />Filter und Spalten{activeFilterCount > 0 ? ` (${activeFilterCount})` : ''}
            </button>
          </section>

          <section className="member-filter-panel" aria-label="Filter und Spalten">
            <button
              className="member-filter-panel__summary"
              type="button"
              aria-expanded={filterPanelOpen}
              aria-controls="member-filter-panel-body"
              onClick={() => setFilterPanelOpen((open) => !open)}
            >
              <b>Filter und Spalten{activeFilterCount > 0 ? ` (${activeFilterCount})` : ''}</b>
              {activeFilterCount > 0 && <span className="member-filter-summary">
                {statuses.map((status) => <span className="member-filter-chip" key={status}>Status: {status === 'Active' ? 'Aktiv' : 'Ausgetreten'}</span>)}
                {memberTypes.map((type) => <span className="member-filter-chip" key={type}>Typ: {type === 'Person' ? 'Person' : 'Organisation'}</span>)}
                {noBankAccountFilter && <span className="member-filter-chip">Keine Bankverbindung</span>}
                {groupFilter && <span className="member-filter-chip">Gruppe: {filterGroups.find((group) => group.groupId === groupFilter)?.name ?? groupFilter}</span>}
                {accessStatus && <span className="member-filter-chip">Zugang: {accessStatus === 'WithoutActiveAccess' ? 'Ohne aktiven Zugang' : accessStatus === 'NoAccount' ? 'Kein Zugang' : accessStatus === 'InvitationRequired' ? 'Einladung erforderlich' : accessStatus === 'Invited' ? 'Eingeladen' : accessStatus === 'Active' ? 'Aktiv' : 'Gesperrt'}</span>}
                {honorFilter.length > 0 && <span className="member-filter-chip">{honorFilter.length} Ehrung{honorFilter.length === 1 ? '' : 'en'}</span>}
                {anniversaryYear && <span className="member-filter-chip">Jubilare {anniversaryYear}: {anniversaryBasisLabel}</span>}
              </span>}
              <span className="member-filter-panel__chev" aria-hidden="true">{filterPanelOpen ? '▴' : '▾'}</span>
            </button>
            {filterPanelOpen && <div id="member-filter-panel-body" className="member-filter-panel__body">
              <div className="member-filter-grid">
                <fieldset className="member-filter-group">
                  <legend>Status</legend>
                  {['Active', 'Former'].map((status) => (
                    <label className="dt-check" key={status}>
                      <input type="checkbox" checked={statuses.includes(status)} onChange={() => toggleFilter(statuses, status, setStatuses)} />
                      {status === 'Active' ? 'Aktiv' : 'Ausgetreten'}
                    </label>
                  ))}
                </fieldset>
                {allowOrganizationMembers && <fieldset className="member-filter-group">
                  <legend>Mitgliedstyp</legend>
                  {(['Person', 'Company'] as const).map((type) => (
                    <label className="dt-check" key={type}>
                      <input type="checkbox" checked={memberTypes.includes(type)} onChange={() => toggleFilter(memberTypes, type, setMemberTypes)} />
                      {type === 'Person' ? 'Person' : 'Organisation'}
                    </label>
                  ))}
                </fieldset>}
                <fieldset className="member-filter-group">
                  <legend>Bankverbindung</legend>
                  <label className="dt-check">
                    <input type="checkbox" checked={noBankAccountFilter} onChange={() => { setPage(1); clearSelection(); setNoBankAccountFilter((current) => !current) }} />
                    Keine Bankverbindung
                  </label>
                </fieldset>
                <fieldset className="member-filter-group">
                  <legend>Gruppe</legend>
                  <label className="dt-field">
                    <span className="visually-hidden">Gruppe</span>
                    <select className="dt-select" aria-label="Gruppe" value={groupFilter}
                      onChange={(event) => { setPage(1); clearSelection(); setGroupFilter(event.target.value) }}>
                      <option value="">Alle Gruppen</option>
                      {filterGroups.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}
                    </select>
                  </label>
                </fieldset>
                <fieldset className="member-filter-group">
                  <legend>Zugang</legend>
                  <label className="dt-field">
                    <span className="visually-hidden">Zugang</span>
                    <select className="dt-select" aria-label="Zugang" value={accessStatus}
                      onChange={(event) => { setPage(1); clearSelection(); setAccessStatus(event.target.value) }}>
                      <option value="">Alle</option>
                      <option value="WithoutActiveAccess">Ohne aktiven Zugang</option>
                      <option value="NoAccount">Kein Zugang</option>
                      <option value="InvitationRequired">Einladung erforderlich</option>
                      <option value="Invited">Eingeladen</option>
                      <option value="Active">Aktiv</option>
                      <option value="Blocked">Gesperrt</option>
                    </select>
                  </label>
                </fieldset>
                <fieldset className="member-filter-group">
                  <legend>Ehrungen</legend>
                  {honorCatalog.length === 0
                    ? <span className="dt-muted">Keine Ehrungen vorhanden.</span>
                    : honorCatalog.map((honor) => (
                      <label className="dt-check" key={honor.honorId}>
                        <input type="checkbox" checked={honorFilter.includes(honor.honorId)} onChange={() => toggleFilter(honorFilter, honor.honorId, setHonorFilter)} />
                        {honor.name}{!honor.isActive ? ' (deaktiviert)' : ''}
                      </label>
                    ))}
                </fieldset>
                <fieldset className="member-filter-group member-filter-group--anniversary">
                  <legend>Jubilare</legend>
                  <div className="member-filter-anniversary">
                    <label className="dt-field">
                      <span className="dt-field__label">Jahr</span>
                      <select className="dt-select" aria-label="Jubiläumsjahr" value={anniversaryYear}
                        onChange={(event) => { setPage(1); clearSelection(); setAnniversaryYear(event.target.value) }}>
                        <option value="">Kein Jubiläumsfilter</option>
                        {anniversaryYears.map((year) => <option key={year} value={String(year)}>{year}</option>)}
                      </select>
                    </label>
                    <label className="dt-field">
                      <span className="dt-field__label">Basis</span>
                      <select className="dt-select" aria-label="Jubiläumsbasis" value={anniversaryBasis} disabled={!anniversaryYear}
                        onChange={(event) => { setPage(1); clearSelection(); setAnniversaryBasis(event.target.value) }}>
                        <option value="Both">Beide</option>
                        {(!anniversaryStages || anniversaryStages.ageEnabled) && <option value="Birthday">Geburtstag</option>}
                        {(!anniversaryStages || anniversaryStages.membershipYearsEnabled) && <option value="Membership">Mitgliedschaft</option>}
                      </select>
                    </label>
                  </div>
                  <span className="member-filter-hint">Es gelten die Jubiläumsstufen aus Administration → Ehrungen.</span>
                </fieldset>
              </div>
              <fieldset className="member-filter-columns">
                <legend>Spalten</legend>
                <div className="member-filter-columns__grid">
                  {Object.entries(columnLabels).map(([field, label]) => (
                    <label className="dt-check" key={field}>
                      <input type="checkbox" checked={columns.includes(field)} disabled={!preference} onChange={(event) => changeVisibleColumn(field, event.target.checked)} />
                      {label}
                    </label>
                  ))}
                </div>
              </fieldset>
              <div className="member-filter-panel__foot">
                <button className="member-filter-reset" type="button" onClick={() => {
                  setStatuses([]); setMemberTypes([]); setNoBankAccountFilter(false); setGroupFilter(''); setAccessStatus('');
                  setHonorFilter([]); setAnniversaryYear(''); setPage(1); clearSelection();
                }}>Filter zurücksetzen</button>
              </div>
            </div>}
          </section>

          <div className="member-result-count">
            <span>{totalCount} Mitglieder</span>
            {totalCount > 0 && !allSelected && <button className="dt-btn dt-btn--secondary" type="button" onClick={selectAllMembers}>Alle {totalCount} Mitglieder auswählen</button>}
            {allSelected && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => clearSelection()}>Alle abwählen</button>}
          </div>
          {selectedCount > 0 && <div className="member-selection-bar" role="status">
            <span>{selectedCount} Mitglieder ausgewählt</span>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={() => clearSelection()}>Auswahl aufheben</button>
            {preference && <button className="dt-btn dt-btn--secondary" type="button" onClick={openExport}>Exportieren</button>}
            {canComposeMemberEmail && <button className="dt-btn dt-btn--secondary" type="button" disabled={loading || preparingMemberEmail} onClick={() => void composeMemberEmail()}>{preparingMemberEmail ? 'Auswahl wird übernommen …' : 'E-Mail aus Vorlage'}</button>}
            {section === 'members' && canInvite && <button className="dt-btn dt-btn--secondary" type="button" onClick={openInviteDialog}>Einladen</button>}
            {canWrite && <button className="dt-btn dt-btn--secondary" type="button" disabled={allSelected} onClick={() => { setExitDate(today()); setDialog('bulkExit') }}>Austritt erfassen</button>}
            {canDeleteMember && <button className="dt-btn dt-btn--danger" type="button" disabled={allSelected || selectedIds.length > 100} onClick={() => { setError(''); setNotice(''); setDialog('bulkDelete') }}>Mitglieder löschen</button>}
          </div>}
          {allSelected && <p className="dt-muted">Die Auswahl gilt für alle gefilterten Mitglieder abzüglich abgewählter Mitglieder. Für Austritt und Löschen heben Sie die Auswahl auf und wählen höchstens 100 Mitglieder einzeln aus.</p>}
          {!allSelected && selectedIds.length > 100 && <p className="dt-error" role="alert">Für gemeinsames Löschen können höchstens 100 Mitglieder ausgewählt werden.</p>}
          <MemberAccessOverview onOpenMember={(memberId) => openProfile(memberId)} />
          {section === 'members' && canInvite && <MemberInvitationRuns onOpenBatch={openInvitationBatch} />}
          <section className="dt-tablecard" aria-label="Mitgliederliste">
            <div className="dt-table-scroll">
              <table className="dt-table">
                <thead>
                  <tr>
                    <th scope="col">
                      <input
                        ref={pageSelectionRef}
                        type="checkbox"
                        aria-label="Alle sichtbaren Mitglieder auswählen"
                        checked={allVisibleSelected}
                        disabled={loading || members.length === 0}
                        onChange={togglePageSelection}
                      />
                    </th>
                    {columns.map((field) => {
                      const activeSort = preference?.sortField === field
                      return <th scope="col" key={field} aria-sort={activeSort ? (preference.sortDirection === 'asc' ? 'ascending' : 'descending') : undefined}>
                        <button className="member-sort" type="button" disabled={!preference} aria-label={`${columnLabels[field] ?? field}${activeSort ? preference.sortDirection === 'asc' ? ' aufsteigend sortieren' : ' absteigend sortieren' : ' sortieren'}`} onClick={() => void sortBy(field)}>
                          {columnLabels[field] ?? field}
                          {activeSort && <NavigationIcon name={preference.sortDirection === 'asc' ? 'asc' : 'desc'} />}
                        </button>
                      </th>
                    })}
                    <th scope="col">Profil</th>
                  </tr>
                </thead>
                <tbody>
                  {loading && <tr><td colSpan={columns.length + 2} role="status">Mitglieder werden geladen.</td></tr>}
                  {!loading && members.length === 0 && <tr><td colSpan={columns.length + 2}>Keine Mitglieder gefunden.</td></tr>}
                  {!loading && members.map((member, index) => (
                    <tr key={member.memberId} aria-rowindex={index + 2}>
                      <td>
                        <input
                          aria-label={`${displayName(member)} auswählen`}
                          type="checkbox"
                          checked={isMemberSelected(member.memberId)}
                          onChange={() => toggleSelected(member.memberId)}
                        />
                      </td>
                      {columns.map((field) => (
                        <td key={field}>
                          {field === 'status' ? <span className={`dt-badge ${member.status === 'Active' ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{member.status === 'Active' ? 'Aktiv' : member.status === 'Former' ? 'Ausgetreten' : member.status}</span>
                            : field === 'memberNumber' ? <span className="dt-cell-mono">{member.memberNumber ?? '–'}</span>
                              : field === 'firstName' ? <span className="dt-cell-strong">{member.firstName || '–'}</span>
                              : field === 'lastName' ? <span className="dt-cell-strong">{member.lastName || '–'}</span>
                              : field === 'primaryEmail' ? member.primaryEmail || '–'
                                : field === 'entryDate' ? displayDate(member.entryDate)
                                  : field === 'exitDate' ? displayDate(member.exitDate) : member.status}
                        </td>
                      ))}
                      <td>
                        {member.paysForOthers && <span className="dt-badge dt-badge--orange">Zahlt für andere</span>}
                        <a
                          className="dt-iconbtn"
                          href={memberProfileHref(member.memberId)}
                          aria-label={`Profil öffnen ${displayName(member)}`}
                          title="Profil öffnen (Strg-Klick oder mittlere Maustaste für neuen Tab)"
                          onClick={(event) => {
                            if (event.button === 0 && !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey) {
                              event.preventDefault()
                              openProfile(member.memberId)
                            }
                          }}
                        ><NavigationIcon name="profile" /></a>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="member-pagination">
              <span>{totalCount === 0 ? '0 Mitglieder' : `${(page - 1) * pageSize + 1}–${Math.min(page * pageSize, totalCount)} von ${totalCount}`}</span>
              <div>
                <label className="member-page-size">
                  Pro Seite
                  <select
                    aria-label="Seitengröße"
                    value={pageSize}
                    disabled={!preference}
                    onChange={(event) => {
                      if (preference) {
                        setPage(1)
                        void savePreference({ ...preference, pageSize: Number(event.target.value) })
                      }
                    }}
                  >
                    {[10, 25, 50, 100].map((size) => <option key={size} value={size}>{size}</option>)}
                  </select>
                </label>
                <button className="dt-btn dt-btn--secondary" type="button" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Zurück</button>
                <button className="dt-btn dt-btn--secondary" type="button" disabled={page >= pageCount} onClick={() => setPage((current) => current + 1)}>Weiter</button>
              </div>
            </div>
          </section>
          </>}
        </div>
        </>
        )}
      </main>

      {dialog && (
        <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) { setDialog(null); setEditing(false) } }}>
          <section className={`dt-modal${dialog === 'create' ? ' dt-modal--member' : ''}`} role="dialog" aria-modal="true" aria-labelledby="member-dialog-title">
            <header className="dt-modal__head">
              <div>
                <p className="dt-kicker">{dialog === 'bulkExit' || dialog === 'bulkDelete' || dialog === 'invite' ? 'Sammelaktion' : 'Mitgliederverwaltung'}</p>
                <h2 id="member-dialog-title">
                  {dialog === 'delete' ? 'Mitglied löschen'
                    : dialog === 'bulkExit' ? 'Austritte bestätigen'
                      : dialog === 'bulkDelete' ? 'Mitglieder endgültig löschen'
                        : dialog === 'export' ? 'Mitglieder exportieren'
                          : dialog === 'invite' ? 'Mitglieder einladen'
                            : 'Mitglied anlegen'}
                  <span className="dt-dot">.</span>
                </h2>
              </div>
              <button className="dt-modal__close" type="button" aria-label="Dialog schließen" onClick={() => { setDialog(null); setEditing(false) }}>Schließen</button>
            </header>
            {dialog === 'invite' ? (
              <MemberInvitationDialogPanel selection={inviteSelection} batchId={inviteBatchId}
                onClose={() => setDialog(null)} onChanged={() => setRefreshVersion((version) => version + 1)} />
            ) : dialog === 'export' ? (
              <div className="dt-modal__body">
                <p className="dt-muted">Der Export berücksichtigt die aktuelle Auswahl und Filter. Standardmäßig werden alle Informationen zu den ausgewählten Mitgliedern als vollständiges XML exportiert. Alternativ ist ein CSV-Export mit ausgewählten Feldern möglich.</p>
                <fieldset className="member-export-fields">
                  <legend>Exportformat</legend>
                  <label className="dt-check"><input type="radio" name="member-export-format" value="xml" checked={exportFormat === 'xml'} onChange={() => { setExportFormat('xml'); setExportConfirmed(false); setExportError('') }} />XML (vollständiger Datensatz)</label>
                  <label className="dt-check"><input type="radio" name="member-export-format" value="csv" checked={exportFormat === 'csv'} onChange={() => { setExportFormat('csv'); setExportError('') }} />CSV</label>
                </fieldset>
                {exportFormat === 'csv' ? (
                  <>
                    <p className="dt-muted">Die sichtbaren Spalten werden exportiert. Wählen Sie zusätzliche freigegebene Felder aus.</p>
                    <fieldset className="member-export-fields">
                      <legend>Zusätzliche Exportfelder</legend>
                      {Object.entries(additionalExportFields).map(([field, label]) => <label className="dt-check" key={field}>
                        <input type="checkbox" checked={exportFields.includes(field)} onChange={(event) => setExportFields((current) =>
                          event.target.checked ? [...current, field] : current.filter((value) => value !== field))} />{label}
                      </label>)}
                    </fieldset>
                  </>
                ) : (
                  <>
                    <p>Der XML-Export enthält die vollständigen Daten der ausgewählten Mitglieder einschließlich verknüpfter Kontakte, Mitgliedschaften, Beitragsgruppen, direkt zugeordneter Zahler sowie Bank- und Mandatsdaten.</p>
                    {xmlMissingPermissions.length > 0 ? (
                      <p className="dt-error" role="alert">Für den vollständigen XML-Export fehlen Leserechte: {xmlMissingPermissions.join(', ')}. Der Export kann erst nach Ergänzung der Berechtigungen erstellt werden.</p>
                    ) : (
                      <>
                        <p className="member-export-warning">Die XML-Datei enthält sensible personenbezogene Daten und Finanzdaten. Bewahren Sie die Datei sicher auf und geben Sie sie nur an berechtigte Personen weiter.</p>
                        <label className="dt-check"><input type="checkbox" checked={exportConfirmed} onChange={(event) => setExportConfirmed(event.target.checked)} />Ich bestätige den Hinweis auf sensible Daten und möchte die XML-Datei herunterladen.</label>
                      </>
                    )}
                  </>
                )}
                {exportError && <p className="dt-error" role="alert">{exportError}</p>}
                <div className="dt-modal__foot">
                  <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDialog(null)} disabled={exporting}>Abbrechen</button>
                  <button className="dt-btn dt-btn--primary" type="button" disabled={selectedCount === 0 || !preference || exporting || (exportFormat === 'xml' && (!exportConfirmed || xmlMissingPermissions.length > 0))} onClick={() => void exportMembers().then((ok) => { if (ok) setDialog(null) })}>{exporting ? 'Export läuft' : 'Export starten'}</button>
                </div>
              </div>
            ) : dialog === 'delete' && profile ? (
              <div className="dt-modal__body">
                <p>„{displayName(profile)}“ wird endgültig gelöscht und kann nicht wiederhergestellt werden. Gruppenzuordnungen, Zugang und eigene Finanzdaten werden entfernt; Kontakte und Zahlerzuordnungen anderer Mitglieder werden gelöst.</p>
                <div className="dt-modal__foot">
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => { setError(''); setDialog(null) }}>Abbrechen</button>
                  <button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => void deleteMember()}>Mitglied löschen</button>
                </div>
              </div>
            ) : dialog === 'bulkExit' ? (
              <div className="dt-modal__body">
                <p>Das Austrittsdatum wird auf alle aktiven Mitgliedschaften von {selectedIds.length} ausgewählten Mitgliedern angewendet.</p>
                <label className="dt-field"><span className="dt-field__label">Austrittsdatum</span><input className="dt-input" aria-label="Austrittsdatum" type="date" required value={exitDate} onChange={(event) => setExitDate(event.target.value)} /></label>
                <div className="dt-modal__foot">
                  <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDialog(null)}>Abbrechen</button>
                  <button className="dt-btn dt-btn--danger" type="button" disabled={saving || selectedIds.length === 0 || !exitDate} onClick={() => void submitExit(selectedIds)}>Austritte bestätigen ({selectedIds.length})</button>
                </div>
              </div>
            ) : dialog === 'bulkDelete' ? (
              <div className="dt-modal__body">
                <p>{selectedIds.length} ausgewählte Mitglieder werden endgültig gelöscht und können nicht wiederhergestellt werden. Gruppenzuordnungen, Zugänge und eigene Finanzdaten werden entfernt; Kontakte und Zahlerzuordnungen anderer Mitglieder werden gelöst.</p>
                <div className="dt-modal__foot">
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setDialog(null)}>Abbrechen</button>
                  <button className="dt-btn dt-btn--danger" type="button" disabled={saving || selectedIds.length === 0 || selectedIds.length > 100} onClick={() => void deleteSelectedMembers()}>Bestätigen und löschen ({selectedIds.length})</button>
                </div>
              </div>
            ) : renderMemberForm(false)}
            {error && <p className="dt-error member-modal-error" role="alert">{error}</p>}
            {notice && <p className="dt-success member-modal-error" role="status">{notice}</p>}
          </section>
        </div>
      )}
      {honorDialog && profile && (
        <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget && !honorSaving) closeHonorDialog() }}>
          {honorDialog.mode === 'remove' ? (
            <section className="dt-modal dt-modal--sm" role="alertdialog" aria-modal="true" aria-labelledby="honor-remove-title">
              <header className="dt-modal__head">
                <div><h2 id="honor-remove-title">Ehrung entfernen<span className="dt-dot">.</span></h2></div>
                <button className="dt-modal__close" type="button" disabled={honorSaving} onClick={closeHonorDialog}>Schließen</button>
              </header>
              <div className="dt-modal__body">
                <p>Möchten Sie die Ehrung „{profile.honors.find((honor) => honor.honorId === honorForm.honorId)?.name}“ bei {displayName(profile)} entfernen? Eine mögliche Beitragsbefreiung entfällt damit.</p>
                {honorDialogError && <p className="dt-error" role="alert">{honorDialogError}</p>}
                <div className="dt-modal__foot">
                  <button className="dt-btn dt-btn--secondary" type="button" disabled={honorSaving} onClick={closeHonorDialog}>Abbrechen</button>
                  <button className="dt-btn dt-btn--danger" type="button" disabled={honorSaving} onClick={() => void confirmRemoveHonor()}>{honorSaving ? 'Speichern läuft' : 'Ehrung entfernen'}</button>
                </div>
              </div>
            </section>
          ) : (
            <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="honor-dialog-title">
              <header className="dt-modal__head">
                <div><h2 id="honor-dialog-title">{honorDialog.mode === 'assign' ? 'Ehrung zuweisen' : 'Ehrung bearbeiten'}<span className="dt-dot">.</span></h2></div>
                <button className="dt-modal__close" type="button" disabled={honorSaving} onClick={closeHonorDialog}>Schließen</button>
              </header>
              {honorDialog.mode === 'assign' ? (
                <form className="dt-form honor-form" onSubmit={(event) => void submitAssignHonor(event)}>
                  <div className="dt-modal__body">
                    <label className="dt-field">
                      <span className="dt-field__label">Ehrung</span>
                      <select className="dt-input" aria-label="Ehrung auswählen" required value={honorForm.honorId} onChange={(event) => setHonorForm({ ...honorForm, honorId: event.target.value })}>
                        <option value="">Ehrung auswählen</option>
                        {honorCatalog.filter((honor) => honor.isActive && !profile.honors.some((item) => item.honorId === honor.honorId))
                          .map((honor) => <option key={honor.honorId} value={honor.honorId}>{honor.name}</option>)}
                      </select>
                      <span className="dt-field__note">Es werden nur aktive Ehrungen angeboten.</span>
                    </label>
                    <label className="dt-field">
                      <span className="dt-field__label">Verleihdatum (optional)</span>
                      <input className="dt-input" aria-label="Verleihdatum (optional)" type="date" value={honorForm.awardedAt} onChange={(event) => setHonorForm({ ...honorForm, awardedAt: event.target.value })} />
                    </label>
                    <label className="dt-field">
                      <span className="dt-field__label">Interner Kommentar (optional)</span>
                      <textarea className="dt-input" aria-label="Interner Kommentar (optional)" rows={4} maxLength={2000} value={honorForm.comment} onChange={(event) => setHonorForm({ ...honorForm, comment: event.target.value })} />
                      <span className="dt-field__note">Nur in der Verwaltung sichtbar. Maximal 2000 Zeichen.</span>
                    </label>
                    {honorDialogError && <p className="dt-error" role="alert">{honorDialogError}</p>}
                    <div className="dt-modal__foot">
                      <button className="dt-btn dt-btn--secondary" type="button" disabled={honorSaving} onClick={closeHonorDialog}>Abbrechen</button>
                      <button className="dt-btn dt-btn--primary" type="submit" disabled={honorSaving || !honorForm.honorId}>{honorSaving ? 'Speichern läuft' : 'Ehrung zuweisen'}</button>
                    </div>
                  </div>
                </form>
              ) : (
                <form className="dt-form honor-form" onSubmit={(event) => void submitEditHonor(event)}>
                  <div className="dt-modal__body">
                    <div className="dt-field">
                      <span className="dt-field__label">Ehrung</span>
                      <p className="honor-dialog__static">{profile.honors.find((honor) => honor.honorId === honorForm.honorId)?.name}</p>
                      <span className="dt-field__note">Zum Wechseln die Ehrung entfernen und neu zuweisen.</span>
                    </div>
                    <label className="dt-field">
                      <span className="dt-field__label">Verleihdatum (optional)</span>
                      <input className="dt-input" aria-label="Verleihdatum (optional)" type="date" value={honorForm.awardedAt} onChange={(event) => setHonorForm({ ...honorForm, awardedAt: event.target.value })} />
                    </label>
                    <label className="dt-field">
                      <span className="dt-field__label">Interner Kommentar (optional)</span>
                      <textarea className="dt-input" aria-label="Interner Kommentar (optional)" rows={4} maxLength={2000} value={honorForm.comment} onChange={(event) => setHonorForm({ ...honorForm, comment: event.target.value })} />
                      <span className="dt-field__note">Nur in der Verwaltung sichtbar. Maximal 2000 Zeichen.</span>
                    </label>
                    {honorDialogError && <p className="dt-error" role="alert">{honorDialogError}</p>}
                    <div className="dt-modal__foot">
                      <button className="dt-btn dt-btn--secondary" type="button" disabled={honorSaving} onClick={closeHonorDialog}>Abbrechen</button>
                      <button className="dt-btn dt-btn--primary" type="submit" disabled={honorSaving}>{honorSaving ? 'Speichern läuft' : 'Änderungen speichern'}</button>
                    </div>
                  </div>
                </form>
              )}
            </section>
          )}
        </div>
      )}
    </div>
  )
}

export default MembersPage
