/** Beschreibt einen Beschluss einer Sitzung. */
export type Resolution = {
  resolutionId: string
  meetingId: string
  agendaItemId?: string | null
  text: string
  result: string
  decidedAt: string
}

/** Beschreibt einen Tagesordnungspunkt mit stabiler Kennung und eigenem Protokolltext. */
export type MeetingAgendaItem = {
  agendaItemId: string
  title: string
  sortOrder: number
  minutes: string | null
}

/** Beschreibt eine Sitzungsanlage ohne Dateiinhalt. */
export type Attachment = {
  meetingAttachmentId: string
  meetingId: string
  fileName: string
  contentType: string
  sizeBytes: number
  uploadedAt: string
}

/** Enthält die administrativen Angaben einer Sitzung. */
export type Meeting = {
  meetingId: string
  eventId: string
  title: string
  description: string | null
  startsAt: string
  endsAt: string
  locationId: string | null
  locationName: string | null
  visibility: string
  targetGroupIds: string[]
  agenda: string[]
  agendaItems?: MeetingAgendaItem[]
  minutes: string | null
  status: string
  publishedAt: string | null
  videoMeetingUrl?: string | null
  resolutions: Resolution[]
  attachments: Attachment[]
}

/** Enthält eine Seite der Sitzungsliste und die Zeitzone der Organisation. */
export type MeetingList = {
  items: Meeting[]
  totalCount: number
  page: number
  pageSize: number
  timeZone: string
}

/** Beschreibt einen auswählbaren Ort. */
export type LocationItem = { locationId: string; name: string; isActive: boolean }

/** Beschreibt eine auswählbare Gruppe. */
export type GroupOption = { groupId: string; name: string }

/** Enthält die Eingaben für eine neue Sitzung. */
export type MeetingDraft = {
  title: string
  description: string
  startsAtLocal: string
  endsAtLocal: string
  suggestedEndsAtLocal?: string
  locationName: string
  visibility: string
  targetGroupIds: string[]
}

/** Fehler einer API-Antwort mit den strukturierten Feldfehlern des Backends. */
export class ApiError extends Error {
  status: number
  errors: Record<string, string[]>

  constructor(message: string, status: number, errors: Record<string, string[]> = {}) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.errors = errors
  }
}

/** Führt eine JSON-API-Anfrage aus und liefert verständliche Fehlermeldungen samt Feldfehlern. */
export async function api<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) {
    let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
    let errors: Record<string, string[]> = {}
    try {
      const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
      errors = body.errors ?? {}
      message = Object.values(errors).flat()[0] ?? body.title ?? message
    } catch { /* Standardmeldung verwenden */ }
    throw new ApiError(message, response.status, errors)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

/** Formatiert einen Zeitpunkt in der Zeitzone der Organisation. */
export function formatDateTime(value: string, timeZone: string) {
  try {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(value))
  } catch {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
  }
}

/** Liefert die deutsche Bezeichnung eines Sitzungsstatus. */
export function statusLabel(value: string) {
  return value === 'Published' ? 'Veröffentlicht' : value === 'Archived' ? 'Archiviert' : 'Entwurf'
}

/** Liefert die deutsche Bezeichnung einer Sichtbarkeit. */
export function visibilityLabel(value: string) {
  return value === 'Public' ? 'Öffentlich' : value === 'Group' ? 'Gruppenbezogen' : 'Vereinsintern'
}
