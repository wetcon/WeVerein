/** Ruft persönliche Daten ohne Browsercache ab und hält technische Fehler aus der Anzeige heraus. */
export async function notifications<T = void>(path = '', method = 'GET', data?: unknown): Promise<T> {
  const response = await fetch(`/api/notifications${path}`, { method, cache: 'no-store',
    headers: data ? { 'Content-Type': 'application/json' } : {}, body: data ? JSON.stringify(data) : undefined })
  if (!response.ok) throw new Error(String(response.status))
  return response.status === 204 ? undefined as T : await response.json()
}
