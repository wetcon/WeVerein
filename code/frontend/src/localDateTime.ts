/**
 * Hilfsfunktionen für lokale Zeitangaben in `datetime-local`-Eingaben.
 *
 * Die Felder arbeiten ohne Zeitzone im Format `YYYY-MM-DDTHH:mm`. Alle Zeiträume
 * (Termine, Sitzungen, Kurstermine, Umfragen) verwenden dieselben Regeln: Der
 * Beginn wird eingegeben, die Endezeit folgt standardmäßig eine Stunde später.
 */

/** Standard-Dauer eines neuen Zeitraums in Stunden. */
export const DEFAULT_END_OFFSET_HOURS = 1

const pad = (value: number) => String(value).padStart(2, '0')

/** Formatiert ein Datum als lokalen `datetime-local`-Wert ohne Sekunden und Zeitzone. */
export function formatLocalInput(date: Date) {
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

/** Wandelt einen ISO-Zeitpunkt in einen lokalen `datetime-local`-Wert um; leere oder ungültige Werte ergeben einen leeren Text. */
export function toLocalInput(value: string | null) {
  if (!value) return ''
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : formatLocalInput(date)
}

/** Liest einen lokalen `datetime-local`-Wert als lokales Datum; leere oder ungültige Werte ergeben `null`. */
export function parseLocalInput(value: string) {
  if (!value) return null
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? null : date
}

/** Erzeugt einen lokalen `datetime-local`-Wert für eine Zeit, die um die angegebene Stundenzahl in der Zukunft liegt. */
export function futureLocal(hours: number) {
  return formatLocalInput(new Date(Date.now() + hours * 3_600_000))
}

/** Verschiebt einen lokalen `datetime-local`-Wert um die angegebene Stundenzahl; leere oder ungültige Werte bleiben leer. */
export function addHoursLocal(value: string, hours: number) {
  const date = parseLocalInput(value)
  return date ? formatLocalInput(new Date(date.getTime() + hours * 3_600_000)) : ''
}

/**
 * Prüft, ob ein `datetime-local`-Wert vollständig nach `YYYY-MM-DDTHH:mm` vorliegt und ein
 * gültiges Datum mit gültiger Uhrzeit beschreibt. Segment-Zwischenwerte des Browsers sind ungültig.
 */
export function isValidLocalInput(value: string) {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value)) return false
  const date = new Date(value)
  return !Number.isNaN(date.getTime()) && formatLocalInput(date) === value
}

/** Liefert die Standard-Endezeit zu einer Beginnzeit und optionaler Dauer; eine leere Beginnzeit bleibt leer. */
export function defaultEndForStart(start: string, hours = DEFAULT_END_OFFSET_HOURS) {
  return addHoursLocal(start, hours)
}

/** Felder eines Entwurfs mit Beginn- und Endezeit. */
export type RangeDraft = {
  startsAtLocal: string
  endsAtLocal: string
  /** Automatisch vorgeschlagene Endezeit zur aktuellen Beginnzeit, solange sie nicht geändert wurde. */
  suggestedEndsAtLocal?: string
}

/**
 * Wendet eine Eingabe der Beginnzeit auf einen Zeitraum an: Die Endezeit wird auf
 * Beginn plus Standarddauer gesetzt, solange sie leer ist, noch dem automatischen
 * Vorschlag entspricht oder fehlt. Eine vom Anwender geänderte Endezeit bleibt erhalten.
 * Zwischenwerte des Browsers werden über die separaten Feld-Handler im Formular abgefangen.
 */
export function applyStartTimeChange<T extends RangeDraft>(draft: T, startsAtLocal: string, hours = DEFAULT_END_OFFSET_HOURS): T & RangeDraft {
  const suggested = defaultEndForStart(startsAtLocal, hours)
  const keepManualEnd = Boolean(draft.endsAtLocal) && draft.endsAtLocal !== draft.suggestedEndsAtLocal
  return { ...draft, startsAtLocal, endsAtLocal: keepManualEnd ? draft.endsAtLocal : suggested, suggestedEndsAtLocal: suggested }
}

/** Kennzeichnet eine geänderte Endezeit als manuell, damit spätere Änderungen der Beginnzeit sie nicht überschreiben. */
export function applyEndTimeChange<T extends RangeDraft>(draft: T, endsAtLocal: string): T & RangeDraft {
  return { ...draft, endsAtLocal, suggestedEndsAtLocal: '' }
}
