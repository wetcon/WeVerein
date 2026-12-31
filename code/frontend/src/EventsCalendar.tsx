import { addCalendarDays, addCalendarMonths, calendarMonthDays, calendarPeriod, mondayOf, overlaps, startOfZonedDay, zonedInput } from './eventCalendarTime'
import type { CalendarView } from './eventCalendarTime'
import NavigationIcon from './NavigationIcon'
import type { ReactNode } from 'react'

/** Gemeinsame Daten eines im Kalender angezeigten Termins. */
export type CalendarEvent = {
  eventId: string
  title: string
  startsAt: string
  endsAt: string
  locationName: string | null
  visibility: string
  cancelledAt?: string | null
}

type Props<T extends CalendarEvent> = {
  events: T[]
  selected: string
  today: string
  view: CalendarView
  zone: string
  canWrite: boolean
  available: boolean
  onSelect: (day: string) => void
  onToday: () => void
  onView: (view: CalendarView) => void
  onOpen: (item: T) => void
  onCreate: (day: string, time?: string) => void
  renderDayEvents?: (items: T[]) => ReactNode
  filters?: ReactNode
  filtersOpen?: boolean
  onToggleFilters?: () => void
  activeFilterCount?: number
}

const weekdays = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So']

/** Formatiert ein Datum unabhängig von der Zeitzone des Browsers. */
function dateLabel(day: string, options: Intl.DateTimeFormatOptions) {
  return new Intl.DateTimeFormat('de-DE', { ...options, timeZone: 'UTC' }).format(new Date(`${day}T12:00:00Z`))
}

/** Zeigt einen bedienbaren Kalender mit Tagesliste und periodischer Navigation. */
export default function EventsCalendar<T extends CalendarEvent>({ events, selected, today, view, zone, canWrite, available, onSelect, onToday, onView, onOpen, onCreate, renderDayEvents, filters, filtersOpen = false, onToggleFilters, activeFilterCount = 0 }: Props<T>) {
  const cache = new Map<string, number>()
  /** Bestimmt und merkt sich die Organisationszeit einer Tagesgrenze. */
  function boundary(day: string) {
    let value = cache.get(day)
    if (value === undefined) { value = startOfZonedDay(day, zone); cache.set(day, value) }
    return value
  }
  /** Gibt die Termine zurück, die einen bestimmten Kalendertag überschneiden. */
  function dayEvents(day: string) {
    return events.filter(item => overlaps(item.startsAt, item.endsAt, boundary(day), boundary(addCalendarDays(day, 1))))
  }
  /** Zeigt einen Kalendertag mit zugänglicher Auswahl und Terminanzahl. */
  function dayButton(day: string, compact = false) {
    const count = dayEvents(day).length
    return <button type="button" className={`event-calendar__date${day === today ? ' is-today' : ''}${day.slice(0, 7) !== selected.slice(0, 7) ? ' is-outside' : ''}${count ? ' has-events' : ''}`} aria-pressed={day === selected} aria-label={`${dateLabel(day, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })}${day === today ? ', heute' : ''}, ${count} ${count === 1 ? 'Termin' : 'Termine'}`} onClick={event => { event.stopPropagation(); onSelect(day); if (compact) onView('month') }}>{Number(day.slice(8))}</button>
  }
  /** Zeigt einen Termin als zugängliche Aktion mit Beginnzeit und Absagestatus. */
  function eventButton(item: T) {
    return <button key={item.eventId} type="button" className={`event-calendar__event${item.cancelledAt ? ' is-cancelled' : ''}`} onClick={event => { event.stopPropagation(); onOpen(item) }}><span>{zonedInput(item.startsAt, zone).slice(11)}{item.cancelledAt && ' · Abgesagt'}</span><strong>{item.title}</strong></button>
  }
  /** Wechselt entsprechend der aktuellen Darstellung um einen Zeitraum. */
  function move(direction: number) {
    if (view === 'week') onSelect(addCalendarDays(selected, direction * 7))
    else if (view === 'year') onSelect(addCalendarMonths(selected, direction * 12))
    else onSelect(addCalendarMonths(selected, direction))
  }
  const period = calendarPeriod(selected, view)
  const periodCount = events.filter(item => overlaps(item.startsAt, item.endsAt, boundary(period.start), boundary(period.end))).length
  const title = view === 'week'
    ? `${dateLabel(period.start, { day: '2-digit', month: '2-digit', year: 'numeric' })} – ${dateLabel(addCalendarDays(period.end, -1), { day: '2-digit', month: '2-digit', year: 'numeric' })}`
    : view === 'year' ? selected.slice(0, 4) : dateLabel(selected, { month: 'long', year: 'numeric' })
  const selectedEvents = dayEvents(selected)
  const monthDays = calendarMonthDays(selected)
  const weekDays = Array.from({ length: 7 }, (_, i) => addCalendarDays(mondayOf(selected), i))
  return <section className="event-calendar" aria-label="Terminkalender">
    <div className="event-calendar__toolbar">
      <h2 aria-live="polite">{title}</h2>
      <div className="event-calendar__navigation" role="group" aria-label="Zeitraum wechseln">
        <button className="dt-btn dt-btn--secondary" type="button" onClick={() => move(-1)} aria-label="Vorheriger Zeitraum">‹</button>
        <button className="dt-btn dt-btn--secondary" type="button" onClick={() => move(1)} aria-label="Nächster Zeitraum">›</button>
        <button className="dt-btn dt-btn--secondary" type="button" onClick={onToday}>Heute</button>
      </div>
      <div className="event-calendar__views" role="group" aria-label="Ansicht wählen">
        {([['week', 'Woche', 'week'], ['month', 'Monat', 'calendar'], ['year', 'Jahr', 'year'], ['list', 'Liste', 'meetings']] as const).map(([value, text, icon]) => <button key={value} type="button" className="dt-btn dt-btn--secondary" aria-pressed={view === value} onClick={() => onView(value)}><NavigationIcon name={icon} /><span>{text}</span></button>)}
      </div>
      {onToggleFilters && <button type="button" className={`dt-btn dt-btn--secondary event-calendar__search-toggle${filtersOpen ? ' is-open' : ''}`} aria-expanded={filtersOpen} aria-controls="event-calendar-filters" aria-label={`Termine suchen${activeFilterCount ? `, ${activeFilterCount} Filter aktiv` : ''}`} onClick={onToggleFilters}><NavigationIcon name="search" />{activeFilterCount > 0 && <span className="event-calendar__filter-count" aria-hidden="true">{activeFilterCount}</span>}</button>}
    </div>
    {filters && <div id="event-calendar-filters" className="event-calendar__filters" role="search" hidden={!filtersOpen}>{filters}</div>}
    {available && <><p className="dt-muted event-calendar__count" aria-live="polite">{periodCount} {periodCount === 1 ? 'Termin' : 'Termine'} im angezeigten Zeitraum</p>
    {view === 'month' && <div className="event-calendar__month">
      <div className="event-calendar__weekdays">{weekdays.map(day => <div key={day}>{day}</div>)}</div>
      <div className="event-calendar__grid">{monthDays.map(day => <div key={day} className="event-calendar__cell" onClick={() => { if (canWrite) onCreate(day) }}>{dayButton(day)}<div className="event-calendar__cell-events">{dayEvents(day).map(eventButton)}</div></div>)}</div>
    </div>}
    {view === 'week' && <>
      <div className="event-calendar__weekdays event-calendar__weekdays--mobile">{weekDays.map((day, i) => <div key={day}><span>{weekdays[i]}</span>{dayButton(day)}</div>)}</div>
      <div className="event-calendar__week-scroll" tabIndex={0} aria-label="Wochenzeitplan">
        <div className="event-calendar__week"><div className="event-calendar__hour-column"><div className="event-calendar__week-heading" />{Array.from({ length: 24 }, (_, hour) => <div className="event-calendar__hour" key={hour}>{String(hour).padStart(2, '0')}:00</div>)}</div>
          {weekDays.map((day, i) => <div className="event-calendar__week-day" key={day}><div className="event-calendar__week-heading">{weekdays[i]} {dayButton(day)}</div><div className="event-calendar__slots">{Array.from({ length: 48 }, (_, slot) => { const time = `${String(Math.floor(slot / 2)).padStart(2, '0')}:${slot % 2 ? '30' : '00'}`; return canWrite ? <button type="button" key={slot} aria-label={`Termin am ${dateLabel(day, { day: 'numeric', month: 'long', year: 'numeric' })} um ${time} anlegen`} onClick={() => onCreate(day, time)} /> : <div className="event-calendar__slot" key={slot} /> })}
            <div className="event-calendar__week-events">{dayEvents(day).map((item, index, all) => { const localStart = zonedInput(item.startsAt, zone), localEnd = zonedInput(item.endsAt, zone); const start = localStart.slice(0, 10) < day ? 0 : Number(localStart.slice(11, 13)) * 60 + Number(localStart.slice(14, 16)); const end = localEnd.slice(0, 10) > day ? 1440 : Number(localEnd.slice(11, 13)) * 60 + Number(localEnd.slice(14, 16)); return <div key={item.eventId} className="event-calendar__week-event" style={{ top: `${start / 30 * 24}px`, minHeight: `${Math.max(24, (end - start) / 30 * 24)}px`, left: `${index / all.length * 100}%`, width: `${100 / all.length}%` }}>{eventButton(item)}</div> })}</div>
          </div></div>)}
        </div>
      </div>
    </>}
    {view === 'year' && <div className="event-calendar__year">{Array.from({ length: 12 }, (_, index) => {
      const month = `${selected.slice(0, 4)}-${String(index + 1).padStart(2, '0')}-01`
      const next = addCalendarMonths(month, 1)
      const blanks = Math.round((Date.parse(`${month}T00:00:00Z`) - Date.parse(`${mondayOf(month)}T00:00:00Z`)) / 86_400_000)
      const days = Array.from({ length: Math.round((Date.parse(`${next}T00:00:00Z`) - Date.parse(`${month}T00:00:00Z`)) / 86_400_000) }, (_, i) => addCalendarDays(month, i))
      return <section className="event-calendar__mini" key={month}><h3><button type="button" onClick={() => { onSelect(month); onView('month') }}>{dateLabel(month, { month: 'long' })}</button></h3><div className="event-calendar__mini-grid">{weekdays.map(day => <span key={day}>{day}</span>)}{Array.from({ length: blanks }, (_, i) => <span key={`blank-${i}`} />)}{days.map(day => <div key={day}>{dayButton(day, true)}</div>)}</div></section>
    })}</div>}
    {(view === 'month' || view === 'week') && <section className="event-calendar__day" aria-label="Termine am ausgewählten Tag"><h3>{dateLabel(selected, { weekday: 'long', day: 'numeric', month: 'long' })}</h3>{canWrite && <button type="button" className="dt-btn dt-btn--secondary" onClick={() => onCreate(selected)}>Termin an diesem Tag anlegen</button>}{selectedEvents.length === 0 ? <p className="dt-muted">Keine Termine an diesem Tag.</p> : renderDayEvents ? renderDayEvents(selectedEvents) : <ul>{selectedEvents.map(item => <li key={item.eventId}><button type="button" onClick={() => onOpen(item)}><strong>{item.title}</strong><span>{zonedInput(item.startsAt, zone).replace('T', ' ')} · {item.locationName ?? 'Kein Ort'}{item.cancelledAt && ' · Abgesagt'}</span></button></li>)}</ul>}</section>}</>}
  </section>
}
