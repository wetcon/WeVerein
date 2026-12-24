/** Formatiert einen Zeitpunkt in der Zeitzone der Organisation. */
export function portalDateTime(value: string, timeZone?: string) {
  try {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short', timeZone: timeZone ?? 'UTC' }).format(new Date(value))
  } catch {
    return new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
  }
}

/** Formatiert einzelne Datums- oder Zeitanteile in der Zeitzone der Organisation. */
export function portalDatePart(value: string, options: Intl.DateTimeFormatOptions, timeZone?: string) {
  const date = new Date(value)
  try { return new Intl.DateTimeFormat('de-DE', { ...options, timeZone: timeZone ?? 'UTC' }).format(date) }
  catch { return new Intl.DateTimeFormat('de-DE', { ...options, timeZone: 'UTC' }).format(date) }
}

/** Liest eine verständliche Fehlermeldung aus einer JSON-Fehlerantwort. */
export async function portalError(response: Response, fallback: string) {
  try {
    const problem = response.headers.get('content-type')?.includes('json')
      ? await response.json() as { title?: string; errors?: Record<string, string[]> }
      : null
    return Object.values(problem?.errors ?? {}).flat()[0] ?? problem?.title ?? fallback
  } catch {
    return fallback
  }
}

/** Lädt oder speichert Mitgliederdaten ohne Browser-Cache und übernimmt API-Fehlermeldungen. */
export async function exchangeRequest<T>(path: string, fallback: string, options?: RequestInit): Promise<T> {
  const response = await fetch(`/api/member-access/${path}`, { ...options, cache: 'no-store' })
  if (!response.ok) throw new Error(await portalError(response, fallback), { cause: response.status })
  return response.json() as Promise<T>
}

/** Erstellt die JSON-Optionen für Änderungen in Chat und Forum. */
export function exchangeChange(body: object, method = 'POST'): RequestInit {
  return { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }
}
