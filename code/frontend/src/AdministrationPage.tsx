import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import { OrganizationLogoView } from './OrganizationBrand'
import OperationsPage from './OperationsPage'
import NavigationIcon from './NavigationIcon'
import { isValidIban, normalizeIban } from './iban'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'

type Organization = {
  organizationId: string
  name: string
  abbreviation: string | null
  legalName: string | null
  address: string | null
  contactEmail: string | null
  timeZone: string
  language: string
  settings: Record<string, unknown>
}

type Administrator = {
  administratorId: string
  email: string
  firstName: string | null
  lastName: string | null
  status: string
  lastLoginAt: string | null
  roleIds: string[]
  groupIds: string[]
  hasDirectRoleManagementPermission: boolean
}

type Invitation = {
  administratorInvitationId: string
  email: string
  expiresAt: string
  roleIds: string[]
}

type InvitationResponse = { administratorInvitationId: string; email: string; expiresAt: string; invitationToken: string }

type Role = {
  roleId: string
  name: string
  permissions: string[]
  isSystemRole: boolean
}

type RolePreview = {
  previewToken: string
  addedPermissions: string[]
  removedPermissions: string[]
  accounts: { administratorId: string; email: string }[]
  invitations: { administratorInvitationId: string; email: string; expiresAt: string }[]
}

type Group = {
  groupId: string
  name: string
  description: string | null
  parentGroupId: string | null
  isActive: boolean
  isMainGroup: boolean
  contributionGroupId: string | null
  contributionGroupName: string | null
  contributionGroupIds?: string[] | null
  contributionGroupNames?: string[] | null
  showInAdmissionForm: boolean
  sportDivisionCode: string | null
  suggestedSportDivisionCode: string | null
  isClubAssociationRelevant: boolean
}

type ContributionGroupSummary = {
  contributionGroupId: string
  name: string
  annualAmount: number | null
  isActive: boolean
  scope: 'Main' | 'Group'
}

/** Liefert das heutige Datum als lokalen ISO-Tag für Eingabefelder. */
function localToday() {
  const date = new Date()
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

type GroupAssignment = {
  groupAssignmentId: string
  groupId: string
  personType: 'Member' | 'Administrator'
  personId: string
  validFrom: string | null
  validUntil: string | null
  personName: string | null
  personDetail: string | null
}

type CustomField = {
  customFieldId: string
  entityType: string
  label: string
  fieldType: string
  isRequired: boolean
  isVisibleInPortal: boolean
  sortOrder: number
}

type Member = {
  memberId: string
  memberType: 'Person' | 'Company'
  firstName: string | null
  lastName: string | null
  companyName: string | null
}

type MemberList = { items: Member[] }

type LocationItem = {
  locationId: string
  name: string
  address: string | null
  capacity: number | null
  isBookable: boolean
  isActive: boolean
}

type LocationDraft = {
  locationId: string
  name: string
  address: string
  capacity: string
  isBookable: boolean
  isActive: boolean
}

type OrganizationDraft = {
  name: string
  abbreviation: string
  legalName: string
  address: string
  contactEmail: string
  timeZone: string
  language: string
  sepaCreditorIdentifier: string
  sepaCreditorIban: string
  sepaCreditorName: string
  sepaCreditorBic: string
  sepaPreNotificationLeadDays: string
}

type SmtpSettings = {
  host: string
  port: number
  from: string
  publicBaseUrl: string
  username: string | null
  hasPassword: boolean
  isConfigured: boolean
  usesFallback: boolean
}

type SmtpDraft = {
  host: string
  port: string
  from: string
  publicBaseUrl: string
  username: string
  password: string
  clearPassword: boolean
}

type WebPushSettings = {
  publicKey: string
  subject: string
  hasPrivateKey: boolean
  isConfigured: boolean
  usesFallback: boolean
  simulation: boolean
}

type WebPushDraft = {
  publicKey: string
  subject: string
  privateKey: string
  clearPrivateKey: boolean
}

type SepaFieldErrors = {
  creditorIdentifier?: string
  creditorIban?: string
  creditorBic?: string
  leadDays?: string
}

type AdministrationPageProps = {
  initialSection?: Section
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  onOrganizationLogoChanged: () => Promise<void>
  canReadMembers: boolean
  canReadAdministration: boolean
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
  onOpenMember: (id: string) => void
}

type Section = AdministrationSection

const permissionOptions = [
  ['administration.read', 'Administration lesen'],
  ['administration.write', 'Administration bearbeiten'],
  ['roles.manage', 'Rollen verwalten'],
  ['audit.read', 'Änderungsprotokoll lesen'],
  ['notifications.read', 'Benachrichtigungsprotokoll lesen'],
  ['tasks.read', 'Aufgaben lesen'],
  ['tasks.write', 'Aufgaben bearbeiten'],
  ['members.read', 'Mitglieder lesen'],
  ['members.write', 'Mitglieder bearbeiten'],
  ['meetings.read', 'Termine und Sitzungen lesen'],
  ['meetings.write', 'Termine und Sitzungen bearbeiten'],
  ['contacts.read', 'Kontakte lesen'],
  ['contacts.write', 'Kontakte bearbeiten'],
  ['communications.read', 'Kommunikation lesen'],
  ['communications.write', 'Kommunikation bearbeiten'],
  ['files.read', 'Dateien lesen'],
  ['files.write', 'Dateien bearbeiten'],
  ['finance.read', 'Finanzen lesen'],
  ['finance.write', 'Finanzen bearbeiten'],
  ['courses.read', 'Kurse lesen'],
  ['courses.write', 'Kurse bearbeiten'],
] as const

const entityTypes = [
  ['Member', 'Mitglieder'],
  ['Contact', 'Kontakte'],
  ['Event', 'Termine'],
] as const

const fieldTypes = ['Text', 'Number', 'Date', 'Boolean', 'Choice'] as const

class ApiError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

async function requestJson<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, { cache: 'no-store', ...init })
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    try {
      const body: unknown = await response.json()
      if (body && typeof body === 'object' && 'errors' in body && body.errors && typeof body.errors === 'object') {
        const errors = Object.values(body.errors).flat()
        if (errors.length > 0) message = String(errors[0])
      } else if (body && typeof body === 'object' && 'title' in body && typeof body.title === 'string') {
        message = body.title
      }
    } catch {
      // Keep the status-based message when the server does not return JSON.
    }
    throw new ApiError(message, response.status)
  }
  if (response.status === 204 || response.status === 202 && response.headers.get('Content-Length') === '0') {
    return undefined as T
  }
  const contentType = response.headers.get('Content-Type') ?? ''
  return contentType.includes('application/json') ? await response.json() as T : undefined as T
}

function jsonBody(value: unknown): RequestInit {
  return {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(value),
  }
}

/** Lädt die SMTP-Einstellungen und meldet Ladefehler sichtbar am SMTP-Bereich. */
async function loadSmtpSettings(reportError: (message: string) => void): Promise<SmtpSettings | null> {
  try {
    const settings = await requestJson<SmtpSettings>('/api/organization/smtp-settings')
    reportError('')
    return settings
  } catch (requestError) {
    reportError(requestError instanceof Error ? requestError.message : 'Die SMTP-Einstellungen konnten nicht geladen werden.')
    return null
  }
}

/** Lädt die Web-Push-Einstellungen und meldet Ladefehler sichtbar am Web-Push-Bereich. */
async function loadWebPushSettings(reportError: (message: string) => void): Promise<WebPushSettings | null> {
  try {
    const settings = await requestJson<WebPushSettings>('/api/organization/web-push-settings')
    reportError('')
    return settings
  } catch (requestError) {
    reportError(requestError instanceof Error ? requestError.message : 'Die Web-Push-Einstellungen konnten nicht geladen werden.')
    return null
  }
}

/** Liest einen Text- oder Zahlenwert aus den Systemeinstellungen für ein Eingabefeld. */
function settingText(settings: Record<string, unknown>, key: string) {
  const value = settings[key]
  return typeof value === 'string' ? value : typeof value === 'number' ? String(value) : ''
}

/** Baut den Formularentwurf der Vereinsdaten aus der geladenen Organisation. */
function organizationDraftFrom(item: Organization): OrganizationDraft {
  return {
    name: item.name,
    abbreviation: item.abbreviation ?? '',
    legalName: item.legalName ?? '',
    address: item.address ?? '',
    contactEmail: item.contactEmail ?? '',
    timeZone: item.timeZone,
    language: item.language,
    sepaCreditorIdentifier: settingText(item.settings, 'sepaCreditorIdentifier'),
    sepaCreditorIban: settingText(item.settings, 'sepaCreditorIban'),
    sepaCreditorName: settingText(item.settings, 'sepaCreditorName'),
    sepaCreditorBic: settingText(item.settings, 'sepaCreditorBic'),
    sepaPreNotificationLeadDays: settingText(item.settings, 'sepaPreNotificationLeadDays'),
  }
}

function personName(member: Member) {
  return member.memberType === 'Company'
    ? member.companyName || 'Ohne Firmennamen'
    : [member.firstName, member.lastName].filter(Boolean).join(' ')
}

function roleNames(roleIds: string[], roles: Role[]) {
  return roleIds.map((id) => roles.find((role) => role.roleId === id)?.name ?? 'Unbekannte Rolle').join(', ') || 'Keine Rolle'
}

/** Verwaltet Vereinsdaten und administrative Einstellungen der Organisation. */
function AdministrationPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, onOrganizationLogoChanged, initialSection,
  canReadMembers, canReadAdministration, canWrite, permissions, busy, onLogout, onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings, onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onOpenMember,
}: AdministrationPageProps) {
  const canManageRoles = canWrite && permissions.includes('roles.manage')
  /** Kursrechte darf ein Rollenverwalter zur Einführung selbst über Rollen vergeben, auch wenn sie noch nicht im eigenen Konto liegen. */
  const canAssignPermission = (permission: string) =>
    permissions.includes(permission) ||
    (canManageRoles && (permission === 'courses.read' || permission === 'courses.write'))
  const canManageRole = (role: Role) => canManageRoles && role.permissions.every(canAssignPermission)
  const [section, setSection] = useState<Section>(initialSection ?? (canReadAdministration ? 'organization' : permissions.includes('audit.read') ? 'audit' : 'notifications'))
  const [organization, setOrganization] = useState<Organization | null>(null)
  const [administrators, setAdministrators] = useState<Administrator[]>([])
  const [invitations, setInvitations] = useState<Invitation[]>([])
  const [roles, setRoles] = useState<Role[]>([])
  const [groups, setGroups] = useState<Group[]>([])
  const [contributionGroups, setContributionGroups] = useState<ContributionGroupSummary[]>([])
  const [customFields, setCustomFields] = useState<CustomField[]>([])
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [logoFile, setLogoFile] = useState<File | null>(null)
  const [logoInputVersion, setLogoInputVersion] = useState(0)
  const [logoSaving, setLogoSaving] = useState(false)
  const [logoError, setLogoError] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [organizationDraft, setOrganizationDraft] = useState<OrganizationDraft>({
    name: '',
    abbreviation: '',
    legalName: '',
    address: '',
    contactEmail: '',
    timeZone: 'Europe/Berlin',
    language: 'de',
    sepaCreditorIdentifier: '',
    sepaCreditorIban: '',
    sepaCreditorName: '',
    sepaCreditorBic: '',
    sepaPreNotificationLeadDays: '',
  })
  const [sepaErrors, setSepaErrors] = useState<SepaFieldErrors>({})
  const [smtpSettings, setSmtpSettings] = useState<SmtpSettings | null>(null)
  const [smtpLoadError, setSmtpLoadError] = useState('')
  const [smtpDraft, setSmtpDraft] = useState<SmtpDraft>({ host: '', port: '587', from: '', publicBaseUrl: '', username: '', password: '', clearPassword: false })
  const [locations, setLocations] = useState<LocationItem[]>([])
  const [locationDraft, setLocationDraft] = useState<LocationDraft>({
    locationId: '', name: '', address: '', capacity: '', isBookable: true, isActive: true,
  })
  const [locationSaving, setLocationSaving] = useState(false)
  const [smtpSaving, setSmtpSaving] = useState(false)
  const [webPushSettings, setWebPushSettings] = useState<WebPushSettings | null>(null)
  const [webPushLoadError, setWebPushLoadError] = useState('')
  const [webPushDraft, setWebPushDraft] = useState<WebPushDraft>({ publicKey: '', subject: '', privateKey: '', clearPrivateKey: false })
  const [webPushSaving, setWebPushSaving] = useState(false)
  const [inviteDraft, setInviteDraft] = useState({ email: '', firstName: '', lastName: '' })
  const [inviteRoleIds, setInviteRoleIds] = useState<string[]>([])
  const [inviteLink, setInviteLink] = useState('')
  const [selectedAdministrator, setSelectedAdministrator] = useState<Administrator | null>(null)
  const [administratorDraft, setAdministratorDraft] = useState({
    firstName: '',
    lastName: '',
    status: 'Active',
    roleIds: [] as string[],
    hasDirectRoleManagementPermission: false,
  })
  const [roleDraft, setRoleDraft] = useState({ name: '', permissions: [] as string[] })
  const [editingRoleId, setEditingRoleId] = useState<string | null>(null)
  const [rolePreview, setRolePreview] = useState<RolePreview | null>(null)
  const [deleteRole, setDeleteRole] = useState<Role | null>(null)
  const [deleteAdministrator, setDeleteAdministrator] = useState<Administrator | null>(null)
  const [revokeInvitation, setRevokeInvitation] = useState<Invitation | null>(null)
  const [groupDraft, setGroupDraft] = useState({
    name: '',
    description: '',
    parentGroupId: '',
    isActive: true,
    showInAdmissionForm: false,
    isClubAssociationRelevant: true,
    sportDivisionCode: '',
    contributionGroupId: '',
    contributionGroupIds: [] as string[],
  })
  const [editingGroupId, setEditingGroupId] = useState<string | null>(null)
  const [groupMenuId, setGroupMenuId] = useState<string | null>(null)
  const [selectedGroupId, setSelectedGroupId] = useState<string | null>(null)
  const [groupAssignments, setGroupAssignments] = useState<GroupAssignment[]>([])
  const [assignmentPersonType, setAssignmentPersonType] = useState<'Member' | 'Administrator'>(
    canReadMembers ? 'Member' : 'Administrator',
  )
  const [memberSearch, setMemberSearch] = useState('')
  const [memberOptions, setMemberOptions] = useState<Member[]>([])
  const [selectedPersonId, setSelectedPersonId] = useState('')
  const [assignmentValidFrom, setAssignmentValidFrom] = useState(localToday)
  const [endingAssignment, setEndingAssignment] = useState<GroupAssignment | null>(null)
  const [assignmentValidUntil, setAssignmentValidUntil] = useState(localToday)
  const [fieldDraft, setFieldDraft] = useState({
    entityType: 'Member',
    label: '',
    fieldType: 'Text',
    isRequired: false,
    isVisibleInPortal: false,
    sortOrder: 0,
  })
  const [editingFieldId, setEditingFieldId] = useState<string | null>(null)
  const [deleteGroup, setDeleteGroup] = useState<{ group: Group; confirmationRequired: boolean } | null>(null)
  const [deleteField, setDeleteField] = useState<CustomField | null>(null)

  const reloadData = useCallback(async () => {
    try {
      const [nextOrganization, nextAdministrators, nextInvitations, nextRoles, nextGroups, nextFields, nextContributionGroups, nextSmtp, nextLocations, nextWebPush] =
        await Promise.all([
          requestJson<Organization>('/api/organization'),
          requestJson<Administrator[]>('/api/administrators'),
          requestJson<Invitation[]>('/api/administrators/invitations'),
          requestJson<Role[]>('/api/roles'),
          requestJson<Group[]>('/api/groups'),
          requestJson<CustomField[]>('/api/custom-fields'),
          canReadMembers ? requestJson<ContributionGroupSummary[]>('/api/contributions/groups') : Promise.resolve([]),
          loadSmtpSettings(setSmtpLoadError),
          requestJson<LocationItem[]>('/api/locations').catch(() => [] as LocationItem[]),
          loadWebPushSettings(setWebPushLoadError),
        ])
      setOrganization(nextOrganization)
      setOrganizationDraft(organizationDraftFrom(nextOrganization))
      setSepaErrors({})
      setSmtpSettings(nextSmtp)
      if (nextSmtp) setSmtpDraft({ host: nextSmtp.host, port: String(nextSmtp.port), from: nextSmtp.from, publicBaseUrl: nextSmtp.publicBaseUrl, username: nextSmtp.username ?? '', password: '', clearPassword: false })
      setWebPushSettings(nextWebPush)
      if (nextWebPush) setWebPushDraft({ publicKey: nextWebPush.publicKey, subject: nextWebPush.subject, privateKey: '', clearPrivateKey: false })
      setAdministrators(nextAdministrators)
      setInvitations(nextInvitations)
      setRoles(nextRoles)
      setGroups(nextGroups)
      setContributionGroups(nextContributionGroups)
      setCustomFields(nextFields)
      setLocations(nextLocations)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Administrationsdaten konnten nicht geladen werden.')
    } finally {
      setLoading(false)
    }
  }, [canReadMembers])

  const reloadAssignments = useCallback(async (groupId: string) => {
    try {
      setGroupAssignments(await requestJson<GroupAssignment[]>(`/api/groups/${groupId}/assignments`))
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Gruppenzuordnungen konnten nicht geladen werden.')
    }
  }, [])

  useEffect(() => {
    let active = true
    async function loadInitialData() {
      if (!canReadAdministration) {
        setLoading(false)
        return
      }
      try {
        const [nextOrganization, nextAdministrators, nextInvitations, nextRoles, nextGroups, nextFields, nextContributionGroups, nextSmtp, nextLocations, nextWebPush] =
          await Promise.all([
            requestJson<Organization>('/api/organization'),
            requestJson<Administrator[]>('/api/administrators'),
            requestJson<Invitation[]>('/api/administrators/invitations'),
            requestJson<Role[]>('/api/roles'),
            requestJson<Group[]>('/api/groups'),
            requestJson<CustomField[]>('/api/custom-fields'),
            canReadMembers ? requestJson<ContributionGroupSummary[]>('/api/contributions/groups') : Promise.resolve([]),
            loadSmtpSettings(setSmtpLoadError),
            requestJson<LocationItem[]>('/api/locations').catch(() => [] as LocationItem[]),
            loadWebPushSettings(setWebPushLoadError),
          ])
        if (!active) return
        setOrganization(nextOrganization)
        setOrganizationDraft(organizationDraftFrom(nextOrganization))
        setSepaErrors({})
        setSmtpSettings(nextSmtp)
        if (nextSmtp) setSmtpDraft({ host: nextSmtp.host, port: String(nextSmtp.port), from: nextSmtp.from, publicBaseUrl: nextSmtp.publicBaseUrl, username: nextSmtp.username ?? '', password: '', clearPassword: false })
        setWebPushSettings(nextWebPush)
        if (nextWebPush) setWebPushDraft({ publicKey: nextWebPush.publicKey, subject: nextWebPush.subject, privateKey: '', clearPrivateKey: false })
        setAdministrators(nextAdministrators)
        setInvitations(nextInvitations)
        setRoles(nextRoles)
        setGroups(nextGroups)
        setContributionGroups(nextContributionGroups)
        setCustomFields(nextFields)
        setLocations(nextLocations)
      } catch (requestError) {
        if (active) {
          setError(requestError instanceof Error ? requestError.message : 'Administrationsdaten konnten nicht geladen werden.')
        }
      } finally {
        if (active) setLoading(false)
      }
    }
    void loadInitialData()
    return () => { active = false }
  }, [canReadAdministration, canReadMembers])

  useEffect(() => {
    if (!selectedGroupId) return
    let active = true
    requestJson<GroupAssignment[]>(`/api/groups/${selectedGroupId}/assignments`)
      .then((assignments) => { if (active) setGroupAssignments(assignments) })
      .catch((requestError: unknown) => {
        if (active) {
          setError(requestError instanceof Error ? requestError.message : 'Gruppenzuordnungen konnten nicht geladen werden.')
        }
      })
    return () => { active = false }
  }, [selectedGroupId])

  useEffect(() => {
    if (!selectedAdministrator && !deleteAdministrator && !deleteGroup && !deleteField && !rolePreview && !deleteRole && !revokeInvitation) return
    function handleEscape(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        setSelectedAdministrator(null)
        setDeleteAdministrator(null)
        setDeleteGroup(null)
        setDeleteField(null)
        setRolePreview(null)
        setDeleteRole(null)
        setRevokeInvitation(null)
      }
    }
    window.addEventListener('keydown', handleEscape)
    return () => window.removeEventListener('keydown', handleEscape)
  }, [selectedAdministrator, deleteAdministrator, deleteGroup, deleteField, rolePreview, deleteRole, revokeInvitation])

  function showError(requestError: unknown, fallback: string) {
    setError(requestError instanceof Error ? requestError.message : fallback)
    setNotice('')
  }

  function toggleValue(values: string[], value: string) {
    return values.includes(value) ? values.filter((item) => item !== value) : [...values, value]
  }

  /** Aktualisiert ein Feld der Vereinsdaten und entfernt einen zugehörigen SEPA-Fehlerhinweis. */
  function updateOrganizationField(key: keyof OrganizationDraft, value: string, errorKey?: keyof SepaFieldErrors) {
    setOrganizationDraft((current) => ({ ...current, [key]: value }))
    if (errorKey) setSepaErrors((current) => ({ ...current, [errorKey]: undefined }))
  }

  /** Übernimmt einen Ort in das zentrale Bearbeitungsformular oder leert es für einen neuen Ort. */
  function startLocationEdit(location?: LocationItem) {
    setError(''); setNotice('')
    setLocationDraft(location ? {
      locationId: location.locationId, name: location.name, address: location.address ?? '',
      capacity: location.capacity?.toString() ?? '', isBookable: location.isBookable, isActive: location.isActive,
    } : { locationId: '', name: '', address: '', capacity: '', isBookable: true, isActive: true })
  }

  /** Legt einen zentralen Ort an oder speichert Änderungen an einem bestehenden Ort. */
  async function saveLocation(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setLocationSaving(true)
    setError('')
    setNotice('')
    try {
      const saved = await requestJson<LocationItem>(
        locationDraft.locationId ? `/api/locations/${encodeURIComponent(locationDraft.locationId)}` : '/api/locations',
        {
          ...jsonBody({
            name: locationDraft.name,
            address: locationDraft.address.trim(),
            capacity: locationDraft.capacity ? Number(locationDraft.capacity) : null,
            isBookable: locationDraft.isBookable,
            isActive: locationDraft.isActive,
          }),
          method: locationDraft.locationId ? 'PATCH' : 'POST',
        },
      )
      setLocations((current) => [...current.filter((item) => item.locationId !== saved.locationId), saved]
        .sort((a, b) => a.name.localeCompare(b.name, 'de')))
      setNotice(locationDraft.locationId ? 'Der Ort wurde gespeichert.' : 'Der Ort wurde angelegt.')
      setLocationDraft({ locationId: '', name: '', address: '', capacity: '', isBookable: true, isActive: true })
    } catch (requestError) {
      showError(requestError, 'Der Ort konnte nicht gespeichert werden.')
    } finally {
      setLocationSaving(false)
    }
  }

  /** Prüft die SEPA-Felder und speichert Vereinsdaten samt Gläubigerangaben. */
  async function saveOrganization(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const errors: SepaFieldErrors = {}
    const creditorIdentifier = organizationDraft.sepaCreditorIdentifier.replace(/\s+/g, '').toUpperCase()
    if (creditorIdentifier.length > 35) {
      errors.creditorIdentifier = 'Die Gläubiger-ID darf höchstens 35 Zeichen enthalten.'
    }
    const creditorIban = normalizeIban(organizationDraft.sepaCreditorIban)
    if (creditorIban && !isValidIban(creditorIban)) {
      errors.creditorIban = 'Die Gläubiger-IBAN ist ungültig.'
    }
    const creditorBic = organizationDraft.sepaCreditorBic.replace(/\s+/g, '').toUpperCase()
    if (creditorBic && !/^[A-Z]{6}[A-Z0-9]{2}([A-Z0-9]{3})?$/.test(creditorBic)) {
      errors.creditorBic = 'Der Gläubiger-BIC ist ungültig.'
    }
    const leadDaysText = organizationDraft.sepaPreNotificationLeadDays.trim()
    const leadDays = leadDaysText === '' ? null : Number(leadDaysText)
    if (leadDays !== null && (!Number.isInteger(leadDays) || leadDays < 0 || leadDays > 365)) {
      errors.leadDays = 'Die Vorabfrist muss eine ganze Zahl zwischen 0 und 365 sein.'
    }
    setSepaErrors(errors)
    if (Object.keys(errors).length > 0) return
    const settings: Record<string, unknown> = { ...(organization?.settings ?? {}) }
    const applySetting = (key: string, value: string | number | null) => {
      if (value === null || value === '') delete settings[key]
      else settings[key] = value
    }
    applySetting('sepaCreditorIdentifier', creditorIdentifier)
    applySetting('sepaCreditorIban', creditorIban)
    applySetting('sepaCreditorName', organizationDraft.sepaCreditorName.trim())
    applySetting('sepaCreditorBic', creditorBic)
    applySetting('sepaPreNotificationLeadDays', leadDays)
    setSaving(true)
    setError('')
    try {
      const updated = await requestJson<Organization>('/api/organization', {
        ...jsonBody({
          name: organizationDraft.name,
          abbreviation: organizationDraft.abbreviation,
          legalName: organizationDraft.legalName,
          address: organizationDraft.address,
          contactEmail: organizationDraft.contactEmail,
          timeZone: organizationDraft.timeZone,
          language: organizationDraft.language,
          settings,
        }),
        method: 'PATCH',
      })
      setOrganization(updated)
      setNotice('Die Vereinsdaten wurden gespeichert.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Die Vereinsdaten konnten nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Speichert die SMTP-Einstellungen der Organisation; das Passwort wird nur bei neuer Eingabe übertragen. */
  async function saveSmtpSettings(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSmtpSaving(true)
    setError('')
    setNotice('')
    try {
      const updated = await requestJson<SmtpSettings>('/api/organization/smtp-settings', {
        ...jsonBody({
          host: smtpDraft.host, port: Number(smtpDraft.port), from: smtpDraft.from,
          publicBaseUrl: smtpDraft.publicBaseUrl, username: smtpDraft.username || null,
          password: smtpDraft.password || null, clearPassword: smtpDraft.clearPassword,
        }),
        method: 'PUT',
      })
      setSmtpSettings(updated)
      setSmtpLoadError('')
      setSmtpDraft({ host: updated.host, port: String(updated.port), from: updated.from, publicBaseUrl: updated.publicBaseUrl, username: updated.username ?? '', password: '', clearPassword: false })
      setNotice('Die SMTP-Einstellungen wurden gespeichert.')
    } catch (requestError) {
      showError(requestError, 'Die SMTP-Einstellungen konnten nicht gespeichert werden.')
    } finally {
      setSmtpSaving(false)
    }
  }

  /** Speichert die VAPID-Einstellungen; der private Schlüssel wird nur bei neuer Eingabe übertragen. */
  async function saveWebPushSettings(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setWebPushSaving(true)
    setError('')
    setNotice('')
    try {
      const updated = await requestJson<WebPushSettings>('/api/organization/web-push-settings', {
        ...jsonBody({
          publicKey: webPushDraft.publicKey,
          subject: webPushDraft.subject,
          privateKey: webPushDraft.privateKey || null,
          clearPrivateKey: webPushDraft.clearPrivateKey,
        }),
        method: 'PUT',
      })
      setWebPushSettings(updated)
      setWebPushLoadError('')
      setWebPushDraft({ publicKey: updated.publicKey, subject: updated.subject, privateKey: '', clearPrivateKey: false })
      setNotice('Die Web-Push-Einstellungen wurden gespeichert.')
    } catch (requestError) {
      showError(requestError, 'Die Web-Push-Einstellungen konnten nicht gespeichert werden.')
    } finally {
      setWebPushSaving(false)
    }
  }

  /** Lädt ein Vereinslogo hoch und aktualisiert danach den Markenbereich. */
  async function saveOrganizationLogo(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!logoFile) {
      setLogoError('Wählen Sie zuerst eine Bilddatei aus.')
      return
    }

    const formData = new FormData()
    formData.append('logo', logoFile)
    setLogoSaving(true)
    setLogoError('')
    try {
      await requestJson<void>('/api/organization/logo', { method: 'PUT', body: formData })
      setLogoFile(null)
      setLogoInputVersion((version) => version + 1)
      setNotice('Das Vereinslogo wurde gespeichert.')
      await onOrganizationLogoChanged()
    } catch (requestError) {
      setLogoError(requestError instanceof Error ? requestError.message : 'Das Vereinslogo konnte nicht gespeichert werden.')
      setNotice('')
    } finally {
      setLogoSaving(false)
    }
  }

  /** Entfernt das Vereinslogo und stellt den Vereinsnamen als Kennung wieder her. */
  async function removeOrganizationLogo() {
    setLogoSaving(true)
    setLogoError('')
    try {
      await requestJson<void>('/api/organization/logo', { method: 'DELETE' })
      setNotice('Das Vereinslogo wurde entfernt.')
      await onOrganizationLogoChanged()
    } catch (requestError) {
      setLogoError(requestError instanceof Error ? requestError.message : 'Das Vereinslogo konnte nicht entfernt werden.')
      setNotice('')
    } finally {
      setLogoSaving(false)
    }
  }

  async function inviteAdministrator(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSaving(true)
    setError('')
    try {
      const result = await requestJson<InvitationResponse>(
        '/api/administrators/invitations',
        jsonBody({ ...inviteDraft, roleIds: inviteRoleIds }),
      )
      const link = new URL(window.location.href)
      link.searchParams.set('invitation', result.invitationToken)
      setInviteLink(link.toString())
      setInviteDraft({ email: '', firstName: '', lastName: '' })
      setInviteRoleIds([])
      setNotice(`Die Einladung an ${result.email} wurde erstellt.`)
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Die Einladung konnte nicht erstellt werden.')
    } finally {
      setSaving(false)
    }
  }

  function editAdministrator(administrator: Administrator) {
    setAdministratorDraft({
      firstName: administrator.firstName ?? '',
      lastName: administrator.lastName ?? '',
      status: administrator.status,
      roleIds: [...administrator.roleIds],
      hasDirectRoleManagementPermission: administrator.hasDirectRoleManagementPermission,
    })
    setSelectedAdministrator(administrator)
  }

  async function saveAdministrator(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selectedAdministrator) return
    setSaving(true)
    setError('')
    try {
      await requestJson<Administrator>(`/api/administrators/${selectedAdministrator.administratorId}`, {
        ...jsonBody(administratorDraft),
        method: 'PATCH',
      })
      setSelectedAdministrator(null)
      setNotice('Das Administrationskonto wurde aktualisiert.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Das Administrationskonto konnte nicht aktualisiert werden.')
    } finally {
      setSaving(false)
    }
  }

  async function confirmAdministratorDeletion() {
    if (!deleteAdministrator) return
    const administratorId = deleteAdministrator.administratorId
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(`/api/administrators/${administratorId}`, { method: 'DELETE' })
      setAdministrators((current) => current.filter((item) => item.administratorId !== administratorId))
      setDeleteAdministrator(null)
      setNotice('Das Administrationskonto wurde gelöscht.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Das Administrationskonto konnte nicht gelöscht werden.')
    } finally {
      setSaving(false)
    }
  }

  function startRoleEdit(role?: Role) {
    setEditingRoleId(role?.roleId ?? null)
    setRoleDraft({ name: role?.name ?? '', permissions: role ? [...role.permissions] : [] })
  }

  async function saveRole(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (roleDraft.permissions.length === 0) {
      setError('Wählen Sie mindestens eine Berechtigung aus.')
      return
    }
    setSaving(true)
    setError('')
    try {
      if (editingRoleId) {
        setRolePreview(await requestJson<RolePreview>(`/api/roles/${editingRoleId}/preview`, jsonBody(roleDraft)))
        return
      }
      await requestJson<Role>(
        '/api/roles',
        {
          ...jsonBody(roleDraft),
        },
      )
      startRoleEdit()
      setNotice('Die Rolle wurde angelegt.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Die Rolle konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  async function confirmRoleChange() {
    if (!editingRoleId || !rolePreview) return
    setSaving(true)
    setError('')
    try {
      await requestJson<Role>(`/api/roles/${editingRoleId}`, {
        ...jsonBody({ ...roleDraft, previewToken: rolePreview.previewToken }),
        method: 'PATCH',
      })
      setRolePreview(null)
      startRoleEdit()
      setNotice('Die Rolle wurde aktualisiert.')
      await reloadData()
    } catch (requestError) {
      if (requestError instanceof ApiError && requestError.status === 409) setRolePreview(null)
      showError(requestError, 'Die Rolle konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  async function confirmRoleDeletion() {
    if (!deleteRole) return
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(`/api/roles/${deleteRole.roleId}`, {
        ...jsonBody({ confirmed: true }),
        method: 'DELETE',
      })
      setDeleteRole(null)
      setNotice('Die Rolle wurde gelöscht.')
      await reloadData()
    } catch (requestError) {
      setDeleteRole(null)
      showError(requestError, 'Die Rolle konnte nicht gelöscht werden.')
    } finally {
      setSaving(false)
    }
  }

  async function confirmInvitationRevocation() {
    if (!revokeInvitation) return
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(`/api/administrators/invitations/${revokeInvitation.administratorInvitationId}`, { method: 'DELETE' })
      setRevokeInvitation(null)
      setNotice('Die Einladung wurde zurückgezogen.')
      await reloadData()
    } catch (requestError) {
      setRevokeInvitation(null)
      showError(requestError, 'Die Einladung konnte nicht zurückgezogen werden.')
    } finally {
      setSaving(false)
    }
  }

  function startGroupEdit(group?: Group) {
    setEditingGroupId(group?.groupId ?? null)
    setGroupDraft({
      name: group?.name ?? '',
      description: group?.description ?? '',
      parentGroupId: group?.parentGroupId ?? '',
      isActive: group?.isActive ?? true,
      showInAdmissionForm: group?.showInAdmissionForm ?? false,
      isClubAssociationRelevant: group?.isClubAssociationRelevant ?? true,
      sportDivisionCode: group?.sportDivisionCode ?? '',
      contributionGroupId: group?.contributionGroupId ?? '',
      contributionGroupIds: group?.contributionGroupIds ?? (group?.contributionGroupId ? [group.contributionGroupId] : []),
    })
  }

  function openGroupAssignments(groupId: string) {
    setGroupAssignments([])
    setSelectedGroupId(groupId)
  }

  async function saveGroup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSaving(true)
    setError('')
    try {
      const editingGroup = groups.find((group) => group.groupId === editingGroupId)
      const payload = editingGroup?.isMainGroup
        ? {
            contributionGroupId: groupDraft.contributionGroupId || null,
            clearContributionGroup: !groupDraft.contributionGroupId,
          }
        : {
            name: groupDraft.name,
            description: groupDraft.description,
            parentGroupId: groupDraft.parentGroupId || null,
            clearParentGroup: !groupDraft.parentGroupId,
            isActive: groupDraft.isActive,
            showInAdmissionForm: groupDraft.showInAdmissionForm,
            isClubAssociationRelevant: groupDraft.isClubAssociationRelevant,
            sportDivisionCode: groupDraft.sportDivisionCode,
            ...(editingGroupId ? { contributionGroupIds: groupDraft.contributionGroupIds } : {}),
          }
      const saved = await requestJson<Group>(
        editingGroupId ? `/api/groups/${editingGroupId}` : '/api/groups',
        {
          ...jsonBody(payload),
          method: editingGroupId ? 'PATCH' : 'POST',
        },
      )
      startGroupEdit()
      setSelectedGroupId(saved.groupId)
      setNotice(editingGroupId ? 'Die Gruppe wurde aktualisiert.' : 'Die Gruppe wurde angelegt.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Die Gruppe konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  async function moveGroupToRecycleBin(confirmed: boolean) {
    if (!deleteGroup) return
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(
        `/api/recycle-bin/Group/${deleteGroup.group.groupId}`,
        { ...jsonBody({ confirmed }), method: 'DELETE' },
      )
      if (selectedGroupId === deleteGroup.group.groupId) {
        setSelectedGroupId(null)
        setGroupAssignments([])
      }
      setDeleteGroup(null)
      setNotice('Die Gruppe wurde in den Papierkorb verschoben.')
      await reloadData()
    } catch (requestError) {
      if (requestError instanceof ApiError && requestError.status === 409 && !confirmed &&
          requestError.message.toLowerCase().includes('assignments')) {
        setDeleteGroup({ ...deleteGroup, confirmationRequired: true })
        setError('Diese Gruppe hat Zuordnungen. Bestätigen Sie, dass die Gruppe und ihre Zuordnungen in den Papierkorb verschoben werden.')
      } else {
        showError(requestError, 'Die Gruppe konnte nicht in den Papierkorb verschoben werden.')
      }
    } finally {
      setSaving(false)
    }
  }

  async function loadMembers(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!canReadMembers) return
    setSaving(true)
    setError('')
    try {
      const query = new URLSearchParams({ Page: '1', PageSize: '100' })
      if (memberSearch.trim()) query.set('Search', memberSearch.trim())
      const result = await requestJson<MemberList>(`/api/members?${query}`)
      setMemberOptions(result.items)
      setSelectedPersonId(result.items[0]?.memberId ?? '')
    } catch (requestError) {
      showError(requestError, 'Mitglieder konnten nicht für die Gruppenzuordnung geladen werden.')
    } finally {
      setSaving(false)
    }
  }

  async function assignPerson(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selectedGroupId || !selectedPersonId || !assignmentValidFrom) return
    setSaving(true)
    setError('')
    try {
      const endpoint = assignmentPersonType === 'Member' ? 'members' : 'administrators'
      await requestJson<GroupAssignment>(
        `/api/groups/${selectedGroupId}/${endpoint}`,
        jsonBody({ personType: assignmentPersonType, personId: selectedPersonId, validFrom: assignmentValidFrom }),
      )
      setNotice('Die Gruppenzuordnung wurde gespeichert.')
      await reloadAssignments(selectedGroupId)
    } catch (requestError) {
      showError(requestError, 'Die Person konnte der Gruppe nicht zugeordnet werden.')
    } finally {
      setSaving(false)
    }
  }

  /** Beendet eine Gruppenzuordnung regulär zum gewählten Datum und erhält den Zeitraum. */
  async function endAssignment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!endingAssignment) return
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(
        `/api/groups/${endingAssignment.groupId}/assignments/${endingAssignment.groupAssignmentId}/end`,
        { ...jsonBody({ validUntil: assignmentValidUntil }), method: 'PATCH' },
      )
      setNotice('Die Gruppenzuordnung wurde beendet.')
      setEndingAssignment(null)
      await reloadAssignments(endingAssignment.groupId)
    } catch (requestError) {
      showError(requestError, 'Die Gruppenzuordnung konnte nicht beendet werden.')
    } finally {
      setSaving(false)
    }
  }

  async function removeAssignment(assignment: GroupAssignment) {
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(
        `/api/groups/${assignment.groupId}/assignments/${assignment.groupAssignmentId}`,
        { method: 'DELETE' },
      )
      setNotice('Die Gruppenzuordnung wurde entfernt.')
      await reloadAssignments(assignment.groupId)
    } catch (requestError) {
      showError(requestError, 'Die Gruppenzuordnung konnte nicht entfernt werden.')
    } finally {
      setSaving(false)
    }
  }

  function startFieldEdit(field?: CustomField) {
    setEditingFieldId(field?.customFieldId ?? null)
    setFieldDraft({
      entityType: field?.entityType ?? 'Member',
      label: field?.label ?? '',
      fieldType: field?.fieldType ?? 'Text',
      isRequired: field?.isRequired ?? false,
      isVisibleInPortal: field?.isVisibleInPortal ?? false,
      sortOrder: field?.sortOrder ?? 0,
    })
  }

  async function saveCustomField(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSaving(true)
    setError('')
    try {
      await requestJson<CustomField>(
        editingFieldId ? `/api/custom-fields/${editingFieldId}` : '/api/custom-fields',
        {
          ...jsonBody(fieldDraft),
          method: editingFieldId ? 'PATCH' : 'POST',
        },
      )
      startFieldEdit()
      setNotice(editingFieldId ? 'Das individuelle Feld wurde aktualisiert.' : 'Das individuelle Feld wurde angelegt.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Das individuelle Feld konnte nicht gespeichert werden.')
    } finally {
      setSaving(false)
    }
  }

  async function deleteCustomField() {
    if (!deleteField) return
    setSaving(true)
    setError('')
    try {
      await requestJson<void>(`/api/custom-fields/${deleteField.customFieldId}`, { method: 'DELETE' })
      setDeleteField(null)
      setNotice('Das individuelle Feld wurde gelöscht.')
      await reloadData()
    } catch (requestError) {
      showError(requestError, 'Das individuelle Feld konnte nicht gelöscht werden.')
    } finally {
      setSaving(false)
    }
  }

  const sectionTitles: Record<Section, string> = {
    organization: 'Vereinsdaten',
    administrators: 'Administrierende',
    roles: 'Rollen und Berechtigungen',
    groups: 'Gruppen',
    customFields: 'Individuelle Felder',
    audit: 'Änderungsprotokoll',
    login: 'Anmeldeprotokoll',
    notifications: 'Benachrichtigungen',
    recycle: 'Papierkorb',
    quality: 'Datenqualität',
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
        administrationSection={section}
        onNavigateMembers={onNavigateMembers}
        onNavigateContacts={onNavigateContacts}
        onNavigateCommunication={onNavigateCommunication}
        onNavigateEvents={onNavigateEvents}
        onNavigateMeetings={onNavigateMeetings}
        onNavigateGroups={onNavigateGroups}
        onNavigateAdministration={(nextSection) => setSection(nextSection)}
        onNavigateContributions={onNavigateContributions}
        onNavigateContributionRuns={onNavigateContributionRuns}
      />
      <main className="dt-main">
        <header className="dt-topbar">
          <div>
            <p className="dt-kicker">Administration</p>
            <h1>{sectionTitles[section]}<span className="dt-dot">.</span></h1>
          </div>
        </header>
        <div className="dt-content">
          {notice && <p className="dt-success" role="status">{notice}</p>}
          {error && !selectedAdministrator && !deleteAdministrator && !rolePreview && <p className="dt-error" role="alert">{error}</p>}
          {loading && <p role="status">Administrationsdaten werden geladen.</p>}
          {!loading && !canWrite && <p className="dt-muted" role="status">Sie können diese Daten lesen, aber nicht bearbeiten.</p>}

          {!loading && section === 'notifications' && canReadAdministration && (
            <>
            <section className="dt-card" aria-labelledby="web-push-heading">
              <h2 id="web-push-heading">Web Push (VAPID)</h2>
              <p className="dt-muted">Diese Schlüssel werden für Push-Benachrichtigungen an Mitglieder verwendet. Der öffentliche Schlüssel wird an die Browser übermittelt und kann hier gelesen und geändert werden. Der private Schlüssel wird verschlüsselt gespeichert und nie angezeigt.</p>
              {webPushLoadError && <p className="dt-error" role="alert">{webPushLoadError}</p>}
              {webPushSettings?.usesFallback && <p className="dt-muted">Derzeit gilt die Serverkonfiguration, sofern gesetzt. Eigene Werte überschreiben sie nach dem Speichern.</p>}
              {webPushSettings?.simulation && <p className="dt-muted">Für diese Installation ist der Simulationsmodus aktiv. Echte Push-Nachrichten werden nicht zugestellt; die gespeicherten Schlüssel gelten beim späteren Wechsel in den Echtbetrieb.</p>}
              {webPushSettings && !webPushSettings.isConfigured && <p className="dt-muted">Web Push ist noch nicht vollständig eingerichtet. Für den Echtbetrieb sind öffentlicher Schlüssel, privater Schlüssel und Kontaktadresse erforderlich.</p>}
              <form className="dt-form admin-form" onSubmit={saveWebPushSettings}>
                <label className="dt-field admin-field-wide"><span className="dt-field__label">Öffentlicher Schlüssel (Public Key)</span>
                  <input className="dt-input" required maxLength={200} spellCheck={false} value={webPushDraft.publicKey} onChange={(event) => setWebPushDraft({ ...webPushDraft, publicKey: event.target.value })} disabled={!canWrite} />
                </label>
                <label className="dt-field admin-field-wide"><span className="dt-field__label">Privater Schlüssel (Private Key)</span>
                  <input className="dt-input" type="password" autoComplete="new-password" maxLength={200} placeholder={webPushSettings?.hasPrivateKey ? 'Schlüssel ist gesetzt – leer lassen zum Beibehalten' : 'Kein Schlüssel gesetzt'} value={webPushDraft.privateKey} onChange={(event) => setWebPushDraft({ ...webPushDraft, privateKey: event.target.value, clearPrivateKey: false })} disabled={!canWrite} />
                </label>
                {canWrite && webPushSettings?.hasPrivateKey && <label className="dt-check"><input type="checkbox" checked={webPushDraft.clearPrivateKey} onChange={(event) => setWebPushDraft({ ...webPushDraft, clearPrivateKey: event.target.checked, privateKey: '' })} />Gespeicherten privaten Schlüssel entfernen</label>}
                <span className="dt-field__note">{webPushSettings?.hasPrivateKey ? 'Privater Schlüssel gesetzt. ' : 'Kein privater Schlüssel gesetzt. '}Leer lassen behält den bisherigen Schlüssel bei.</span>
                <label className="dt-field admin-field-wide"><span className="dt-field__label">Kontaktadresse (Subject)</span>
                  <input className="dt-input" required maxLength={500} placeholder="mailto:technik@verein.example" value={webPushDraft.subject} onChange={(event) => setWebPushDraft({ ...webPushDraft, subject: event.target.value })} disabled={!canWrite} />
                </label>
                {canWrite && <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={webPushSaving}>{webPushSaving ? 'Web Push wird gespeichert' : 'Web-Push-Einstellungen speichern'}</button></div>}
              </form>
            </section>
            <section className="dt-card" aria-labelledby="smtp-heading">
              <h2 id="smtp-heading">E-Mail-Versand (SMTP)</h2>
              <p className="dt-muted">Diese Angaben werden für Mitgliedereinladungen, Vorabinformationen und den Kommunikationsversand verwendet. Das Passwort wird verschlüsselt gespeichert und nie angezeigt.</p>
              {smtpLoadError && <p className="dt-error" role="alert">{smtpLoadError} Bitte prüfen Sie die Einstellungen und speichern Sie das SMTP-Passwort erneut.</p>}
              {smtpSettings?.usesFallback && <p className="dt-muted" role="status">Derzeit ist keine organisationsgebundene Konfiguration gespeichert; es gilt die Umgebungskonfiguration, sofern gesetzt. Eigene Werte überschreiben sie nach dem Speichern.</p>}
              <form className="dt-form admin-form" onSubmit={saveSmtpSettings}>
                <label className="dt-field"><span className="dt-field__label">SMTP-Host</span><input className="dt-input" required maxLength={255} value={smtpDraft.host} onChange={(event) => setSmtpDraft({ ...smtpDraft, host: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Port</span><input className="dt-input" type="number" required min={1} max={65535} value={smtpDraft.port} onChange={(event) => setSmtpDraft({ ...smtpDraft, port: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Absenderadresse</span><input className="dt-input" type="email" required maxLength={320} value={smtpDraft.from} onChange={(event) => setSmtpDraft({ ...smtpDraft, from: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Öffentliche Basis-URL</span><input className="dt-input" type="url" required maxLength={500} placeholder="https://verein.example.org" value={smtpDraft.publicBaseUrl} onChange={(event) => setSmtpDraft({ ...smtpDraft, publicBaseUrl: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Benutzername</span><input className="dt-input" maxLength={255} value={smtpDraft.username} onChange={(event) => setSmtpDraft({ ...smtpDraft, username: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">SMTP-Passwort</span><input className="dt-input" type="password" autoComplete="new-password" maxLength={500} placeholder={smtpLoadError ? 'Passwort erneut eingeben' : smtpSettings?.hasPassword ? 'Passwort ist gesetzt – leer lassen zum Beibehalten' : 'Kein Passwort gesetzt'} value={smtpDraft.password} onChange={(event) => setSmtpDraft({ ...smtpDraft, password: event.target.value, clearPassword: false })} disabled={!canWrite} /></label>
                {canWrite && smtpSettings?.hasPassword && <label className="dt-check"><input type="checkbox" checked={smtpDraft.clearPassword} onChange={(event) => setSmtpDraft({ ...smtpDraft, clearPassword: event.target.checked, password: '' })} />Gespeichertes Passwort entfernen</label>}
                <span className="dt-field__note">{smtpSettings?.hasPassword ? 'Passwort gesetzt. ' : 'Kein Passwort gesetzt. '}Leer lassen behält das bisherige Passwort bei.</span>
                {canWrite && <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={smtpSaving}>{smtpSaving ? 'SMTP wird gespeichert' : 'SMTP-Einstellungen speichern'}</button></div>}
              </form>
            </section>
            </>
          )}

          {!loading && (section === 'audit' || section === 'login' || section === 'recycle' || section === 'quality' || (section === 'notifications' && permissions.includes('notifications.read'))) && (
            <OperationsPage key={section} section={section} canWrite={canWrite} canReadMembers={canReadMembers}
              canWriteMembers={permissions.includes('members.write')} administrators={administrators} groups={groups}
              onOpenMember={onOpenMember} onOpenGroup={(id) => { setSelectedGroupId(id); setSection('groups') }}
              onOpenAdministrator={(id) => { const account = administrators.find((item) => item.administratorId === id); if (account) { setSection('administrators'); editAdministrator(account) } }}
              onDataChanged={reloadData} />
          )}

          {!loading && section === 'organization' && organization && (
            <>
            <section className="dt-card" aria-labelledby="organization-heading">
              <h2 id="organization-heading">Vereinsstammdaten</h2>
              <form className="dt-form admin-form" onSubmit={saveOrganization}>
                <label className="dt-field"><span className="dt-field__label">Vereinsname</span><input className="dt-input" required maxLength={200} value={organizationDraft.name} onChange={(event) => setOrganizationDraft({ ...organizationDraft, name: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Abkürzung</span><input className="dt-input" maxLength={40} value={organizationDraft.abbreviation} onChange={(event) => setOrganizationDraft({ ...organizationDraft, abbreviation: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Rechtlicher Name</span><input className="dt-input" maxLength={250} value={organizationDraft.legalName} onChange={(event) => setOrganizationDraft({ ...organizationDraft, legalName: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Kontakt-E-Mail</span><input className="dt-input" type="email" maxLength={320} value={organizationDraft.contactEmail} onChange={(event) => setOrganizationDraft({ ...organizationDraft, contactEmail: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Adresse</span><textarea className="dt-input" maxLength={1000} rows={3} value={organizationDraft.address} onChange={(event) => setOrganizationDraft({ ...organizationDraft, address: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Zeitzone</span><input className="dt-input" required value={organizationDraft.timeZone} onChange={(event) => setOrganizationDraft({ ...organizationDraft, timeZone: event.target.value })} disabled={!canWrite} /></label>
                <label className="dt-field"><span className="dt-field__label">Sprache</span><input className="dt-input" required maxLength={10} value={organizationDraft.language} onChange={(event) => setOrganizationDraft({ ...organizationDraft, language: event.target.value })} disabled={!canWrite} /></label>
                <div className="admin-field-wide">
                  <h3>SEPA-Lastschriften</h3>
                  <p className="dt-muted">Diese Gläubigerangaben werden für die Erzeugung von SEPA-Lastschriftdateien in Beitragsläufen verwendet.</p>
                </div>
                <div className={`dt-field${sepaErrors.creditorIdentifier ? ' is-error' : ''}`}>
                  <label className="dt-field__label" htmlFor="sepa-creditor-identifier">Gläubiger-ID</label>
                  <input
                    id="sepa-creditor-identifier"
                    className={`dt-input${sepaErrors.creditorIdentifier ? ' is-error' : ''}`}
                    maxLength={35}
                    placeholder="DE98ZZZ09999999999"
                    value={organizationDraft.sepaCreditorIdentifier}
                    onChange={(event) => updateOrganizationField('sepaCreditorIdentifier', event.target.value, 'creditorIdentifier')}
                    disabled={!canWrite}
                    aria-invalid={sepaErrors.creditorIdentifier ? true : undefined}
                    aria-describedby={sepaErrors.creditorIdentifier ? 'sepa-creditor-id-error' : undefined}
                  />
                  {sepaErrors.creditorIdentifier && <span className="dt-field__error" id="sepa-creditor-id-error" role="alert">{sepaErrors.creditorIdentifier}</span>}
                </div>
                <div className={`dt-field${sepaErrors.creditorIban ? ' is-error' : ''}`}>
                  <label className="dt-field__label" htmlFor="sepa-creditor-iban">Gläubiger-IBAN</label>
                  <input
                    id="sepa-creditor-iban"
                    className={`dt-input${sepaErrors.creditorIban ? ' is-error' : ''}`}
                    placeholder="DE89370400440532013000"
                    value={organizationDraft.sepaCreditorIban}
                    onChange={(event) => updateOrganizationField('sepaCreditorIban', event.target.value, 'creditorIban')}
                    disabled={!canWrite}
                    aria-invalid={sepaErrors.creditorIban ? true : undefined}
                    aria-describedby={sepaErrors.creditorIban ? 'sepa-creditor-iban-error' : undefined}
                  />
                  {sepaErrors.creditorIban && <span className="dt-field__error" id="sepa-creditor-iban-error" role="alert">{sepaErrors.creditorIban}</span>}
                </div>
                <div className="dt-field">
                  <label className="dt-field__label" htmlFor="sepa-creditor-name">Gläubigername</label>
                  <input
                    id="sepa-creditor-name"
                    className="dt-input"
                    placeholder={organizationDraft.name || 'Vereinsname'}
                    value={organizationDraft.sepaCreditorName}
                    onChange={(event) => updateOrganizationField('sepaCreditorName', event.target.value)}
                    disabled={!canWrite}
                    aria-describedby="sepa-creditor-name-note"
                  />
                  <span className="dt-field__note" id="sepa-creditor-name-note">Ohne Angabe wird der Vereinsname verwendet.</span>
                </div>
                <div className={`dt-field${sepaErrors.creditorBic ? ' is-error' : ''}`}>
                  <label className="dt-field__label" htmlFor="sepa-creditor-bic">Gläubiger-BIC</label>
                  <input
                    id="sepa-creditor-bic"
                    className={`dt-input${sepaErrors.creditorBic ? ' is-error' : ''}`}
                    maxLength={11}
                    placeholder="GENODEF1XXX"
                    value={organizationDraft.sepaCreditorBic}
                    onChange={(event) => updateOrganizationField('sepaCreditorBic', event.target.value, 'creditorBic')}
                    disabled={!canWrite}
                    aria-invalid={sepaErrors.creditorBic ? true : undefined}
                    aria-describedby={sepaErrors.creditorBic ? 'sepa-creditor-bic-error' : 'sepa-creditor-bic-note'}
                  />
                  {sepaErrors.creditorBic && <span className="dt-field__error" id="sepa-creditor-bic-error" role="alert">{sepaErrors.creditorBic}</span>}
                  <span className="dt-field__note" id="sepa-creditor-bic-note">Optional; 8 oder 11 Zeichen.</span>
                </div>
                <div className={`dt-field${sepaErrors.leadDays ? ' is-error' : ''}`}>
                  <label className="dt-field__label" htmlFor="sepa-lead-days">Vorabfrist in Kalendertagen</label>
                  <input
                    id="sepa-lead-days"
                    className={`dt-input${sepaErrors.leadDays ? ' is-error' : ''}`}
                    type="number"
                    min={0}
                    max={365}
                    placeholder="14"
                    value={organizationDraft.sepaPreNotificationLeadDays}
                    onChange={(event) => updateOrganizationField('sepaPreNotificationLeadDays', event.target.value, 'leadDays')}
                    disabled={!canWrite}
                    aria-invalid={sepaErrors.leadDays ? true : undefined}
                    aria-describedby={sepaErrors.leadDays ? 'sepa-lead-days-error' : 'sepa-lead-days-note'}
                  />
                  {sepaErrors.leadDays && <span className="dt-field__error" id="sepa-lead-days-error" role="alert">{sepaErrors.leadDays}</span>}
                  <span className="dt-field__note" id="sepa-lead-days-note">Ohne Angabe gelten 14 Kalendertage.</span>
                </div>
                {canWrite && <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Änderungen speichern</button></div>}
              </form>
              <section className="dt-organization-logo-card" aria-labelledby="organization-logo-heading">
                <h3 id="organization-logo-heading">Vereinslogo</h3>
                <p>Das Logo wird im Markenbereich der Vereinsverwaltung, in der Mitglieder-App und öffentlich auf den Anmeldeseiten angezeigt. Das WeVerein-App-Icon bleibt davon unabhängig.</p>
                <OrganizationLogoView
                  organizationName={organization.name}
                  organizationLogoUrl={organizationLogoUrl}
                  organizationLogoError={organizationLogoError}
                  preview
                />
                {canWrite && <form className="dt-organization-logo-form" onSubmit={saveOrganizationLogo}>
                  <label className="dt-field" htmlFor="organization-logo-file">
                    <span className="dt-field__label">Logo-Datei</span>
                    <input
                      id="organization-logo-file"
                      key={logoInputVersion}
                      className="dt-input"
                      type="file"
                      accept="image/png,image/jpeg,image/webp"
                      onChange={(event) => {
                        setLogoFile(event.target.files?.[0] ?? null)
                        setLogoError('')
                      }}
                      disabled={logoSaving}
                    />
                  </label>
                  {logoError && <p className="dt-error" role="alert">{logoError}</p>}
                  <div className="dt-organization-logo-actions">
                    <button className="dt-btn dt-btn--primary" type="submit" disabled={logoSaving || !logoFile}>
                      {logoSaving ? 'Logo wird gespeichert' : organizationLogoUrl ? 'Logo ersetzen' : 'Logo hinzufügen'}
                    </button>
                    {organizationLogoUrl && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void removeOrganizationLogo()} disabled={logoSaving}>Logo entfernen</button>}
                  </div>
                </form>}
              </section>
            </section>
            <section className="dt-card" aria-labelledby="locations-heading">
              <h2 id="locations-heading">Orte</h2>
              <p className="dt-muted">Zentrale Orte der Organisation für Termine, Sitzungen und Kurse. Die angebotenen Orte können in den Eingabefeldern überschrieben werden.</p>
              {canWrite && <form className="dt-form admin-form" onSubmit={saveLocation}>
                <label className="dt-field"><span className="dt-field__label">Name des Ortes</span><input className="dt-input" required maxLength={200} value={locationDraft.name} onChange={(event) => setLocationDraft({ ...locationDraft, name: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Adresse</span><input className="dt-input" maxLength={500} value={locationDraft.address} onChange={(event) => setLocationDraft({ ...locationDraft, address: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Kapazität</span><input className="dt-input" type="number" min={1} value={locationDraft.capacity} onChange={(event) => setLocationDraft({ ...locationDraft, capacity: event.target.value })} /></label>
                <label className="dt-check"><input type="checkbox" checked={locationDraft.isActive} onChange={(event) => setLocationDraft({ ...locationDraft, isActive: event.target.checked })} />Aktiv</label>
                <label className="dt-check"><input type="checkbox" checked={locationDraft.isBookable} onChange={(event) => setLocationDraft({ ...locationDraft, isBookable: event.target.checked })} />Buchbar</label>
                <div className="admin-form-actions">
                  <button className="dt-btn dt-btn--primary" type="submit" disabled={locationSaving}>{locationSaving ? 'Ort wird gespeichert' : 'Ort speichern'}</button>
                  {locationDraft.locationId && <button className="dt-btn dt-btn--secondary" type="button" disabled={locationSaving} onClick={() => startLocationEdit()}>Abbrechen</button>}
                </div>
              </form>}
              <div className="dt-table-scroll"><table className="dt-table">
                <thead><tr><th>Name</th><th>Adresse</th><th>Kapazität</th><th>Status</th><th>Buchbar</th>{canWrite && <th>Aktionen</th>}</tr></thead>
                <tbody>{locations.map((location) => <tr key={location.locationId}>
                  <td className="dt-cell-strong">{location.name}</td>
                  <td>{location.address ?? '–'}</td>
                  <td>{location.capacity ?? '–'}</td>
                  <td><span className={`dt-badge ${location.isActive ? 'dt-badge--green' : 'dt-badge--neutral'}`}>{location.isActive ? 'Aktiv' : 'Inaktiv'}</span></td>
                  <td>{location.isBookable ? 'Ja' : 'Nein'}</td>
                  {canWrite && <td><button className="dt-btn dt-btn--secondary" type="button" onClick={() => startLocationEdit(location)}>Bearbeiten</button></td>}
                </tr>)}
                {locations.length === 0 && <tr><td colSpan={canWrite ? 6 : 5}>Keine Orte angelegt.</td></tr>}</tbody>
              </table></div>
            </section>
            </>
          )}

          {!loading && section === 'administrators' && (
            <>
              {canWrite && (
                <section className="dt-card">
                  <h2>Administrationskonto einladen</h2>
                  <form className="dt-form admin-form" onSubmit={inviteAdministrator}>
                    <label className="dt-field"><span className="dt-field__label">E-Mail-Adresse</span><input className="dt-input" type="email" required maxLength={320} value={inviteDraft.email} onChange={(event) => setInviteDraft({ ...inviteDraft, email: event.target.value })} /></label>
                    <label className="dt-field"><span className="dt-field__label">Vorname</span><input className="dt-input" maxLength={100} value={inviteDraft.firstName} onChange={(event) => setInviteDraft({ ...inviteDraft, firstName: event.target.value })} /></label>
                    <label className="dt-field"><span className="dt-field__label">Nachname</span><input className="dt-input" maxLength={100} value={inviteDraft.lastName} onChange={(event) => setInviteDraft({ ...inviteDraft, lastName: event.target.value })} /></label>
                    {canManageRoles && <fieldset className="admin-checklist admin-field-wide"><legend className="dt-field__label">Rollen</legend>
                      {roles.map((role) => <label className="dt-check" key={role.roleId}><input type="checkbox" disabled={!canManageRole(role)} checked={inviteRoleIds.includes(role.roleId)} onChange={() => setInviteRoleIds(toggleValue(inviteRoleIds, role.roleId))} />{role.name}</label>)}
                      {roles.length === 0 && <p>Es sind noch keine Rollen angelegt.</p>}
                    </fieldset>}
                    <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Einladung erstellen</button></div>
                  </form>
                  {inviteLink && <label className="dt-field admin-invite-link"><span className="dt-field__label">Einladungslink</span><input className="dt-input" readOnly value={inviteLink} onFocus={(event) => event.currentTarget.select()} /></label>}
                </section>
              )}
              <section className="dt-tablecard">
                <div className="dt-tablecard__head"><span>Administrationskonten</span><span>{administrators.length} Konten</span></div>
                <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>E-Mail</th><th>Name</th><th>Status</th><th>Rollen</th><th>Letzte Anmeldung</th>{canWrite && <th>Aktionen</th>}</tr></thead>
                  <tbody>{administrators.map((administrator) => <tr key={administrator.administratorId}>
                    <td>{administrator.email}</td><td>{[administrator.firstName, administrator.lastName].filter(Boolean).join(' ') || '–'}</td>
                    <td>{administrator.status === 'Active' ? 'Aktiv' : 'Deaktiviert'}</td><td>{roleNames(administrator.roleIds, roles)}</td>
                    <td>{administrator.lastLoginAt ? new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium' }).format(new Date(administrator.lastLoginAt)) : 'Noch keine Anmeldung'}</td>
                    {canWrite && <td><div className="admin-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => editAdministrator(administrator)}>Verwalten</button>{administrator.email.toLowerCase() !== email.toLowerCase() && <button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setDeleteAdministrator(administrator) }}>Löschen</button>}</div></td>}
                  </tr>)}</tbody>
                </table></div>
              </section>
              <section className="dt-tablecard">
                <div className="dt-tablecard__head"><span>Offene Einladungen</span><span>{invitations.length} Einladungen</span></div>
                <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>E-Mail</th><th>Gültig bis</th><th>Rollen</th>{canWrite && <th>Aktionen</th>}</tr></thead><tbody>
                  {invitations.map((invitation) => <tr key={invitation.administratorInvitationId}><td>{invitation.email}</td><td>{new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium' }).format(new Date(invitation.expiresAt))}</td><td>{roleNames(invitation.roleIds, roles)}</td>{canWrite && <td>{invitation.roleIds.every((id) => roles.some((role) => role.roleId === id && canManageRole(role))) && <button className="dt-btn dt-btn--danger" type="button" onClick={() => setRevokeInvitation(invitation)}>Zurückziehen</button>}</td>}</tr>)}
                  {invitations.length === 0 && <tr><td colSpan={canWrite ? 4 : 3}>Keine offenen Einladungen.</td></tr>}
                </tbody></table></div>
              </section>
            </>
          )}

          {!loading && section === 'roles' && (
            <>
              {canManageRoles && (
                <section className="dt-card">
                  <h2>{editingRoleId ? 'Rolle bearbeiten' : 'Rolle anlegen'}</h2>
                  <form className="dt-form admin-form" onSubmit={saveRole}>
                    <label className="dt-field"><span className="dt-field__label">Rollenname</span><input className="dt-input" required maxLength={100} value={roleDraft.name} onChange={(event) => setRoleDraft({ ...roleDraft, name: event.target.value })} /></label>
                    <fieldset className="admin-checklist admin-field-wide"><legend className="dt-field__label">Berechtigungen</legend>
                      {permissionOptions.map(([permission, label]) => <label className="dt-check" key={permission}><input type="checkbox" disabled={!canAssignPermission(permission)} checked={roleDraft.permissions.includes(permission)} onChange={() => setRoleDraft({ ...roleDraft, permissions: toggleValue(roleDraft.permissions, permission) })} />{label}</label>)}
                    </fieldset>
                    <div className="admin-form-actions">
                      <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{editingRoleId ? 'Änderung prüfen' : 'Rolle anlegen'}</button>
                      {editingRoleId && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => startRoleEdit()}>Abbrechen</button>}
                    </div>
                  </form>
                </section>
              )}
              <section className="dt-tablecard">
                <div className="dt-tablecard__head"><span>Rollen</span><span>{roles.length} Rollen</span></div>
                <div className="dt-table-scroll"><table className="dt-table admin-role-table"><thead><tr><th className="admin-role-name">Name</th><th>Berechtigungen</th>{canManageRoles && <th className="admin-role-actions-column">Aktionen</th>}</tr></thead><tbody>
                  {roles.map((role) => <tr key={role.roleId}><td>{role.name}{role.isSystemRole && <span className="dt-muted"> (Systemrolle)</span>}</td><td>{role.permissions.map((permission) => permissionOptions.find(([value]) => value === permission)?.[1] ?? permission).join(', ')}</td>
                    {canManageRoles && <td><div className="admin-actions">{!role.isSystemRole && canManageRole(role) && <><button className="dt-btn dt-btn--secondary" type="button" onClick={() => startRoleEdit(role)}>Bearbeiten</button><button className="dt-btn dt-btn--danger" type="button" onClick={() => setDeleteRole(role)}>Löschen</button></>}</div></td>}</tr>)}
                  {roles.length === 0 && <tr><td colSpan={canManageRoles ? 3 : 2}>Keine Rollen angelegt.</td></tr>}
                </tbody></table></div>
              </section>
            </>
          )}

          {!loading && section === 'groups' && (
            <>
              {(() => {
                const editingGroup = groups.find((group) => group.groupId === editingGroupId)
                return canWrite && (
                <section className="dt-card">
                  <h2>{editingGroup?.isMainGroup ? 'Beitragsgruppe Hauptverein' : editingGroupId ? 'Gruppe bearbeiten' : 'Gruppe anlegen'}</h2>
                  <form className="dt-form admin-form" onSubmit={saveGroup}>
                    {!editingGroup?.isMainGroup && <>
                      <label className="dt-field"><span className="dt-field__label">Gruppenname</span><input className="dt-input" required maxLength={200} value={groupDraft.name} onChange={(event) => setGroupDraft({ ...groupDraft, name: event.target.value })} /></label>
                      <label className="dt-field"><span className="dt-field__label">Übergeordnete Gruppe</span><select className="dt-input" value={groupDraft.parentGroupId} onChange={(event) => setGroupDraft({ ...groupDraft, parentGroupId: event.target.value })}><option value="">Keine übergeordnete Gruppe</option>{groups.filter((group) => group.isActive && group.groupId !== editingGroupId).map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}</select></label>
                      <label className="dt-field admin-field-wide"><span className="dt-field__label">Beschreibung</span><textarea className="dt-input" maxLength={2000} rows={3} value={groupDraft.description} onChange={(event) => setGroupDraft({ ...groupDraft, description: event.target.value })} /></label>
                      <div className="dt-field admin-field-wide">
                        <label className="dt-field__label" htmlFor="group-sport-division-code">BLSV-Spartenkennzeichen</label>
                        <input id="group-sport-division-code" className="dt-input" maxLength={50} pattern="[^,]*" title="Das Kennzeichen darf kein Komma enthalten." aria-describedby="group-sport-division-hint" value={groupDraft.sportDivisionCode} onChange={(event) => setGroupDraft({ ...groupDraft, sportDivisionCode: event.target.value })} />
                        <p id="group-sport-division-hint" className="dt-muted">Verwenden Sie genau das Kürzel, das in verein360 unter Verbandsmeldungen, Fachverbandszuordnung hinterlegt ist. Ohne Kennzeichen wird die Gruppe nicht gemeldet.</p>
                        {editingGroup?.suggestedSportDivisionCode && editingGroup.suggestedSportDivisionCode !== groupDraft.sportDivisionCode && <div><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setGroupDraft({ ...groupDraft, sportDivisionCode: editingGroup.suggestedSportDivisionCode ?? '' })}>Vorschlag {editingGroup.suggestedSportDivisionCode} übernehmen</button></div>}
                      </div>
                    </>}
                    {editingGroup?.isMainGroup
                      ? <label className="dt-field"><span className="dt-field__label">Beitragsgruppe</span>
                          <select className="dt-input" aria-label="Beitragsgruppe" value={groupDraft.contributionGroupId} onChange={(event) => setGroupDraft({ ...groupDraft, contributionGroupId: event.target.value })}>
                            <option value="">Keine Beitragsgruppe</option>
                            {contributionGroups.filter((group) => group.scope === 'Main').map((group) => <option key={group.contributionGroupId} value={group.contributionGroupId}>{group.name}</option>)}
                          </select>
                        </label>
                      : editingGroupId && <fieldset className="dt-field admin-field-wide">
                          <legend className="dt-field__label">Beitragsgruppen</legend>
                          <p className="dt-muted">Ein Gruppenbeitrag kann genau einer Gruppe zugeordnet werden.</p>
                          {contributionGroups.filter((group) => group.scope === 'Group').length === 0
                            ? <p className="dt-muted">Keine Gruppenbeiträge vorhanden.</p>
                            : contributionGroups.filter((group) => group.scope === 'Group').map((contribution) => (
                                <label className="dt-check" key={contribution.contributionGroupId}>
                                  <input
                                    type="checkbox"
                                    checked={groupDraft.contributionGroupIds.includes(contribution.contributionGroupId)}
                                    onChange={(event) => setGroupDraft({
                                      ...groupDraft,
                                      contributionGroupIds: event.target.checked
                                        ? [...groupDraft.contributionGroupIds, contribution.contributionGroupId]
                                        : groupDraft.contributionGroupIds.filter((id) => id !== contribution.contributionGroupId),
                                    })}
                                  />
                                  {contribution.name}
                                </label>
                              ))}
                        </fieldset>}
                    {!editingGroup?.isMainGroup && <>
                      <label className="dt-check"><input type="checkbox" checked={groupDraft.isActive} onChange={(event) => setGroupDraft({ ...groupDraft, isActive: event.target.checked })} />Gruppe ist aktiv</label>
                      <label className="dt-check"><input type="checkbox" checked={groupDraft.showInAdmissionForm} onChange={(event) => setGroupDraft({ ...groupDraft, showInAdmissionForm: event.target.checked })} />Im Aufnahmeformular anbieten</label>
                      <label className="dt-check"><input type="checkbox" checked={groupDraft.isClubAssociationRelevant} onChange={(event) => setGroupDraft({ ...groupDraft, isClubAssociationRelevant: event.target.checked })} />Relevant für Verbandsmeldung</label>
                    </>}
                    <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{editingGroup?.isMainGroup ? 'Beitragsgruppe speichern' : editingGroupId ? 'Gruppe speichern' : 'Gruppe anlegen'}</button>{editingGroupId && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => startGroupEdit()}>Abbrechen</button>}</div>
                  </form>
                </section>
                )
              })()}
              <section className="dt-tablecard" aria-label="Gruppenliste">
                <div className="dt-tablecard__head"><span>Gruppen</span><span>{groups.length} Gruppen</span></div>
                {groups.length === 0 ? <p className="dt-muted">Keine Gruppen angelegt.</p> : <>
                  <div className="dt-table-scroll admin-group-table"><table className="dt-table"><thead><tr><th>Name</th><th>Beschreibung</th><th>Übergeordnet</th><th>Status</th><th>Beitragsgruppen</th><th>Aufnahmeformular</th><th>Verbandsmeldung</th><th>BLSV-Sparte</th><th>Zuordnungen</th>{canWrite && <th>Aktionen</th>}</tr></thead><tbody>
                    {groups.map((group) => <tr key={group.groupId}><td>{group.name}{group.isMainGroup && <span className="dt-muted"> (Vereinsmitgliedschaft)</span>}</td><td>{group.description || '–'}</td><td>{groups.find((item) => item.groupId === group.parentGroupId)?.name ?? '–'}</td><td>{group.isActive ? 'Aktiv' : 'Deaktiviert'}</td><td>{group.contributionGroupNames?.length ? group.contributionGroupNames.join(', ') : group.contributionGroupName ?? contributionGroups.find((item) => item.contributionGroupId === group.contributionGroupId)?.name ?? '–'}</td><td>{group.showInAdmissionForm ? 'Ja' : 'Nein'}</td><td>{group.isMainGroup ? 'Nein' : group.isClubAssociationRelevant ? 'Ja' : 'Nein'}</td><td>{group.sportDivisionCode || '–'}</td><td><button className="dt-btn dt-btn--secondary" type="button" onClick={() => openGroupAssignments(group.groupId)}>Zuordnungen ({group.groupId === selectedGroupId ? groupAssignments.length : 'anzeigen'})</button></td>
                      {canWrite && <td className="admin-actions">{group.isMainGroup ? <><span className="dt-muted">Folgt der Mitgliedschaft</span>{' '}<button className="dt-btn dt-btn--secondary" type="button" onClick={() => startGroupEdit(group)}>Beitragsgruppe festlegen</button></> : <><button className="dt-btn dt-btn--secondary" type="button" onClick={() => startGroupEdit(group)}>Bearbeiten</button><button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setDeleteGroup({ group, confirmationRequired: false }) }}>Löschen</button></>}</td>}</tr>)}
                  </tbody></table></div>
                  <ul className="admin-group-cards" aria-label="Gruppen">
                    {groups.map((group) => <li key={group.groupId} className="admin-group-card" aria-label={group.name}>
                      <div className="admin-group-card__head">
                        <div className="admin-group-card__title">
                          <h3>{group.name}{group.isMainGroup && <span className="dt-muted"> (Vereinsmitgliedschaft)</span>}</h3>
                          {group.description && <p className="dt-muted">{group.description}</p>}
                        </div>
                        {canWrite && !group.isMainGroup && <details className="admin-group-menu" open={groupMenuId === group.groupId} onToggle={(event) => setGroupMenuId(event.currentTarget.open ? group.groupId : (current) => current === group.groupId ? null : current)}>
                          <summary className="dt-iconbtn admin-group-menu__trigger" aria-label={`Weitere Aktionen für ${group.name}`} title="Weitere Aktionen"><NavigationIcon name="more" /></summary>
                          <div className="admin-group-menu__list">
                            <button type="button" onClick={() => { setGroupMenuId(null); startGroupEdit(group) }}>Bearbeiten</button>
                            <button type="button" className="dt-error" onClick={() => { setGroupMenuId(null); setError(''); setDeleteGroup({ group, confirmationRequired: false }) }}>Löschen</button>
                          </div>
                        </details>}
                      </div>
                      <dl className="admin-group-card__meta">
                        <div><dt>Status</dt><dd>{group.isActive ? 'Aktiv' : 'Deaktiviert'}</dd></div>
                        <div><dt>Beitragsgruppen</dt><dd>{group.contributionGroupNames?.length ? group.contributionGroupNames.join(', ') : group.contributionGroupName ?? contributionGroups.find((item) => item.contributionGroupId === group.contributionGroupId)?.name ?? '–'}</dd></div>
                        <div><dt>Aufnahmeformular</dt><dd>{group.showInAdmissionForm ? 'Ja' : 'Nein'}</dd></div>
                        <div><dt>Verbandsmeldung</dt><dd>{group.isMainGroup ? 'Nein' : group.isClubAssociationRelevant ? 'Ja' : 'Nein'}</dd></div>
                        <div><dt>BLSV-Sparte</dt><dd>{group.sportDivisionCode || '–'}</dd></div>
                        <div><dt>Übergeordnet</dt><dd>{groups.find((item) => item.groupId === group.parentGroupId)?.name ?? '–'}</dd></div>
                      </dl>
                      <div className="admin-group-card__actions">
                        <button className="dt-btn dt-btn--secondary" type="button" onClick={() => openGroupAssignments(group.groupId)}>Zuordnungen ({group.groupId === selectedGroupId ? groupAssignments.length : 'anzeigen'})</button>
                        {canWrite && (group.isMainGroup
                          ? <span className="dt-muted">Folgt der Mitgliedschaft</span>
                          : <>
                              <button className="dt-btn dt-btn--secondary" type="button" onClick={() => startGroupEdit(group)}>Bearbeiten</button>
                              <button className="dt-btn dt-btn--danger" type="button" onClick={() => { setError(''); setDeleteGroup({ group, confirmationRequired: false }) }}>Löschen</button>
                            </>)}
                      </div>
                    </li>)}
                  </ul>
                </>}
              </section>
              {selectedGroupId && (() => {
                const selectedGroup = groups.find((group) => group.groupId === selectedGroupId)
                const isMainGroup = selectedGroup?.isMainGroup === true
                return (
                <section className="dt-card admin-assignment-card">
                  <h2>Zuordnungen: {selectedGroup?.name ?? 'Gruppe'}</h2>
                  {canWrite && selectedGroup?.isActive && !isMainGroup && (
                    <>
                      <form className="admin-assignment-search" onSubmit={loadMembers}>
                        <label className="dt-field"><span className="dt-field__label">Personentyp</span><select className="dt-input" value={assignmentPersonType} onChange={(event) => setAssignmentPersonType(event.target.value as 'Member' | 'Administrator')}><option value="Administrator">Administrierende</option>{canReadMembers && <option value="Member">Mitglieder</option>}</select></label>
                        {assignmentPersonType === 'Member' && canReadMembers && <><label className="dt-field"><span className="dt-field__label">Mitglied suchen</span><input className="dt-input" type="search" value={memberSearch} onChange={(event) => setMemberSearch(event.target.value)} /></label><button className="dt-btn dt-btn--secondary" type="submit" disabled={saving}>Mitglieder suchen</button></>}
                      </form>
                      <form className="admin-assignment-add" onSubmit={assignPerson}>
                        <label className="dt-field"><span className="dt-field__label">Zuordnungsperson</span>
                          <select className="dt-input" required value={selectedPersonId} onChange={(event) => setSelectedPersonId(event.target.value)}>
                            <option value="">Person auswählen</option>
                            {assignmentPersonType === 'Administrator'
                              ? administrators.filter((person) => person.status === 'Active').map((person) => <option key={person.administratorId} value={person.administratorId}>{[person.firstName, person.lastName].filter(Boolean).join(' ') || person.email}</option>)
                              : memberOptions.map((person) => <option key={person.memberId} value={person.memberId}>{personName(person)}</option>)}
                          </select>
                        </label>
                        <label className="dt-field"><span className="dt-field__label">Gültig ab</span><input className="dt-input" aria-label="Gültig ab" type="date" required value={assignmentValidFrom} onChange={(event) => setAssignmentValidFrom(event.target.value)} /></label>
                        <button className="dt-btn dt-btn--primary" type="submit" disabled={saving || !selectedPersonId || !assignmentValidFrom}>Zuordnen</button>
                      </form>
                    </>
                  )}
                  <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Typ</th><th>Person</th>{canWrite && <th>Aktionen</th>}</tr></thead><tbody>
                    {groupAssignments.map((assignment) => {
                      const person = assignment.personType === 'Administrator'
                        ? administrators.find((item) => item.administratorId === assignment.personId)
                        : memberOptions.find((item) => item.memberId === assignment.personId)
                      const name = assignment.personName || (assignment.personType === 'Administrator'
                        ? person && 'email' in person ? [person.firstName, person.lastName].filter(Boolean).join(' ') || person.email : assignment.personId
                        : person && 'memberType' in person ? personName(person) : assignment.personId)
                      const detail = assignment.personDetail
                      return <tr key={assignment.groupAssignmentId}><td>{assignment.personType === 'Member' ? 'Mitglied' : 'Administrierende'}</td><td>{assignment.personType === 'Member' && canReadMembers
                        ? <button className="member-link" type="button" onClick={() => onOpenMember(assignment.personId)}>{name}</button>
                        : <span>{name}</span>}{detail && <span className="dt-muted"> · {detail}</span>}{assignment.validFrom && ` · gültig ab ${assignment.validFrom}`}{assignment.validUntil && ` bis ${assignment.validUntil}`}</td>{canWrite && !isMainGroup && <td className="admin-actions">{!assignment.validUntil && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setError(''); setAssignmentValidUntil(localToday()); setEndingAssignment(assignment) }}>Beenden</button>}<button className="dt-btn dt-btn--secondary" type="button" onClick={() => void removeAssignment(assignment)}>Zuordnung entfernen</button></td>}{canWrite && isMainGroup && <td className="dt-muted">Folgt der Mitgliedschaft</td>}</tr>
                    })}
                    {groupAssignments.length === 0 && <tr><td colSpan={canWrite ? 3 : 2}>Keine Zuordnungen vorhanden.</td></tr>}
                  </tbody></table></div>
                  {isMainGroup && <p className="dt-hint">Die Zugehörigkeit zum Hauptverein entsteht mit dem Eintrittsdatum und endet mit dem Austritt. Sie wird im Mitgliederprofil gepflegt.</p>}
                </section>
                )
              })()}
            </>
          )}

          {!loading && section === 'customFields' && (
            <>
              {canWrite && (
                <section className="dt-card">
                  <h2>{editingFieldId ? 'Individuelles Feld bearbeiten' : 'Individuelles Feld anlegen'}</h2>
                  <form className="dt-form admin-form" onSubmit={saveCustomField}>
                    <label className="dt-field"><span className="dt-field__label">Datensatztyp</span><select className="dt-input" value={fieldDraft.entityType} onChange={(event) => setFieldDraft({ ...fieldDraft, entityType: event.target.value })}>{entityTypes.map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
                    <label className="dt-field"><span className="dt-field__label">Bezeichnung</span><input className="dt-input" required maxLength={200} value={fieldDraft.label} onChange={(event) => setFieldDraft({ ...fieldDraft, label: event.target.value })} /></label>
                    <label className="dt-field"><span className="dt-field__label">Feldtyp</span><select className="dt-input" value={fieldDraft.fieldType} onChange={(event) => setFieldDraft({ ...fieldDraft, fieldType: event.target.value })}>{fieldTypes.map((fieldType) => <option key={fieldType} value={fieldType}>{fieldType}</option>)}</select></label>
                    <label className="dt-field"><span className="dt-field__label">Sortierung</span><input className="dt-input" type="number" min={0} required value={fieldDraft.sortOrder} onChange={(event) => setFieldDraft({ ...fieldDraft, sortOrder: Number(event.target.value) })} /></label>
                    <label className="dt-check"><input type="checkbox" checked={fieldDraft.isRequired} onChange={(event) => setFieldDraft({ ...fieldDraft, isRequired: event.target.checked })} />Pflichtfeld</label>
                    <label className="dt-check"><input type="checkbox" checked={fieldDraft.isVisibleInPortal} onChange={(event) => setFieldDraft({ ...fieldDraft, isVisibleInPortal: event.target.checked })} />Im Mitgliederbereich sichtbar</label>
                    <div className="admin-form-actions"><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>{editingFieldId ? 'Feld speichern' : 'Feld anlegen'}</button>{editingFieldId && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => startFieldEdit()}>Abbrechen</button>}</div>
                  </form>
                </section>
              )}
              <section className="dt-tablecard">
                <div className="dt-tablecard__head"><span>Individuelle Felder</span><span>{customFields.length} Felder</span></div>
                <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Datensatztyp</th><th>Bezeichnung</th><th>Typ</th><th>Pflichtfeld</th><th>Mitgliederbereich</th><th>Sortierung</th>{canWrite && <th>Aktionen</th>}</tr></thead><tbody>
                  {customFields.map((field) => <tr key={field.customFieldId}><td>{entityTypes.find(([value]) => value === field.entityType)?.[1] ?? field.entityType}</td><td>{field.label}</td><td>{field.fieldType}</td><td>{field.isRequired ? 'Ja' : 'Nein'}</td><td>{field.isVisibleInPortal ? 'Sichtbar' : 'Nicht sichtbar'}</td><td>{field.sortOrder}</td>{canWrite && <td className="admin-actions"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => startFieldEdit(field)}>Bearbeiten</button><button className="dt-btn dt-btn--danger" type="button" onClick={() => setDeleteField(field)}>Löschen</button></td>}</tr>)}
                  {customFields.length === 0 && <tr><td colSpan={canWrite ? 7 : 6}>Keine individuellen Felder angelegt.</td></tr>}
                </tbody></table></div>
              </section>
            </>
          )}
        </div>
      </main>

      {selectedAdministrator && (
        <div className="dt-backdrop" onClick={() => setSelectedAdministrator(null)}>
          <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="administrator-dialog-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="administrator-dialog-title">Administrationskonto verwalten</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => setSelectedAdministrator(null)}>Schließen</button></header>
            <form className="dt-form" onSubmit={saveAdministrator}>
              <div className="dt-modal__body">
                <p>{selectedAdministrator.email}</p>
                <label className="dt-field"><span className="dt-field__label">Vorname</span><input className="dt-input" maxLength={100} value={administratorDraft.firstName} onChange={(event) => setAdministratorDraft({ ...administratorDraft, firstName: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Nachname</span><input className="dt-input" maxLength={100} value={administratorDraft.lastName} onChange={(event) => setAdministratorDraft({ ...administratorDraft, lastName: event.target.value })} /></label>
                <label className="dt-field"><span className="dt-field__label">Kontostatus</span><select className="dt-input" value={administratorDraft.status} onChange={(event) => setAdministratorDraft({ ...administratorDraft, status: event.target.value })}><option value="Active">Aktiv</option><option value="Inactive">Deaktiviert</option></select></label>
                <fieldset className="admin-checklist"><legend className="dt-field__label">Rollen</legend>{roles.map((role) => <label className="dt-check" key={role.roleId}><input type="checkbox" disabled={!canManageRole(role)} checked={administratorDraft.roleIds.includes(role.roleId)} onChange={() => setAdministratorDraft({ ...administratorDraft, roleIds: toggleValue(administratorDraft.roleIds, role.roleId) })} />{role.name}</label>)}</fieldset>
                <label className="dt-check"><input type="checkbox" disabled={!canManageRoles} checked={administratorDraft.hasDirectRoleManagementPermission} onChange={(event) => setAdministratorDraft({ ...administratorDraft, hasDirectRoleManagementPermission: event.target.checked })} />Rollenverwaltung direkt vergeben</label>
                {error && <p className="dt-error" role="alert">{error}</p>}
              </div>
              <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setSelectedAdministrator(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Änderungen speichern</button></footer>
            </form>
          </section>
        </div>
      )}

      {deleteAdministrator && (
        <div className="dt-backdrop" onClick={() => { setError(''); setDeleteAdministrator(null) }}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-administrator-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="delete-administrator-title">Administrationskonto löschen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => { setError(''); setDeleteAdministrator(null) }}>Schließen</button></header>
            <div className="dt-modal__body">
              <p>Möchten Sie das Administrationskonto „{deleteAdministrator.email}“ löschen?</p>
              <p className="dt-muted">Das Konto kann sich danach nicht mehr anmelden. Rollen, Gruppen- und Kursleitungszuordnungen werden entfernt; Änderungsprotokoll und Daten bleiben erhalten.</p>
              {error && <p className="dt-error" role="alert">{error}</p>}
            </div>
            <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setError(''); setDeleteAdministrator(null) }}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => void confirmAdministratorDeletion()}>Konto löschen</button></footer>
          </section>
        </div>
      )}

      {rolePreview && (
        <div className="dt-backdrop" onClick={() => setRolePreview(null)}>
          <section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="role-preview-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="role-preview-title">Rollenänderung prüfen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => setRolePreview(null)}>Schließen</button></header>
            <div className="dt-modal__body">
              <p>Rolle: {roleDraft.name}</p>
              <p>Hinzugefügt: {rolePreview.addedPermissions.map((permission) => permissionOptions.find(([value]) => value === permission)?.[1] ?? permission).join(', ') || 'Keine'}</p>
              <p>Entfernt: {rolePreview.removedPermissions.map((permission) => permissionOptions.find(([value]) => value === permission)?.[1] ?? permission).join(', ') || 'Keine'}</p>
              <p>Betroffene Konten: {rolePreview.accounts.map((account) => account.email).join(', ') || 'Keine'}</p>
              <p>Offene Einladungen: {rolePreview.invitations.map((invitation) => invitation.email).join(', ') || 'Keine'}</p>
              {error && <p className="dt-error" role="alert">{error}</p>}
            </div>
            <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setRolePreview(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="button" disabled={saving} onClick={() => void confirmRoleChange()}>Änderung bestätigen</button></footer>
          </section>
        </div>
      )}

      {deleteRole && (
        <div className="dt-backdrop" onClick={() => setDeleteRole(null)}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-role-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="delete-role-title">Rolle löschen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => setDeleteRole(null)}>Schließen</button></header>
            <div className="dt-modal__body"><p>Rolle: {deleteRole.name}</p><p>Berechtigungen: {deleteRole.permissions.map((permission) => permissionOptions.find(([value]) => value === permission)?.[1] ?? permission).join(', ')}</p><p>Die Rolle darf nicht mehr verwendet werden.</p></div>
            <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDeleteRole(null)}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => void confirmRoleDeletion()}>Rolle löschen</button></footer>
          </section>
        </div>
      )}

      {revokeInvitation && (
        <div className="dt-backdrop" onClick={() => setRevokeInvitation(null)}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="revoke-invitation-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="revoke-invitation-title">Einladung zurückziehen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => setRevokeInvitation(null)}>Schließen</button></header>
            <div className="dt-modal__body"><p>Die Einladung an {revokeInvitation.email} wird ungültig.</p></div>
            <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setRevokeInvitation(null)}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => void confirmInvitationRevocation()}>Einladung zurückziehen</button></footer>
          </section>
        </div>
      )}

      {endingAssignment && (
        <div className="dt-backdrop" onClick={() => setEndingAssignment(null)}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="end-assignment-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="end-assignment-title">Gruppenzuordnung beenden</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => setEndingAssignment(null)}>Schließen</button></header>
            <form onSubmit={(event) => void endAssignment(event)}>
              <div className="dt-modal__body">
                <p>Die Zuordnung bleibt mit ihrem Zeitraum für historische Auswertungen erhalten und endet am gewählten Datum.</p>
                <label className="dt-field"><span className="dt-field__label">Enddatum</span>
                  <input className="dt-input" type="date" required value={assignmentValidUntil} onChange={(event) => setAssignmentValidUntil(event.target.value)} />
                </label>
                {error && <p className="dt-error" role="alert">{error}</p>}
              </div>
              <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setEndingAssignment(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="submit" disabled={saving || !assignmentValidUntil}>Zuordnung beenden</button></footer>
            </form>
          </section>
        </div>
      )}

      {deleteGroup && (
        <div className="dt-backdrop" onClick={() => { setError(''); setDeleteGroup(null) }}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-group-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="delete-group-title">Gruppe löschen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => { setError(''); setDeleteGroup(null) }}>Schließen</button></header>
            <div className="dt-modal__body">
              <p>{deleteGroup.confirmationRequired ? 'Die Gruppe hat Zuordnungen. Wenn Sie fortfahren, werden die Gruppe und ihre Zuordnungen gemeinsam in den Papierkorb verschoben.' : `Möchten Sie „${deleteGroup.group.name}“ in den Papierkorb verschieben?`}</p>
              <p className="dt-muted">Gruppen mit zugewiesenen Beiträgen können nicht gelöscht werden.</p>
            </div>
            <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setError(''); setDeleteGroup(null) }}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => void moveGroupToRecycleBin(deleteGroup.confirmationRequired)}>{deleteGroup.confirmationRequired ? 'Gruppe und Zuordnungen verschieben' : 'Gruppe löschen'}</button></footer>
          </section>
        </div>
      )}

      {deleteField && (
        <div className="dt-backdrop" onClick={() => setDeleteField(null)}>
          <section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="delete-field-title" onClick={(event) => event.stopPropagation()}>
            <header className="dt-modal__head"><h2 id="delete-field-title">Feld löschen</h2><button className="dt-modal__close" type="button" aria-label="Schließen" onClick={() => setDeleteField(null)}>Schließen</button></header>
            <div className="dt-modal__body"><p>Möchten Sie das Feld „{deleteField.label}“ löschen? Gespeicherte Werte müssen zuvor migriert oder entfernt werden.</p></div>
            <footer className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setDeleteField(null)}>Abbrechen</button><button className="dt-btn dt-btn--danger" type="button" disabled={saving} onClick={() => void deleteCustomField()}>Feld löschen</button></footer>
          </section>
        </div>
      )}
    </div>
  )
}

export default AdministrationPage
