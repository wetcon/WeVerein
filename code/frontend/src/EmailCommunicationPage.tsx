import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'
import EmailLogsPanel from './EmailLogsPanel'

type Template = { emailTemplateId: string; name: string; subject: string; body: string; isActive: boolean }
type RecipientFilter = { memberIds?: string[]; contactIds?: string[]; memberStatus?: string; memberType?: string; groupId?: string | null; contactType?: string; search?: string }
type Campaign = {
  emailCampaignId: string; name: string; emailTemplateId: string | null; emailTemplateName: string | null
  subject: string; body: string; recipientFilter: RecipientFilter; scheduledAt: string | null; status: string
}
type CampaignDraft = {
  emailCampaignId?: string; name?: string; emailTemplateId?: string | null; subject?: string; body?: string
  recipientFilter?: RecipientFilter; scheduledAt?: string | null; status?: string
  mode: string; selectedIds: string[]; scheduledLocal: string; isNew: boolean
  fromMemberSelection?: boolean
  memberStatus?: string; memberType?: string; groupId?: string; contactType?: string; search?: string
}
type CampaignPreview = {
  recipientCount: number; skippedCount: number
  recipients: { id: string; name: string; email: string; source: string }[]
  skipped: { name: string; email: string | null; reason: string }[]
  subject: string; body: string
}
type Rule = { automatedEmailRuleId: string; triggerType: string; templateId: string; templateName: string; isActive: boolean; sendOffsetDays: number }
type MemberOption = { memberId: string; memberType: string; firstName: string | null; lastName: string | null; companyName: string | null; primaryEmail: string | null }
type ContactOption = { contactId: string; contactType: string; firstName: string | null; lastName: string | null; companyName: string | null; email: string | null }
type GroupOption = { groupId: string; name: string }
type NotificationTemplate = {
  notificationType: string; displayName: string; module: string
  allowedPlaceholders: string[]; requiredPlaceholders: string[]
  emailTemplateId: string | null; emailTemplateName: string | null
}
type NotificationPreview = {
  notificationType: string; displayName: string; subject: string; body: string; usesTemplate: boolean
}
const commonPlaceholders = ['Vorname', 'Nachname', 'Name', 'Firma', 'Mitgliedsnummer', 'E-Mail', 'Organisation']
const automatedPlaceholders = ['Anlass', 'Anlassdatum', 'Jubiläumsjahre']
const notificationModuleLabels: Record<string, string> = {
  administration: 'Administration', 'member-portal': 'Mitgliederbereich', integrations: 'Online-Aufnahme',
  courses: 'Kurse', events: 'Termine', ContributionRunPreNotification: 'Beitragslauf',
}

type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  initialSection: CommunicationSection
  initialCampaignMemberIds: string[] | null
  canRead: boolean
  canWrite: boolean
  canReadContacts: boolean
  canReadMembers: boolean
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

const sectionTitles: Record<CommunicationSection, string> = {
  campaigns: 'E-Mails & Serienbriefe', templates: 'Vorlagen', automations: 'Automatisierungen', emailLogs: 'Email Logs',
}

/** Führt eine JSON-API-Anfrage aus und liefert verständliche Fehlermeldungen. */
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

/** Lädt alle Einträge einer paginierten Listen-API unabhängig von der Seiteneinteilung. */
async function loadAllPages<T>(url: string): Promise<T[]> {
  const items: T[] = []
  let page = 1
  for (;;) {
    const result = await api<{ items: T[]; totalCount: number }>(`${url}${url.includes('?') ? '&' : '?'}page=${page}&pageSize=100`)
    items.push(...result.items)
    if (result.items.length === 0 || items.length >= result.totalCount) return items
    page++
  }
}

/** Erzeugt den Anzeigenamen eines Mitglieds oder Kontakts. */
function personName(item: { memberType?: string; contactType?: string; firstName: string | null; lastName: string | null; companyName: string | null }) {
  return (item.memberType ?? item.contactType) === 'Company'
    ? item.companyName || 'Ohne Firmennamen'
    : [item.firstName, item.lastName].filter(Boolean).join(' ') || 'Ohne Namen'
}

/** Prüft, ob eine Person über Name, Firma oder E-Mail-Adresse zur Suche passt. */
function personMatchesSearch(item: { firstName: string | null; lastName: string | null; companyName: string | null; primaryEmail?: string | null; email?: string | null }, search?: string) {
  const term = search?.trim().toLowerCase()
  if (!term) return true
  return [item.firstName, item.lastName, `${item.firstName ?? ''} ${item.lastName ?? ''}`, item.companyName, item.primaryEmail, item.email]
    .some((value) => (value ?? '').toLowerCase().includes(term))
}

/** Liefert alle in Betreff und Text vorkommenden Platzhalternamen. */
function placeholdersIn(template: Template) {
  const names: string[] = []
  for (const text of [template.subject, template.body]) {
    for (const match of text.matchAll(/\{\{([^{}]*)\}\}/g)) names.push(match[1])
  }
  return names
}

/** Prüft, ob eine Vorlage nur zulässige Platzhalter enthält und Pflichtplatzhalter im Text hat. */
function templateFits(template: Template, allowed: string[], requiredBody: string[] = []) {
  const names = placeholdersIn(template)
  return names.every((name) => allowed.includes(name)) &&
    requiredBody.every((name) => template.body.includes(`{{${name}}}`))
}

/** Zeigt die deutschen Status- und Anlassbezeichnungen. */
function statusLabel(status: string) {
  return ({ Draft: 'Entwurf', Scheduled: 'Geplant', Sending: 'Wird versendet', Sent: 'Versendet', PartiallyFailed: 'Teilweise fehlgeschlagen', Failed: 'Fehlgeschlagen' } as Record<string, string>)[status] ?? status
}

/** Bereitet einen Kampagnenentwurf mit optional fest vorgegebenen Mitgliedern vor. */
function newCampaignDraft(memberIds: string[] = []): CampaignDraft {
  const fromMemberSelection = memberIds.length > 0
  return {
    name: '', emailTemplateId: null, subject: '', body: '', recipientFilter: {}, scheduledAt: null,
    mode: fromMemberSelection ? 'members-select' : 'both-filter', selectedIds: memberIds,
    scheduledLocal: '', isNew: true, fromMemberSelection,
    memberStatus: '', memberType: '', groupId: '', contactType: '', search: '',
  }
}

/** Zeigt die Modulbereiche für Vorlagen, Serien-E-Mails, Automatisierungen und Email Logs. */
export default function EmailCommunicationPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, initialSection, initialCampaignMemberIds, canRead, canWrite,
  canReadContacts, canReadMembers, permissions, busy, onLogout, onNavigateMembers,
  onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings, onNavigateContributions, onNavigateContributionRuns,
  onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [section, setSection] = useState<CommunicationSection>(initialSection)
  const [templates, setTemplates] = useState<Template[]>([])
  const [notificationTemplates, setNotificationTemplates] = useState<NotificationTemplate[]>([])
  const [notificationPreview, setNotificationPreview] = useState<NotificationPreview | null>(null)
  const [campaigns, setCampaigns] = useState<Campaign[]>([])
  const [rules, setRules] = useState<Rule[]>([])
  const [members, setMembers] = useState<MemberOption[]>([])
  const [allowOrganizationMembers, setAllowOrganizationMembers] = useState(false)
  const [contacts, setContacts] = useState<ContactOption[]>([])
  const [groups, setGroups] = useState<GroupOption[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [templateDraft, setTemplateDraft] = useState<(Template & { isNew: boolean }) | null>(null)
  const [templatePreview, setTemplatePreview] = useState<{ subject: string; body: string } | null>(null)
  const [campaignDraft, setCampaignDraft] = useState<CampaignDraft | null>(() =>
    canWrite && canReadMembers && initialCampaignMemberIds?.length ? newCampaignDraft(initialCampaignMemberIds) : null)
  const [campaignPreview, setCampaignPreview] = useState<CampaignPreview | null>(null)
  const [previewCampaignName, setPreviewCampaignName] = useState('')
  const [sendCampaign, setSendCampaign] = useState<Campaign | null>(null)
  const [sendConfirmed, setSendConfirmed] = useState(false)
  const [ruleDraft, setRuleDraft] = useState<(Partial<Rule> & { isNew: boolean }) | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => setSection(initialSection), [initialSection])

  useEffect(() => {
    if (!canRead) return
    let active = true
    setLoading(true)
    Promise.all([
      api<Template[]>('/api/email-templates'),
      api<NotificationTemplate[]>('/api/notification-email-templates'),
      api<Campaign[]>('/api/email-campaigns'),
      api<Rule[]>('/api/automated-email-rules'),
      canReadMembers ? loadAllPages<MemberOption>('/api/members').catch(() => []) : Promise.resolve([]),
      canReadMembers ? api<{ allowOrganizationMembers: boolean }>('/api/members/options').catch(() => ({ allowOrganizationMembers: false })) : Promise.resolve({ allowOrganizationMembers: false }),
      canReadContacts ? loadAllPages<ContactOption>('/api/contacts').catch(() => []) : Promise.resolve([]),
      canReadMembers ? api<GroupOption[]>('/api/member-groups').catch(() => []) : Promise.resolve([]),
    ]).then(([nextTemplates, nextNotifications, nextCampaigns, nextRules, nextMembers, nextMemberOptions, nextContacts, nextGroups]) => {
      if (!active) return
      setTemplates(nextTemplates); setNotificationTemplates(nextNotifications); setCampaigns(nextCampaigns); setRules(nextRules)
      setMembers(nextMembers); setAllowOrganizationMembers(nextMemberOptions.allowOrganizationMembers); setContacts(nextContacts); setGroups(nextGroups)
    }).catch((cause: unknown) => { if (active) setError(cause instanceof Error ? cause.message : 'Daten konnten nicht geladen werden.') })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [canRead, canReadMembers, canReadContacts])

  /** Lädt Vorlagen, Kampagnen und Regeln nach einer Änderung neu. */
  async function refresh() {
    try {
      const [nextTemplates, nextNotifications, nextCampaigns, nextRules] = await Promise.all([
        api<Template[]>('/api/email-templates'), api<NotificationTemplate[]>('/api/notification-email-templates'),
        api<Campaign[]>('/api/email-campaigns'), api<Rule[]>('/api/automated-email-rules'),
      ])
      setTemplates(nextTemplates); setNotificationTemplates(nextNotifications); setCampaigns(nextCampaigns); setRules(nextRules)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Daten konnten nicht geladen werden.') }
  }

  /** Wechselt den Kommunikationsbereich und leert Meldungen. */
  function openSection(next: CommunicationSection) {
    setSection(next); setError(''); setNotice(''); setCampaignPreview(null); setTemplatePreview(null)
    onNavigateCommunication(next)
  }

  /** Öffnet eine neue oder bestehende Vorlage zur Bearbeitung. */
  function editTemplate(template?: Template) {
    setError(''); setNotice(''); setTemplatePreview(null)
    setTemplateDraft(template ? { ...template, isNew: false } : { emailTemplateId: '', name: '', subject: '', body: '', isActive: true, isNew: true })
  }

  /** Prüft die Platzhalter serverseitig und zeigt die Beispieldatenvorschau. */
  async function previewTemplate() {
    if (!templateDraft) return
    setError('')
    try {
      setTemplatePreview(await api('/api/email-templates/preview', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ subject: templateDraft.subject, body: templateDraft.body }),
      }))
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Vorschau konnte nicht erstellt werden.') }
  }

  /** Speichert eine Vorlage nach serverseitiger Validierung. */
  async function saveTemplate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!templateDraft) return
    setSaving(true); setError('')
    try {
      await api(templateDraft.isNew ? '/api/email-templates' : `/api/email-templates/${templateDraft.emailTemplateId}`, {
        method: templateDraft.isNew ? 'POST' : 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: templateDraft.name, subject: templateDraft.subject, body: templateDraft.body, isActive: templateDraft.isActive }),
      })
      setTemplateDraft(null); setNotice('Die Vorlage wurde gespeichert.'); await refresh()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Vorlage konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  /** Aktiviert oder deaktiviert eine Vorlage. */
  async function toggleTemplate(template: Template) {
    setError('')
    try {
      await api(`/api/email-templates/${template.emailTemplateId}`, {
        method: 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ isActive: !template.isActive }),
      })
      await refresh()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Vorlage konnte nicht geändert werden.') }
  }

  /** Löscht eine nicht referenzierte Vorlage. */
  async function deleteTemplate(template: Template) {
    setError('')
    try { await api(`/api/email-templates/${template.emailTemplateId}`, { method: 'DELETE' }); setNotice('Die Vorlage wurde gelöscht.'); await refresh() }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Vorlage konnte nicht gelöscht werden.') }
  }

  /** Ordnet eine Benachrichtigungsart einer aktiven Vorlage zu oder entfernt die Zuordnung. */
  async function assignNotificationTemplate(notification: NotificationTemplate, templateId: string) {
    setError(''); setNotice('')
    try {
      const updated = await api<NotificationTemplate>(
        `/api/notification-email-templates/${encodeURIComponent(notification.notificationType)}`, {
          method: 'PUT', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ emailTemplateId: templateId || null }),
        })
      setNotificationTemplates((items) => items.map((item) =>
        item.notificationType === updated.notificationType ? updated : item))
      setNotice(templateId ? 'Die Vorlage wurde zugeordnet.' : 'Die Zuordnung wurde entfernt.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Zuordnung konnte nicht gespeichert werden.')
    }
  }

  /** Zeigt die Vorschau der zugeordneten Vorlage oder des Standardtexts ohne Versand. */
  async function previewNotification(notification: NotificationTemplate) {
    setError('')
    try {
      const preview = await api<Omit<NotificationPreview, 'notificationType' | 'displayName'>>(
        `/api/notification-email-templates/${encodeURIComponent(notification.notificationType)}/preview`, { method: 'POST' })
      setNotificationPreview({ notificationType: notification.notificationType, displayName: notification.displayName, ...preview })
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Vorschau konnte nicht erstellt werden.')
    }
  }

  /** Löscht eine Kampagne der Organisation. */
  async function deleteCampaign(campaign: Campaign) {
    setError(''); setNotice('')
    try { await api(`/api/email-campaigns/${campaign.emailCampaignId}`, { method: 'DELETE' }); setNotice('Die Kampagne wurde gelöscht.'); await refresh() }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Kampagne konnte nicht gelöscht werden.') }
  }

  /** Öffnet eine neue oder bestehende Kampagne zur Bearbeitung. */
  function editCampaign(campaign?: Campaign) {
    setError(''); setNotice(''); setCampaignPreview(null)
    const filter = campaign?.recipientFilter ?? {}
    const hasMemberCriteria = Boolean(filter.memberStatus || filter.memberType || filter.groupId)
    const mode = filter.memberIds?.length ? 'members-select' : filter.contactIds?.length ? 'contacts-select'
      : filter.contactType ? (hasMemberCriteria ? 'both-filter' : 'contacts-filter')
        : hasMemberCriteria ? 'members-filter' : 'both-filter'
    const selectedIds = filter.memberIds ?? filter.contactIds ?? []
    const scheduledLocal = campaign?.scheduledAt ? new Date(campaign.scheduledAt).toISOString().slice(0, 16) : ''
    setCampaignDraft(campaign ? {
      ...campaign, mode, selectedIds, scheduledLocal, isNew: false,
      memberStatus: filter.memberStatus ?? '', memberType: filter.memberType ?? '',
      groupId: filter.groupId ?? '', contactType: filter.contactType ?? '', search: filter.search ?? '',
    } : newCampaignDraft())
  }

  /** Übernimmt die gewählte Vorlage in die Kampagnenfelder. */
  function applyTemplateToCampaign(templateId: string) {
    if (!campaignDraft) return
    const template = templates.find((item) => item.emailTemplateId === templateId)
    setCampaignDraft({ ...campaignDraft, emailTemplateId: templateId || null, subject: template?.subject ?? campaignDraft.subject ?? '', body: template?.body ?? campaignDraft.body ?? '' })
  }

  /** Speichert eine Kampagne im Entwurf oder als geplanten Entwurf. */
  async function saveCampaign(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!campaignDraft) return
    if (campaignDraft.fromMemberSelection && !campaignDraft.emailTemplateId) return
    const filter: RecipientFilter = {}
    if (campaignDraft.mode === 'members-select' || campaignDraft.mode === 'contacts-select') {
      if (campaignDraft.selectedIds.length === 0) {
        setError('Bitte wählen Sie mindestens einen Empfänger aus.')
        return
      }
      if (campaignDraft.mode === 'members-select') filter.memberIds = campaignDraft.selectedIds
      else filter.contactIds = campaignDraft.selectedIds
    } else {
      if (campaignDraft.mode !== 'contacts-filter') {
        if (campaignDraft.memberStatus) filter.memberStatus = campaignDraft.memberStatus
        if (campaignDraft.memberType) filter.memberType = campaignDraft.memberType
        if (campaignDraft.groupId) filter.groupId = campaignDraft.groupId
      }
      if (campaignDraft.mode !== 'members-filter' && campaignDraft.mode !== 'members-select') {
        if (campaignDraft.contactType) filter.contactType = campaignDraft.contactType
      }
      if (campaignDraft.search?.trim()) filter.search = campaignDraft.search.trim()
    }
    const scheduledAt = campaignDraft.scheduledLocal ? new Date(campaignDraft.scheduledLocal).toISOString() : null
    setSaving(true); setError('')
    try {
      const saved = await api<Campaign>(campaignDraft.isNew ? '/api/email-campaigns' : `/api/email-campaigns/${campaignDraft.emailCampaignId}`, {
        method: campaignDraft.isNew ? 'POST' : 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: campaignDraft.name, emailTemplateId: campaignDraft.emailTemplateId, subject: campaignDraft.subject, body: campaignDraft.body, recipientFilter: filter, scheduledAt }),
      })
      setCampaignDraft(null); setNotice('Die Kampagne wurde gespeichert.'); await refresh()
      if (campaignDraft.fromMemberSelection) await previewCampaign(saved)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Kampagne konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  /** Lädt die Empfänger- und Textvorschau einer gespeicherten Kampagne. */
  async function previewCampaign(campaign: Campaign) {
    setError('')
    try { setCampaignPreview(await api<CampaignPreview>(`/api/email-campaigns/${campaign.emailCampaignId}/preview`, { method: 'POST' })); setPreviewCampaignName(campaign.name) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Vorschau konnte nicht erstellt werden.') }
  }

  /** Bestätigt und startet den Versand einer Kampagne. */
  async function confirmSendCampaign() {
    if (!sendCampaign || !sendConfirmed) return
    setSaving(true); setError(''); setNotice('')
    try {
      await api(`/api/email-campaigns/${sendCampaign.emailCampaignId}/send`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmed: true }),
      })
      setSendCampaign(null); setSendConfirmed(false); setNotice('Der Versand der Kampagne wurde verarbeitet.'); await refresh()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Kampagne konnte nicht versendet werden.') }
    finally { setSaving(false) }
  }

  /** Öffnet eine neue oder bestehende Automatisierungsregel. */
  function editRule(rule?: Rule) {
    setError(''); setNotice('')
    setRuleDraft(rule ? { ...rule, isNew: false } : { triggerType: 'Birthday', templateId: automationTemplates[0]?.emailTemplateId ?? '', isActive: false, sendOffsetDays: 0, isNew: true })
  }

  /** Speichert eine Automatisierungsregel. */
  async function saveRule(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!ruleDraft) return
    setSaving(true); setError('')
    try {
      await api(ruleDraft.isNew ? '/api/automated-email-rules' : `/api/automated-email-rules/${ruleDraft.automatedEmailRuleId}`, {
        method: ruleDraft.isNew ? 'POST' : 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ triggerType: ruleDraft.triggerType, templateId: ruleDraft.templateId, isActive: ruleDraft.isActive, sendOffsetDays: Number(ruleDraft.sendOffsetDays ?? 0) }),
      })
      setRuleDraft(null); setNotice('Die Automatisierungsregel wurde gespeichert.'); await refresh()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Regel konnte nicht gespeichert werden.') }
    finally { setSaving(false) }
  }

  if (!canRead) return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header><div className="dt-content"><section className="dt-card"><p role="alert">Keine Leseberechtigung für Adressen und Kommunikation.</p></section></div></main></div>
  const activeTemplates = templates.filter((template) => template.isActive)
  const campaignTemplates = activeTemplates.filter((template) => templateFits(template, commonPlaceholders))
  const automationTemplates = activeTemplates.filter((template) =>
    templateFits(template, [...commonPlaceholders, ...automatedPlaceholders]))

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      communicationActive={section}
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={() => onNavigateContacts()}
      onNavigateCommunication={openSection}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Kommunikation</p><h1>{sectionTitles[section]}<span className="dt-dot">.</span></h1></div>
        {canWrite && section === 'templates' && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editTemplate()}>Vorlage anlegen</button>}
        {canWrite && section === 'campaigns' && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editCampaign()}>Kampagne anlegen</button>}
        {canWrite && section === 'automations' && <button className="dt-btn dt-btn--primary" type="button" onClick={() => editRule()}>Regel anlegen</button>}
      </header>
      <div className="dt-content">
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {error && !templateDraft && !campaignDraft && !ruleDraft && !sendCampaign && <p className="dt-error" role="alert">{error}</p>}
        {loading && <p role="status">Daten werden geladen.</p>}

        {!loading && section === 'templates' && <>
          <section className="dt-tablecard" aria-label="E-Mail-Vorlagen">
            <div className="dt-tablecard__head"><span>{templates.length} Vorlagen</span></div>
            <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Name</th><th>Betreff</th><th>Status</th><th>Aktionen</th></tr></thead><tbody>
              {templates.length === 0 && <tr><td colSpan={4}>Keine Vorlagen vorhanden.</td></tr>}
              {templates.map((template) => <tr key={template.emailTemplateId}>
                <td>{template.name}</td><td>{template.subject}</td><td>{template.isActive ? 'Aktiv' : 'Deaktiviert'}</td>
                <td>{canWrite && <><button className="dt-btn dt-btn--secondary" type="button" onClick={() => editTemplate(template)}>Bearbeiten</button>{' '}<button className="dt-btn dt-btn--secondary" type="button" onClick={() => void toggleTemplate(template)}>{template.isActive ? 'Deaktivieren' : 'Aktivieren'}</button>{' '}<button className="dt-btn dt-btn--danger" type="button" onClick={() => void deleteTemplate(template)}>Löschen</button></>}</td>
              </tr>)}
            </tbody></table></div>
          </section>
          <section className="dt-tablecard" aria-label="Vorlagen für Benachrichtigungen">
            <div className="dt-tablecard__head"><span>{notificationTemplates.length} Benachrichtigungsarten</span></div>
            <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Benachrichtigung</th><th>Bereich</th><th>Vorlage</th><th>Aktionen</th></tr></thead><tbody>
              {notificationTemplates.length === 0 && <tr><td colSpan={4}>Keine Benachrichtigungsarten vorhanden.</td></tr>}
              {notificationTemplates.map((notification) => {
                const compatibleTemplates = activeTemplates.filter((template) =>
                  templateFits(template, notification.allowedPlaceholders, notification.requiredPlaceholders))
                return <tr key={notification.notificationType}>
                  <td>{notification.displayName}</td>
                  <td>{notificationModuleLabels[notification.module] ?? notification.module}</td>
                  <td>{canWrite
                    ? <select className="dt-input" aria-label={`Vorlage für ${notification.displayName}`}
                        value={notification.emailTemplateId ?? ''}
                        onChange={(event) => void assignNotificationTemplate(notification, event.target.value)}>
                        <option value="">Standardtext</option>
                        {compatibleTemplates.map((template) => <option key={template.emailTemplateId} value={template.emailTemplateId}>{template.name}</option>)}
                      </select>
                    : notification.emailTemplateName ?? 'Standardtext'}</td>
                  <td><button className="dt-btn dt-btn--secondary" type="button" onClick={() => void previewNotification(notification)}>Vorschau</button></td>
                </tr>
              })}
            </tbody></table></div>
          </section>
        </>}

        {!loading && section === 'campaigns' && <section className="dt-tablecard" aria-label="Serien-E-Mails">
          <div className="dt-tablecard__head"><span>{campaigns.length} Kampagnen</span></div>
          <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Name</th><th>Status</th><th>Vorlage</th><th>Geplant</th><th>Aktionen</th></tr></thead><tbody>
            {campaigns.length === 0 && <tr><td colSpan={5}>Keine Kampagnen vorhanden.</td></tr>}
            {campaigns.map((campaign) => <tr key={campaign.emailCampaignId}>
              <td>{campaign.name}</td><td>{statusLabel(campaign.status)}</td><td>{campaign.emailTemplateName ?? '–'}</td>
              <td>{campaign.scheduledAt ? new Date(campaign.scheduledAt).toLocaleString('de-DE') : '–'}</td>
              <td>{canWrite && <>
                {(campaign.status === 'Draft' || campaign.status === 'Scheduled') && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => editCampaign(campaign)}>Bearbeiten</button>}{' '}
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => void previewCampaign(campaign)}>Vorschau</button>{' '}
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setSendCampaign(campaign); setSendConfirmed(false); setError('') }}>{campaign.status === 'Sent' || campaign.status === 'PartiallyFailed' || campaign.status === 'Failed' ? 'Fehlgeschlagene erneut senden' : 'Senden'}</button>{' '}
                <button className="dt-btn dt-btn--danger" type="button" onClick={() => void deleteCampaign(campaign)}>Löschen</button>
              </>}</td>
            </tr>)}
          </tbody></table></div>
        </section>}

        {!loading && section === 'automations' && <section className="dt-tablecard" aria-label="Automatisierungen">
          <div className="dt-tablecard__head"><span>{rules.length} Regeln</span></div>
          <div className="dt-table-scroll"><table className="dt-table"><thead><tr><th>Anlass</th><th>Vorlage</th><th>Vorlauf</th><th>Status</th><th>Aktionen</th></tr></thead><tbody>
            {rules.length === 0 && <tr><td colSpan={5}>Keine Automatisierungsregeln vorhanden.</td></tr>}
            {rules.map((rule) => <tr key={rule.automatedEmailRuleId}>
              <td>{rule.triggerType === 'Birthday' ? 'Geburtstag' : 'Jubiläum'}</td><td>{rule.templateName}</td>
              <td>{rule.sendOffsetDays === 0 ? 'Am Anlass' : `${rule.sendOffsetDays} Tage vorher`}</td>
              <td>{rule.isActive ? 'Aktiv' : 'Inaktiv'}</td>
              <td>{canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => editRule(rule)}>Bearbeiten</button>}</td>
            </tr>)}
          </tbody></table></div>
        </section>}

        {!loading && section === 'emailLogs' && <EmailLogsPanel module="communications" canRead onOpenRelated={(type) => openSection(type === 'EmailCampaign' ? 'campaigns' : 'automations')} />}
      </div>
    </main>

    {templateDraft && <div className="dt-backdrop"><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="template-dialog-title">
      <header className="dt-modal__head"><h2 id="template-dialog-title">{templateDraft.isNew ? 'Vorlage anlegen' : 'Vorlage bearbeiten'}<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" onClick={() => setTemplateDraft(null)}>Schließen</button></header>
      <form onSubmit={(event) => void saveTemplate(event)}><div className="dt-modal__body"><div className="dt-form">
        <label className="dt-field"><span className="dt-field__label">Vorlagenname</span><input className="dt-input" required maxLength={200} value={templateDraft.name} onChange={(event) => setTemplateDraft({ ...templateDraft, name: event.target.value })} /></label>
        <label className="dt-field"><span className="dt-field__label">Betreff</span><input className="dt-input" required maxLength={500} value={templateDraft.subject} onChange={(event) => setTemplateDraft({ ...templateDraft, subject: event.target.value })} /></label>
        <label className="dt-field dt-field--12"><span className="dt-field__label">Nachrichtentext</span><textarea className="dt-input" required maxLength={20000} rows={8} value={templateDraft.body} onChange={(event) => setTemplateDraft({ ...templateDraft, body: event.target.value })} /></label>
        <label className="dt-check"><input type="checkbox" checked={templateDraft.isActive} onChange={(event) => setTemplateDraft({ ...templateDraft, isActive: event.target.checked })} />Vorlage aktiv</label>
        <section className="admin-field-wide dt-card" aria-label="Zulässige Platzhalter">
          <h3>Zulässige Platzhalter</h3>
          <p><strong>Allgemein:</strong> {commonPlaceholders.map((name) => <code key={name}>{`{{${name}}}`}</code>).reduce((previous, current) => <>{previous} {current}</>)}</p>
          <p><strong>Automatisiert:</strong> {automatedPlaceholders.map((name) => <code key={name}>{`{{${name}}}`}</code>).reduce((previous, current) => <>{previous} {current}</>)}</p>
          <h4>Benachrichtigungsspezifisch</h4>
          <ul>{notificationTemplates.map((item) => {
            const additional = item.allowedPlaceholders.filter((name) => !commonPlaceholders.includes(name))
            return <li key={item.notificationType}><strong>{item.displayName}:</strong>{' '}
              {additional.map((name) => <code key={name}>{`{{${name}}}`}{item.requiredPlaceholders.includes(name) ? ' (im Text erforderlich)' : ''}</code>).reduce((previous, current) => <>{previous} {current}</>)}
            </li>
          })}</ul>
        </section>
        {templatePreview && <div className="admin-field-wide dt-card"><h3>Vorschau</h3><p><strong>{templatePreview.subject}</strong></p><pre>{templatePreview.body}</pre></div>}
        {error && <p className="dt-error" role="alert">{error}</p>}
      </div></div><div className="dt-modal__foot">
        <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setTemplateDraft(null)}>Abbrechen</button>
        <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => void previewTemplate()}>Vorschau anzeigen</button>
        <button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Vorlage speichern</button>
      </div></form>
    </section></div>}

    {campaignDraft && <div className="dt-backdrop"><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="campaign-dialog-title">
      <header className="dt-modal__head"><h2 id="campaign-dialog-title">{campaignDraft.fromMemberSelection ? 'E-Mail aus Vorlage' : campaignDraft.isNew ? 'Kampagne anlegen' : 'Kampagne bearbeiten'}<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" disabled={saving} onClick={() => setCampaignDraft(null)}>Schließen</button></header>
      <form onSubmit={(event) => void saveCampaign(event)}><div className="dt-modal__body"><div className="dt-form">
        <label className="dt-field"><span className="dt-field__label">Kampagnenname</span><input className="dt-input" required maxLength={200} value={campaignDraft.name ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, name: event.target.value })} /></label>
        <label className="dt-field"><span className="dt-field__label">Vorlage</span><select className="dt-input" required={campaignDraft.fromMemberSelection} value={campaignDraft.emailTemplateId ?? ''} onChange={(event) => applyTemplateToCampaign(event.target.value)}><option value="">{campaignDraft.fromMemberSelection ? 'Vorlage auswählen' : 'Keine Vorlage'}</option>{campaignTemplates.map((template) => <option key={template.emailTemplateId} value={template.emailTemplateId}>{template.name}</option>)}</select></label>
        {campaignDraft.fromMemberSelection && !loading && campaignTemplates.length === 0 && <p className="dt-muted dt-field--12">Es ist keine aktive Kampagnenvorlage verfügbar. Legen Sie zuerst unter „Vorlagen“ eine an.</p>}
        <label className="dt-field"><span className="dt-field__label">Betreff</span><input className="dt-input" required maxLength={500} value={campaignDraft.subject ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, subject: event.target.value })} /></label>
        <label className="dt-field dt-field--12"><span className="dt-field__label">Nachrichtentext</span><textarea className="dt-input" required maxLength={20000} rows={6} value={campaignDraft.body ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, body: event.target.value })} /></label>
        {campaignDraft.fromMemberSelection ? <p className="dt-field--12">Aus der Mitgliederliste übernommen: <strong>{campaignDraft.selectedIds.length}</strong></p> : <>
        <label className="dt-field"><span className="dt-field__label">Empfänger</span><select className="dt-input" value={campaignDraft.mode} onChange={(event) => setCampaignDraft({ ...campaignDraft, mode: event.target.value, selectedIds: [] })}>
          <option value="both-filter">Alle Personen mit E-Mail-Adresse</option><option value="members-filter">Mitglieder filtern</option><option value="contacts-filter">Kontakte filtern</option>
          {canReadMembers && <option value="members-select">Mitglieder auswählen</option>}{canReadContacts && <option value="contacts-select">Kontakte auswählen</option>}
        </select></label>
        <label className="dt-field"><span className="dt-field__label">Personen suchen</span><input className="dt-input" type="search" maxLength={200} placeholder="Name, Firma oder E-Mail-Adresse" value={campaignDraft.search ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, search: event.target.value })} /></label>
        {(campaignDraft.mode === 'members-filter' || campaignDraft.mode === 'both-filter') && <>
          <label className="dt-field"><span className="dt-field__label">Mitgliedsstatus</span><select className="dt-input" value={campaignDraft.memberStatus ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, memberStatus: event.target.value })}><option value="">Alle</option><option value="Active">Aktiv</option><option value="Former">Ausgetreten</option></select></label>
          {allowOrganizationMembers && <label className="dt-field"><span className="dt-field__label">Mitgliedstyp</span><select className="dt-input" value={campaignDraft.memberType ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, memberType: event.target.value })}><option value="">Alle</option><option value="Person">Person</option><option value="Company">Organisation</option></select></label>}
          <label className="dt-field"><span className="dt-field__label">Gruppe</span><select className="dt-input" value={campaignDraft.groupId ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, groupId: event.target.value })}><option value="">Alle</option>{groups.map((group) => <option key={group.groupId} value={group.groupId}>{group.name}</option>)}</select></label>
        </>}
        {(campaignDraft.mode === 'contacts-filter' || campaignDraft.mode === 'both-filter') &&
          <label className="dt-field"><span className="dt-field__label">Kontaktart</span><select className="dt-input" value={campaignDraft.contactType ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, contactType: event.target.value })}><option value="">Alle</option><option value="Person">Person</option><option value="Company">Firma</option></select></label>}
        {campaignDraft.mode === 'members-select' && <fieldset className="member-export-fields dt-field--12"><legend>Mitglieder auswählen</legend>{members.filter((member) => personMatchesSearch(member, campaignDraft.search)).map((member) => <label className="dt-check" key={member.memberId}><input type="checkbox" checked={campaignDraft.selectedIds.includes(member.memberId)} onChange={(event) => setCampaignDraft({ ...campaignDraft, selectedIds: event.target.checked ? [...campaignDraft.selectedIds, member.memberId] : campaignDraft.selectedIds.filter((id) => id !== member.memberId) })} />{personName(member)}{member.primaryEmail ? ` · ${member.primaryEmail}` : ' · keine E-Mail-Adresse'}</label>)}</fieldset>}
        {campaignDraft.mode === 'contacts-select' && <fieldset className="member-export-fields dt-field--12"><legend>Kontakte auswählen</legend>{contacts.filter((contact) => personMatchesSearch(contact, campaignDraft.search)).map((contact) => <label className="dt-check" key={contact.contactId}><input type="checkbox" checked={campaignDraft.selectedIds.includes(contact.contactId)} onChange={(event) => setCampaignDraft({ ...campaignDraft, selectedIds: event.target.checked ? [...campaignDraft.selectedIds, contact.contactId] : campaignDraft.selectedIds.filter((id) => id !== contact.contactId) })} />{personName(contact)}{contact.email ? ` · ${contact.email}` : ' · keine E-Mail-Adresse'}</label>)}</fieldset>}
        </>}
        <label className="dt-field"><span className="dt-field__label">Geplanter Versandzeitpunkt</span><input className="dt-input" type="datetime-local" value={campaignDraft.scheduledLocal ?? ''} onChange={(event) => setCampaignDraft({ ...campaignDraft, scheduledLocal: event.target.value })} /></label>
        {error && <p className="dt-error" role="alert">{error}</p>}
      </div></div><div className="dt-modal__foot">
        <button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setCampaignDraft(null)}>Abbrechen</button>
        <button className="dt-btn dt-btn--primary" type="submit" disabled={saving || (campaignDraft.fromMemberSelection && !campaignDraft.emailTemplateId)}>{campaignDraft.fromMemberSelection ? 'Speichern und Vorschau anzeigen' : 'Kampagne speichern'}</button>
      </div></form>
    </section></div>}

    {campaignPreview && <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) setCampaignPreview(null) }}><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="campaign-preview-title">
      <header className="dt-modal__head"><h2 id="campaign-preview-title">Vorschau: {previewCampaignName}<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" onClick={() => setCampaignPreview(null)}>Schließen</button></header>
      <div className="dt-modal__body">
        <p><strong>{campaignPreview.recipientCount}</strong> adressierbare Empfänger, <strong>{campaignPreview.skippedCount}</strong> übersprungen.</p>
        {campaignPreview.recipients.length > 0 && <>
          <h3>Empfänger</h3>
          <ul>{campaignPreview.recipients.map((item) => <li key={`${item.source}-${item.id}`}>{item.name} · {item.email} ({item.source})</li>)}</ul>
        </>}
        {campaignPreview.skipped.length > 0 && <><h3>Übersprungen</h3><ul>{campaignPreview.skipped.map((item, index) => <li key={`${item.email}-${index}`}>{item.name} ({item.email ?? 'keine Adresse'}): {item.reason}</li>)}</ul></>}
        <h3>Betreff</h3><p>{campaignPreview.subject}</p><h3>Nachricht</h3><pre>{campaignPreview.body}</pre>
      </div>
    </section></div>}

    {sendCampaign && <div className="dt-backdrop"><section className="dt-modal dt-modal--sm" role="dialog" aria-modal="true" aria-labelledby="campaign-send-title">
      <header className="dt-modal__head"><h2 id="campaign-send-title">Kampagne senden<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" onClick={() => setSendCampaign(null)}>Schließen</button></header>
      <div className="dt-modal__body">
        <p>Die Kampagne „{sendCampaign.name}“ wird {sendCampaign.scheduledAt && new Date(sendCampaign.scheduledAt) > new Date() ? 'für den geplanten Zeitpunkt eingeplant' : 'an die adressierbaren Empfänger versendet'}.</p>
        <label className="dt-check"><input type="checkbox" checked={sendConfirmed} onChange={(event) => setSendConfirmed(event.target.checked)} />Versand ausdrücklich bestätigen</label>
        {error && <p className="dt-error" role="alert">{error}</p>}
        <div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" onClick={() => setSendCampaign(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="button" disabled={!sendConfirmed || saving} onClick={() => void confirmSendCampaign()}>Versand starten</button></div>
      </div>
    </section></div>}

    {notificationPreview && <div className="dt-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) setNotificationPreview(null) }}><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="notification-preview-title">
      <header className="dt-modal__head"><h2 id="notification-preview-title">Vorschau: {notificationPreview.displayName}<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" onClick={() => setNotificationPreview(null)}>Schließen</button></header>
      <div className="dt-modal__body">
        <p>{notificationPreview.usesTemplate ? 'Zugeordnete Vorlage mit Beispieldaten.' : 'Eingebauter Standardtext mit Beispieldaten.'}</p>
        <h3>Betreff</h3><p>{notificationPreview.subject}</p>
        <h3>Nachricht</h3><pre>{notificationPreview.body}</pre>
      </div>
    </section></div>}

    {ruleDraft && <div className="dt-backdrop"><section className="dt-modal" role="dialog" aria-modal="true" aria-labelledby="rule-dialog-title">
      <header className="dt-modal__head"><h2 id="rule-dialog-title">{ruleDraft.isNew ? 'Regel anlegen' : 'Regel bearbeiten'}<span className="dt-dot">.</span></h2><button className="dt-modal__close" type="button" onClick={() => setRuleDraft(null)}>Schließen</button></header>
      <form onSubmit={(event) => void saveRule(event)}><div className="dt-modal__body"><div className="dt-form">
        <label className="dt-field"><span className="dt-field__label">Anlass</span><select className="dt-input" value={ruleDraft.triggerType ?? 'Birthday'} onChange={(event) => setRuleDraft({ ...ruleDraft, triggerType: event.target.value })}><option value="Birthday">Geburtstag</option><option value="MembershipAnniversary">Jubiläum</option></select></label>
        <label className="dt-field"><span className="dt-field__label">Vorlage</span><select className="dt-input" required value={ruleDraft.templateId ?? ''} onChange={(event) => setRuleDraft({ ...ruleDraft, templateId: event.target.value })}><option value="">Bitte auswählen</option>{automationTemplates.map((template) => <option key={template.emailTemplateId} value={template.emailTemplateId}>{template.name}</option>)}</select></label>
        <label className="dt-field"><span className="dt-field__label">Vorlauf in Tagen</span><input className="dt-input" type="number" min={0} max={365} required value={ruleDraft.sendOffsetDays ?? 0} onChange={(event) => setRuleDraft({ ...ruleDraft, sendOffsetDays: Number(event.target.value) })} /></label>
        <label className="dt-check"><input type="checkbox" checked={ruleDraft.isActive ?? false} onChange={(event) => setRuleDraft({ ...ruleDraft, isActive: event.target.checked })} />Regel aktiv</label>
        {error && <p className="dt-error" role="alert">{error}</p>}
      </div></div><div className="dt-modal__foot"><button className="dt-btn dt-btn--secondary" type="button" disabled={saving} onClick={() => setRuleDraft(null)}>Abbrechen</button><button className="dt-btn dt-btn--primary" type="submit" disabled={saving}>Regel speichern</button></div></form>
    </section></div>}
  </div>
}
