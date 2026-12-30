/** Datums- und Zeitzonenfunktionen für den administrativen Terminkalender. */

const dateTimeFormatters = new Map<string, Intl.DateTimeFormat>()

/** Unterstützte Darstellungen des administrativen Terminkalenders. */
export type CalendarView = 'week' | 'month' | 'year' | 'list'

/** Liefert den zwischengespeicherten Formatierer für eine Organisationszeitzone. */
function formatter(zone: string) {
  let value = dateTimeFormatters.get(zone)
  if (!value) {
    value = new Intl.DateTimeFormat('en-GB', { timeZone: zone, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
    dateTimeFormatters.set(zone, value)
  }
  return value
}

/** Gibt einen Zeitpunkt als lokale Kalender- und Uhrzeit in der Organisationszeitzone zurück. */
export function zonedInput(instant: string | number | Date, zone: string) {
  const parts = formatter(zone).formatToParts(new Date(instant))
  const get = (type: string) => parts.find(part => part.type === type)?.value ?? ''
  return `${get('year')}-${get('month')}-${get('day')}T${get('hour')}:${get('minute')}`
}

/** Verschiebt einen Kalendertag ohne Einfluss der Browserzeitzone. */
export function addCalendarDays(day: string, days: number) {
  const value = new Date(`${day}T00:00:00Z`)
  value.setUTCDate(value.getUTCDate() + days)
  return value.toISOString().slice(0, 10)
}

/** Verschiebt einen Kalendermonat und begrenzt den Tag auf das jeweilige Monatsende. */
export function addCalendarMonths(day: string, months: number) {
  const [year, month, date] = day.split('-').map(Number)
  const first = new Date(Date.UTC(year, month - 1 + months, 1))
  const lastDay = new Date(Date.UTC(first.getUTCFullYear(), first.getUTCMonth() + 1, 0)).getUTCDate()
  first.setUTCDate(Math.min(date, lastDay))
  return first.toISOString().slice(0, 10)
}

/** Liefert den Montag der Woche eines Kalendertages. */
export function mondayOf(day: string) {
  const weekday = new Date(`${day}T00:00:00Z`).getUTCDay()
  return addCalendarDays(day, -((weekday + 6) % 7))
}

/** Ermittelt alle Tage, die ein vollständiges Monatsraster abdecken. */
export function calendarMonthDays(day: string) {
  const first = `${day.slice(0, 7)}-01`
  const next = addCalendarMonths(first, 1)
  const start = mondayOf(first)
  const end = mondayOf(addCalendarDays(next, -1))
  const days: string[] = []
  for (let current = start; current <= addCalendarDays(end, 6); current = addCalendarDays(current, 1)) days.push(current)
  return days
}

/** Bestimmt den zur gewählten Ansicht gehörenden Zeitraum als Tagesgrenzen. */
export function calendarPeriod(day: string, view: CalendarView) {
  if (view === 'week') {
    const start = mondayOf(day)
    return { start, end: addCalendarDays(start, 7) }
  }
  if (view === 'year') return { start: `${day.slice(0, 4)}-01-01`, end: `${Number(day.slice(0, 4)) + 1}-01-01` }
  const start = `${day.slice(0, 7)}-01`
  return { start, end: addCalendarMonths(start, 1) }
}

/** Liefert alle UTC-Zeitpunkte für eine lokale Uhrzeit, einschließlich beider Winterzeit-Varianten. */
export function zonedCandidates(local: string, zone: string) {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(local)) return []
  const naive = Date.parse(`${local}:00Z`)
  if (!Number.isFinite(naive) || new Date(naive).toISOString().slice(0, 16) !== local) return []
  const offsets = new Set<number>()
  for (let hour = -48; hour <= 48; hour += 6) {
    const sample = naive + hour * 3_600_000
    const localSample = zonedInput(sample, zone)
    offsets.add(Date.parse(`${localSample}:00Z`) - sample)
  }
  return [...offsets].map(offset => naive - offset)
    .filter(value => zonedInput(value, zone) === local)
    .sort((a, b) => a - b)
}

/** Liefert die UTC-Grenze eines Organisationstages, auch bei einem übersprungenen Mitternachtszeitpunkt. */
export function startOfZonedDay(day: string, zone: string) {
  for (let minutes = 0; minutes < 1440; minutes++) {
    const local = `${day}T${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`
    const candidate = zonedCandidates(local, zone)[0]
    if (candidate !== undefined) return candidate
  }
  throw new Error('Der Kalendertag existiert in der Zeitzone der Organisation nicht.')
}

/** Kennzeichnet den UTC-Versatz einer mehrdeutigen lokalen Uhrzeit. */
export function zoneOffset(instant: number, zone: string) {
  return new Intl.DateTimeFormat('de-DE', { timeZone: zone, timeZoneName: 'longOffset' }).formatToParts(instant)
    .find(part => part.type === 'timeZoneName')?.value ?? 'UTC'
}

/** Prüft eine Überschneidung mit einem halboffenen Zeitraum einschließlich Punktterminen. */
export function overlaps(startsAt: string, endsAt: string, from: number, until: number) {
  const start = Date.parse(startsAt), end = Date.parse(endsAt)
  return start < until && (end > from || (start === end && start >= from))
}
