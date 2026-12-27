import { useEffect, useMemo, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError, api, formatDateTime, statusLabel, visibilityLabel } from './meetingShared'
import type { Attachment, Meeting, MeetingAgendaItem } from './meetingShared'

type ResolutionDraft = {
  key: string
  resolutionId: string | null
  agendaItemId: string | null
  text: string
  result: string
}

type MinutesDraft = {
  minutes: string
  items: Record<string, string>
  resolutions: ResolutionDraft[]
}

type FieldIssue = {
  section: string
  message: string
  resolutionKey?: string
  field?: 'text' | 'result' | 'minutes'
}

type Props = {
  meetingId: string
  timeZone: string
  canWrite: boolean
  onBack: () => void
}

const GENERAL = 'general'

/** Erstellt den Eingabestand aus dem zuletzt bestätigten Sitzungsstand. */
function draftFromMeeting(meeting: Meeting): MinutesDraft {
  return {
    minutes: meeting.minutes ?? '',
    items: Object.fromEntries((meeting.agendaItems ?? []).map((item) => [item.agendaItemId, item.minutes ?? ''])),
    resolutions: meeting.resolutions.map((resolution) => ({
      key: resolution.resolutionId,
      resolutionId: resolution.resolutionId,
      agendaItemId: resolution.agendaItemId ?? null,
      text: resolution.text,
      result: resolution.result,
    })),
  }
}

/** Erzeugt einen vergleichbaren Text für den ungespeicherten Eingabestand. */
function comparableDraft(draft: MinutesDraft, removed: string[]) {
  return JSON.stringify({
    minutes: draft.minutes,
    items: Object.entries(draft.items).sort(([left], [right]) => left.localeCompare(right)),
    resolutions: draft.resolutions.map((resolution) => ({
      resolutionId: resolution.resolutionId,
      agendaItemId: resolution.agendaItemId,
      text: resolution.text,
      result: resolution.result,
    })),
    removed: [...removed].sort(),
  })
}

/** Zeigt die Sitzung als eingebettete Seite mit lesbarem Protokoll und direkter Pflege je Abschnitt. */
export default function MeetingDetailPage({ meetingId, timeZone, canWrite, onBack }: Props) {
  const [meeting, setMeeting] = useState<Meeting | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [busy, setBusy] = useState(false)
  const [draft, setDraft] = useState<MinutesDraft | null>(null)
  const [removedResolutions, setRemovedResolutions] = useState<string[]>([])
  const [editing, setEditing] = useState<string | null>(null)
  const [activeSection, setActiveSection] = useState<string>(GENERAL)
  const [fieldIssue, setFieldIssue] = useState<FieldIssue | null>(null)
  const [manageError, setManageError] = useState('')
  const [manageNotice, setManageNotice] = useState('')
  const [statusDraft, setStatusDraft] = useState('Draft')
  const [videoDraft, setVideoDraft] = useState('')
  const [agendaTitle, setAgendaTitle] = useState('')
  const [attachmentFile, setAttachmentFile] = useState<File | null>(null)
  const newKey = useRef(0)

  useEffect(() => {
    let active = true
    setLoading(true); setError(''); setNotice(''); setFieldIssue(null); setManageError(''); setManageNotice('')
    api<Meeting>(`/api/meetings/${encodeURIComponent(meetingId)}`)
      .then((loaded) => {
        if (!active) return
        const normalized = { ...loaded, agendaItems: loaded.agendaItems ?? [] }
        setMeeting(normalized)
        setDraft(draftFromMeeting(normalized))
        setRemovedResolutions([])
        setStatusDraft(normalized.status)
        setVideoDraft(normalized.videoMeetingUrl ?? '')
        const first = normalized.agendaItems?.[0]?.agendaItemId ?? GENERAL
        setActiveSection(first)
        setEditing(canWrite ? first : null)
      })
      .catch((cause: unknown) => {
        if (active) setError(cause instanceof Error ? cause.message : 'Die Sitzung konnte nicht geladen werden.')
      })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [meetingId, canWrite])

  const baseDraft = useMemo(() => meeting ? draftFromMeeting(meeting) : null, [meeting])
  const isDirty = Boolean(canWrite && draft && baseDraft &&
    comparableDraft(draft, removedResolutions) !== comparableDraft(baseDraft, []))
  const agendaItems = meeting?.agendaItems ?? []

  useEffect(() => {
    if (!editing) return
    const element = document.getElementById(editing === GENERAL ? 'minutes-general' : `minutes-${editing}`)
    const section = document.getElementById(sectionElementId(editing))
    section?.scrollIntoView({ block: 'nearest' })
    element?.focus({ preventScroll: true })
  }, [editing, loading])

  useEffect(() => {
    if (!fieldIssue) return
    const element = fieldIssue.resolutionKey
      ? document.getElementById(`resolution-${fieldIssue.resolutionKey}-${fieldIssue.field === 'result' ? 'result' : 'text'}`)
      : document.getElementById(fieldIssue.section === GENERAL ? 'minutes-general' : `minutes-${fieldIssue.section}`)
    element?.focus({ preventScroll: true })
  }, [fieldIssue])

  useEffect(() => {
    if (!isDirty) return
    const beforeUnload = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    const guardNavigation = (event: MouseEvent) => {
      const target = event.target
      if (!(target instanceof Element) || !target.closest('.dt-sidebar button')) return
      if (!window.confirm('Es gibt ungespeicherte Änderungen. Möchten Sie die Seite wirklich verlassen?')) {
        event.preventDefault(); event.stopImmediatePropagation()
      }
    }
    window.addEventListener('beforeunload', beforeUnload)
    document.addEventListener('click', guardNavigation, true)
    return () => {
      window.removeEventListener('beforeunload', beforeUnload)
      document.removeEventListener('click', guardNavigation, true)
    }
  }, [isDirty])

  /** Liefert die DOM-Kennung eines Protokollabschnitts. */
  function sectionElementId(section: string) {
    return section === GENERAL ? 'meeting-section-general' : `meeting-section-${section}`
  }

  /** Springt zu einem Abschnitt und öffnet ihn beim Mitschreiben direkt als Schreibfeld. */
  function jumpToSection(section: string) {
    setActiveSection(section)
    setFieldIssue(null)
    if (editing !== null) {
      setEditing(section)
      return
    }
    const element = document.getElementById(sectionElementId(section))
    element?.scrollIntoView({ block: 'start' })
    element?.focus({ preventScroll: true })
  }

  /** Öffnet die Bearbeitung eines Abschnitts oder zeigt ihn fertig als Text an. */
  function toggleSection(section: string, open: boolean) {
    setFieldIssue(null)
    setEditing(open ? section : null)
    if (!open) requestAnimationFrame(() => document.getElementById(sectionElementId(section))?.focus())
  }

  /** Öffnet beim Mitschreiben den unmittelbar folgenden Abschnitt. */
  function nextSection(current: string) {
    const order = [GENERAL, ...agendaItems.map((item) => item.agendaItemId)]
    const index = order.indexOf(current)
    if (index >= 0 && index < order.length - 1) {
      const next = order[index + 1]
      setActiveSection(next); setFieldIssue(null); setEditing(next)
    }
  }

  /** Prüft, ob ein Abschnitt ungespeicherte Texte, Beschlüsse oder Löschungen enthält. */
  function sectionHasUnsavedChanges(section: string) {
    if (!draft || !baseDraft || !meeting) return false
    if (section !== GENERAL && draft.items[section] !== baseDraft.items[section]) return true
    const current = draft.resolutions.filter((item) => (item.agendaItemId ?? GENERAL) === section)
      .map(({ key: _key, ...item }) => item)
    const original = baseDraft.resolutions.filter((item) => (item.agendaItemId ?? GENERAL) === section)
      .map(({ key: _key, ...item }) => item)
    if (JSON.stringify(current) !== JSON.stringify(original)) return true
    return removedResolutions.some((removedId) => {
      const removed = meeting.resolutions.find((item) => item.resolutionId === removedId)
      return (removed?.agendaItemId ?? GENERAL) === section
    })
  }

  /** Speichert allgemeinen Text, alle TOP-Texte und Beschlussänderungen in einer Anfrage. */
  async function saveMinutes() {
    if (!meeting || !draft) return
    const invalid = draft.resolutions.find((item) => !item.text.trim())
      ?? draft.resolutions.find((item) => !item.result.trim())
    if (invalid) {
      const field = !invalid.text.trim() ? 'text' : 'result'
      setByIssue({
        section: invalid.agendaItemId ?? GENERAL,
        resolutionKey: invalid.key,
        field,
        message: field === 'text' ? 'Bitte geben Sie einen Beschlusstext ein.' : 'Bitte geben Sie ein Ergebnis ein.',
      })
      return
    }
    setBusy(true); setError(''); setNotice(''); setFieldIssue(null)
    const payload = {
      minutes: draft.minutes,
      items: agendaItems.map((item) => ({ agendaItemId: item.agendaItemId, minutes: draft.items[item.agendaItemId] ?? '' })),
      resolutions: [
        ...draft.resolutions.map((item) => ({
          resolutionId: item.resolutionId,
          agendaItemId: item.agendaItemId,
          text: item.text,
          result: item.result,
        })),
        ...removedResolutions.map((resolutionId) => ({ resolutionId, remove: true })),
      ],
    }
    try {
      const updated = await api<Meeting>(`/api/meetings/${encodeURIComponent(meeting.meetingId)}/minutes`, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload),
      })
      const normalized = { ...updated, agendaItems: updated.agendaItems ?? [] }
      setMeeting(normalized)
      setDraft(draftFromMeeting(normalized))
      setRemovedResolutions([])
      setEditing(null)
      setNotice('Das Protokoll wurde gespeichert.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Das Protokoll konnte nicht gespeichert werden.')
      if (cause instanceof ApiError) {
        const issue = issueFromApiError(cause, draft, payload.resolutions.length)
        if (issue) setByIssue(issue)
      }
    } finally { setBusy(false) }
  }

  /** Öffnet den betroffenen Abschnitt und zeigt einen Feldfehler direkt am Feld. */
  function setByIssue(issue: FieldIssue) {
    setFieldIssue(issue)
    setEditing(issue.section)
    setActiveSection(issue.section)
  }

  /** Ordnet strukturierte Backend-Fehler dem betroffenen Abschnitt und Beschlussfeld zu. */
  function issueFromApiError(cause: ApiError, current: MinutesDraft, payloadCount: number): FieldIssue | null {
    for (const [key, messages] of Object.entries(cause.errors)) {
      const message = messages[0]
      if (!message) continue
      const resolutionMatch = key.match(/^resolutions\[(\d+)\]\.(text|result)$/i)
      if (resolutionMatch && Number(resolutionMatch[1]) < payloadCount) {
        const resolution = current.resolutions[Number(resolutionMatch[1])]
        if (resolution) return {
          section: resolution.agendaItemId ?? GENERAL, resolutionKey: resolution.key,
          field: resolutionMatch[2].toLowerCase() as 'text' | 'result', message,
        }
      }
      const itemMatch = key.match(/^items\[(\d+)\]/i)
      if (itemMatch) {
        const item = agendaItems[Number(itemMatch[1])]
        if (item) return { section: item.agendaItemId, field: 'minutes', message }
      }
      if (/^minutes$/i.test(key)) return { section: GENERAL, message }
    }
    return null
  }

  /** Öffnet einen neuen Beschluss im Abschnitt und fokussiert dessen Textfeld. */
  function addResolution(section: string) {
    if (!draft) return
    const key = `new-${++newKey.current}`
    setFieldIssue(null)
    setDraft({
      ...draft,
      resolutions: [...draft.resolutions, {
        key, resolutionId: null, agendaItemId: section === GENERAL ? null : section, text: '', result: '',
      }],
    })
    requestAnimationFrame(() => document.getElementById(`resolution-${key}-text`)?.focus())
  }

  /** Entfernt einen Beschluss nach Bestätigung aus dem gemeinsamen Speicherstand. */
  function removeResolution(resolution: ResolutionDraft) {
    if (!draft || !window.confirm('Diesen Beschluss wirklich entfernen?')) return
    setDraft({ ...draft, resolutions: draft.resolutions.filter((item) => item.key !== resolution.key) })
    if (resolution.resolutionId) setRemovedResolutions([...removedResolutions, resolution.resolutionId])
    setFieldIssue(null)
  }

  /** Speichert die Tagesordnung mit stabilen Kennungen und erhält ungespeicherte Protokolleingaben. */
  async function saveAgenda(entries: { agendaItemId?: string; title: string }[]) {
    if (!meeting) return false
    setBusy(true); setManageError(''); setManageNotice(''); setNotice('')
    try {
      const updated = await api<Meeting>(`/api/meetings/${encodeURIComponent(meeting.meetingId)}/agenda`, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ entries }),
      })
      const normalized = { ...updated, agendaItems: updated.agendaItems ?? [] }
      const ids = new Set(normalized.agendaItems.map((item) => item.agendaItemId))
      setMeeting(normalized)
      setDraft((current) => current ? {
        ...current,
        items: Object.fromEntries(normalized.agendaItems.map((item) => [
          item.agendaItemId, current.items[item.agendaItemId] ?? item.minutes ?? '',
        ])),
        resolutions: current.resolutions.filter((resolution) => !resolution.agendaItemId || ids.has(resolution.agendaItemId)),
      } : draftFromMeeting(normalized))
      return true
    } catch (cause) {
      const message = cause instanceof Error ? cause.message : 'Die Tagesordnung konnte nicht gespeichert werden.'
      setManageError(message)
      return false
    } finally { setBusy(false) }
  }

  /** Fügt einen neuen Tagesordnungspunkt hinzu. */
  async function addAgendaPoint(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!agendaTitle.trim()) return
    const saved = await saveAgenda([
      ...agendaItems.map((item) => ({ agendaItemId: item.agendaItemId, title: item.title })),
      { title: agendaTitle.trim() },
    ])
    if (saved) { setAgendaTitle(''); setManageNotice('Der Tagesordnungspunkt wurde hinzugefügt.') }
  }

  /** Verschiebt einen Tagesordnungspunkt um eine Position. */
  async function moveAgendaPoint(index: number, offset: number) {
    const target = index + offset
    if (target < 0 || target >= agendaItems.length) return
    const next = [...agendaItems]
    ;[next[index], next[target]] = [next[target], next[index]]
    if (await saveAgenda(next.map((item) => ({ agendaItemId: item.agendaItemId, title: item.title }))))
      setManageNotice('Die Tagesordnung wurde gespeichert.')
  }

  /** Verhindert das Entfernen dokumentierter oder ungespeicherter Punkte und entfernt leere Punkte. */
  async function removeAgendaPoint(item: MeetingAgendaItem) {
    if (sectionHasUnsavedChanges(item.agendaItemId)) {
      const message = `Der Tagesordnungspunkt „${item.title}“ enthält ungespeicherte Eingaben. Speichern Sie zuerst das Protokoll.`
      setManageError(message)
      return
    }
    const remaining = agendaItems.filter((entry) => entry.agendaItemId !== item.agendaItemId)
    const saved = await saveAgenda(remaining.map((entry) => ({ agendaItemId: entry.agendaItemId, title: entry.title })))
    if (saved) {
      setManageNotice('Der Tagesordnungspunkt wurde entfernt.')
      if (editing === item.agendaItemId) setEditing(remaining[0]?.agendaItemId ?? GENERAL)
      if (activeSection === item.agendaItemId) setActiveSection(remaining[0]?.agendaItemId ?? GENERAL)
    }
  }

  /** Speichert Sitzungsstatus und Videomeeting-Link, ohne offene Protokolleingaben zu verlieren. */
  async function saveMeetingMetadata() {
    if (!meeting) return
    setBusy(true); setManageError(''); setManageNotice(''); setError(''); setNotice('')
    try {
      const fresh = await api<Meeting>(`/api/meetings/${encodeURIComponent(meeting.meetingId)}`, {
        method: 'PATCH', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          status: statusDraft,
          videoMeetingUrl: videoDraft.trim() || null,
          clearVideoMeetingUrl: videoDraft.trim().length === 0,
        }),
      })
      setMeeting((current) => current ? {
        ...current,
        status: fresh.status,
        publishedAt: fresh.publishedAt,
        videoMeetingUrl: fresh.videoMeetingUrl,
      } : fresh)
      setManageNotice('Die Sitzung wurde gespeichert.')
    } catch (cause) {
      const message = cause instanceof Error ? cause.message : 'Die Sitzung konnte nicht gespeichert werden.'
      setManageError(message)
    } finally { setBusy(false) }
  }

  /** Lädt eine Anlage hoch und aktualisiert die Anlagenliste. */
  async function uploadAttachment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!meeting || !attachmentFile) return
    setBusy(true); setManageError(''); setManageNotice('')
    try {
      const form = new FormData()
      form.append('file', attachmentFile)
      await api<Attachment>(`/api/meetings/${encodeURIComponent(meeting.meetingId)}/attachments`, { method: 'POST', body: form })
      const fresh = await api<Meeting>(`/api/meetings/${encodeURIComponent(meeting.meetingId)}`)
      setMeeting((current) => current ? { ...current, attachments: fresh.attachments } : current)
      setAttachmentFile(null); setManageNotice('Die Anlage wurde hinzugefügt.')
    } catch (cause) {
      const message = cause instanceof Error ? cause.message : 'Die Anlage konnte nicht hinzugefügt werden.'
      setManageError(message)
    } finally { setBusy(false) }
  }

  /** Entfernt eine Anlage nach Bestätigung. */
  async function deleteAttachment(item: Attachment) {
    if (!meeting || !window.confirm(`Anlage „${item.fileName}“ wirklich entfernen?`)) return
    setBusy(true); setManageError(''); setManageNotice('')
    try {
      await api(`/api/meetings/${encodeURIComponent(meeting.meetingId)}/attachments/${encodeURIComponent(item.meetingAttachmentId)}`, { method: 'DELETE' })
      setMeeting((current) => current ? {
        ...current, attachments: current.attachments.filter((attachment) => attachment.meetingAttachmentId !== item.meetingAttachmentId),
      } : current)
      setManageNotice('Die Anlage wurde entfernt.')
    } catch (cause) {
      const message = cause instanceof Error ? cause.message : 'Die Anlage konnte nicht entfernt werden.'
      setManageError(message)
    } finally { setBusy(false) }
  }

  /** Verlässt die Sitzungsseite nach Rückfrage bei ungespeicherten Änderungen. */
  function leaveDetail() {
    if (isDirty && !window.confirm('Es gibt ungespeicherte Änderungen. Möchten Sie die Sitzung wirklich verlassen?')) return
    onBack()
  }

  /** Aktualisiert den Text eines Abschnitts im gemeinsamen Eingabestand. */
  function updateItemMinutes(section: string, value: string) {
    if (!draft) return
    setDraft({ ...draft, items: { ...draft.items, [section]: value } })
    setFieldIssue(null)
  }

  /** Aktualisiert Text oder Ergebnis eines Beschlusses im gemeinsamen Eingabestand. */
  function updateResolution(key: string, field: 'text' | 'result', value: string) {
    if (!draft) return
    setDraft({
      ...draft,
      resolutions: draft.resolutions.map((item) => item.key === key ? { ...item, [field]: value } : item),
    })
    setFieldIssue(null)
  }

  /** Stellt Beschlüsse eines Abschnitts als lesbare Liste oder im Schreibmodus als Felder dar. */
  function renderResolutions(section: string, open: boolean) {
    if (!draft) return null
    const sectionResolutions = draft.resolutions.filter((item) => (item.agendaItemId ?? GENERAL) === section)
    if (sectionResolutions.length === 0) return null
    return <div className="meeting-decisions">
      {sectionResolutions.map((resolution, index) => {
        const textId = `resolution-${resolution.key}-text`
        const resultId = `resolution-${resolution.key}-result`
        if (!open) return <div className="meeting-decision" key={resolution.key}>
          <strong>Beschluss</strong>
          <p>{resolution.text}</p>
          <span>{resolution.result}</span>
        </div>
        const textInvalid = fieldIssue?.resolutionKey === resolution.key && fieldIssue.field === 'text'
        const resultInvalid = fieldIssue?.resolutionKey === resolution.key && fieldIssue.field === 'result'
        return <div className="meeting-decision meeting-decision--edit" key={resolution.key}>
          <label className="dt-field" htmlFor={textId}>
            <span className="dt-field__label">Beschluss {index + 1}</span>
            <textarea id={textId} className={`dt-input ${textInvalid ? 'is-error' : ''}`} maxLength={5000}
              aria-invalid={textInvalid || undefined} aria-describedby={textInvalid ? `${textId}-error` : undefined}
              value={resolution.text} onChange={(event) => updateResolution(resolution.key, 'text', event.target.value)} />
          </label>
          {textInvalid && <p className="dt-field__error" id={`${textId}-error`} role="alert">{fieldIssue.message}</p>}
          <label className="dt-field" htmlFor={resultId}>
            <span className="dt-field__label">Ergebnis {index + 1}</span>
            <input id={resultId} className={`dt-input ${resultInvalid ? 'is-error' : ''}`} maxLength={200}
              placeholder="z. B. Angenommen · 7 Ja, 0 Nein" aria-invalid={resultInvalid || undefined}
              aria-describedby={resultInvalid ? `${resultId}-error` : undefined}
              value={resolution.result} onChange={(event) => updateResolution(resolution.key, 'result', event.target.value)} />
          </label>
          {resultInvalid && <p className="dt-field__error" id={`${resultId}-error`} role="alert">{fieldIssue.message}</p>}
          <button className="dt-iconbtn dt-iconbtn--danger meeting-decision__remove" type="button"
            aria-label={`Beschluss ${index + 1} entfernen`} onClick={() => removeResolution(resolution)}>Beschluss entfernen</button>
        </div>
      })}
    </div>
  }

  /** Stellt die Eingabeaktionen eines geöffneten Protokollabschnitts bereit. */
  function renderEditorActions(section: string, open: boolean) {
    if (!open || !canWrite || !draft) return null
    const next = nextSectionId(section)
    return <div className="meeting-editor-actions">
      <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => addResolution(section)}>
        Beschluss erfassen
      </button>
      <div className="profile-actions">
        <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => toggleSection(section, false)}>Fertig</button>
        {next && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => nextSection(section)}>Nächster TOP</button>}
      </div>
    </div>
  }

  /** Ermittelt den folgenden Abschnitt abhängig von der aktuellen Tagesordnung. */
  function nextSectionId(section: string) {
    const order = [GENERAL, ...agendaItems.map((item) => item.agendaItemId)]
    const index = order.indexOf(section)
    return index >= 0 && index < order.length - 1 ? order[index + 1] : null
  }

  /** Zeigt einen Protokollabschnitt mit lesbarem Text oder direktem Schreibfeld dar. */
  function renderSection(section: string, label: string, title: string) {
    if (!draft) return null
    const open = canWrite && editing === section
    const value = section === GENERAL ? draft.minutes : draft.items[section] ?? ''
    const minutesInvalid = fieldIssue?.section === section && fieldIssue.field === 'minutes'
    const inputId = section === GENERAL ? 'minutes-general' : `minutes-${section}`
    return <section key={section} id={sectionElementId(section)} tabIndex={-1}
      className={`meeting-doc-section ${open ? 'meeting-doc-section--editing' : ''}`} aria-label={label}>
      <div className="meeting-doc-section__head">
        <div><small>{section === GENERAL ? 'Allgemein' : label}</small><h3>{title}</h3></div>
        {canWrite && !open && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy}
          onClick={() => toggleSection(section, true)}>{value.trim() ? 'Bearbeiten' : 'Mitschreiben'}</button>}
      </div>
      {open ? <>
        <label className="dt-field" htmlFor={inputId}>
          <span className="dt-field__label">Protokolltext</span>
          <textarea id={inputId} className={`dt-input meeting-minutes-input ${minutesInvalid ? 'is-error' : ''}`}
            maxLength={20000} placeholder="Was wurde besprochen?"
            aria-invalid={minutesInvalid || undefined} aria-describedby={minutesInvalid ? `${inputId}-error` : undefined}
            value={value} onChange={(event) => {
              if (section === GENERAL) setDraft({ ...draft, minutes: event.target.value })
              else updateItemMinutes(section, event.target.value)
            }} />
        </label>
        {minutesInvalid && <p className="dt-field__error" id={`${inputId}-error`} role="alert">{fieldIssue.message}</p>}
      </> : value.trim()
        ? <p className="meeting-minutes">{value}</p>
        : <p className="dt-muted">Noch kein Eintrag.</p>}
      {renderResolutions(section, open)}
      {renderEditorActions(section, open)}
    </section>
  }

  if (loading) {
    return <><header className="dt-topbar"><div><p className="dt-kicker">Sitzungen</p><h1>Sitzung wird geladen<span className="dt-dot">.</span></h1></div></header>
      <div className="dt-content"><p role="status">Sitzung wird geladen.</p></div></>
  }
  if (error && !meeting) {
    return <><header className="dt-topbar"><div><p className="dt-kicker">Sitzungen</p><h1>Sitzung nicht verfügbar<span className="dt-dot">.</span></h1></div>
      <button className="dt-btn dt-btn--secondary" type="button" onClick={onBack}>Zur Sitzungsliste</button></header>
      <div className="dt-content"><p className="dt-error" role="alert">{error}</p></div></>
  }
  if (!meeting || !draft) return null
  const hasContent = Boolean(draft.minutes.trim()) || agendaItems.length > 0 ||
    draft.resolutions.length > 0 || removedResolutions.length > 0

  return <>
    <header className="dt-topbar meeting-detail__topbar">
      <div className="meeting-detail__heading">
        <button className="meeting-back" type="button" onClick={leaveDetail}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="m15 18-6-6 6-6" /></svg>Zur Sitzungsliste
        </button>
        <p className="dt-kicker">Sitzungen &amp; Protokolle</p>
        <h1>{meeting.title}<span className="dt-dot">.</span></h1>
        <div className="meeting-detail__meta">
          <span>{formatDateTime(meeting.startsAt, timeZone)}</span>
          <span>{visibilityLabel(meeting.visibility)}</span>
          <span className={`dt-badge ${meeting.status === 'Published' ? 'dt-badge--green' : meeting.status === 'Archived' ? 'dt-badge--neutral' : 'dt-badge--orange'}`}>{statusLabel(meeting.status)}</span>
        </div>
      </div>
      <div className="meeting-detail__actions">
        <a className="dt-btn dt-btn--secondary" href={`/api/meetings/${encodeURIComponent(meeting.meetingId)}/pdf`}
          download title="Enthält den gespeicherten Stand des Protokolls">PDF herunterladen</a>
        {canWrite && <button className="dt-btn dt-btn--primary" type="button" disabled={busy || !isDirty} onClick={() => void saveMinutes()}>
          {busy ? 'Speichern läuft' : 'Protokoll speichern'}
        </button>}
      </div>
    </header>
    <div className="dt-content meeting-detail">
      {notice && <p className="dt-success" role="status">{notice}</p>}
      {error && <p className="dt-error" role="alert">{error}</p>}
      <div className="meeting-layout">
        <aside className="meeting-sidebar" aria-label="Sitzungsnavigation und Verwaltung">
          <h3>Tagesordnung</h3>
          <nav className="meeting-toc" aria-label="Tagesordnung im Protokoll">
            <button type="button" aria-current={activeSection === GENERAL ? 'location' : undefined} onClick={() => jumpToSection(GENERAL)}>
              <small>Allgemein</small>
            </button>
            {agendaItems.map((item, index) => <button key={item.agendaItemId} type="button"
              aria-current={activeSection === item.agendaItemId ? 'location' : undefined}
              onClick={() => jumpToSection(item.agendaItemId)}>
              <small>TOP {index + 1}</small><span>{item.title}</span>
            </button>)}
          </nav>
          <div className="meeting-jump">
            <label htmlFor="meeting-toc-jump">Tagesordnung</label>
            <select id="meeting-toc-jump" className="dt-select" value={activeSection} onChange={(event) => jumpToSection(event.target.value)}>
              <option value={GENERAL}>Allgemein</option>
              {agendaItems.map((item, index) => <option key={item.agendaItemId} value={item.agendaItemId}>TOP {index + 1} · {item.title}</option>)}
            </select>
          </div>
          <details className="meeting-side-panel" open>
            <summary>Sitzungsdetails</summary>
            <dl className="meeting-details">
              <dt>Termin</dt><dd>{formatDateTime(meeting.startsAt, timeZone)} bis {formatDateTime(meeting.endsAt, timeZone)}</dd>
              {meeting.locationName && <><dt>Ort</dt><dd>{meeting.locationName}</dd></>}
              <dt>Sichtbarkeit</dt><dd>{visibilityLabel(meeting.visibility)}</dd>
              {meeting.publishedAt && <><dt>Veröffentlicht</dt><dd>{formatDateTime(meeting.publishedAt, timeZone)}</dd></>}
              {meeting.videoMeetingUrl && <><dt>Videomeeting</dt><dd><a href={meeting.videoMeetingUrl} target="_blank" rel="noopener noreferrer">Videomeeting öffnen</a></dd></>}
            </dl>
          </details>
          {canWrite && <details className="meeting-side-panel">
            <summary>Status und Videomeeting</summary>
            <label className="dt-field">Status
              <select className="dt-select" value={statusDraft} disabled={busy} onChange={(event) => setStatusDraft(event.target.value)}>
                <option value="Draft">Entwurf</option><option value="Published">Veröffentlicht</option><option value="Archived">Archiviert</option>
              </select>
            </label>
            <label className="dt-field">Videomeeting-Link
              <input className="dt-input" type="url" maxLength={1000} placeholder="https://meet.example.org/raum" disabled={busy}
                value={videoDraft} onChange={(event) => setVideoDraft(event.target.value)} />
            </label>
            <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void saveMeetingMetadata()}>Sitzung speichern</button>
          </details>}
          {canWrite && <details className="meeting-side-panel" open>
            <summary>Tagesordnung verwalten</summary>
            {manageError && <p className="dt-error meeting-side-feedback" role="alert">{manageError}</p>}
            {manageNotice && <p className="dt-success meeting-side-feedback" role="status">{manageNotice}</p>}
            <ul className="meeting-agenda meeting-agenda--manage" aria-label="Tagesordnungspunkte">
              {agendaItems.map((item, index) => <li key={item.agendaItemId}>
                <span className="meeting-agenda__text">{item.title}</span>
                <button className="dt-iconbtn" type="button" aria-label={`${item.title} nach oben`} disabled={busy || index === 0}
                  onClick={() => void moveAgendaPoint(index, -1)}>↑</button>
                <button className="dt-iconbtn" type="button" aria-label={`${item.title} nach unten`} disabled={busy || index === agendaItems.length - 1}
                  onClick={() => void moveAgendaPoint(index, 1)}>↓</button>
                <button className="dt-btn dt-btn--secondary" type="button" aria-label={`${item.title} entfernen`} disabled={busy}
                  onClick={() => void removeAgendaPoint(item)}>Entfernen</button>
              </li>)}
            </ul>
            <form className="meeting-agenda-add" onSubmit={(event) => void addAgendaPoint(event)}>
              <label className="dt-field">Tagesordnungspunkt
                <input className="dt-input" maxLength={500} value={agendaTitle} onChange={(event) => setAgendaTitle(event.target.value)} />
              </label>
              <button className="dt-btn dt-btn--secondary" type="submit" disabled={busy || !agendaTitle.trim()}>Tagesordnungspunkt hinzufügen</button>
            </form>
          </details>}
          <details className="meeting-side-panel">
            <summary>Anlagen ({meeting.attachments.length})</summary>
            {meeting.attachments.length === 0 ? <p className="dt-muted">Noch keine Anlagen vorhanden.</p> : <ul className="meeting-attachment-list">
              {meeting.attachments.map((item) => <li key={item.meetingAttachmentId}>
                <a href={`/api/meetings/${encodeURIComponent(meeting.meetingId)}/attachments/${encodeURIComponent(item.meetingAttachmentId)}`} download={item.fileName}>{item.fileName}</a>
                <span className="dt-muted">{Math.max(1, Math.round(item.sizeBytes / 1024))} KiB</span>
                {canWrite && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy}
                  onClick={() => void deleteAttachment(item)}>Anlage entfernen</button>}
              </li>)}
            </ul>}
            {canWrite && <form className="meeting-attachment-add" onSubmit={(event) => void uploadAttachment(event)}>
              <label className="dt-field">Anlage auswählen
                <input className="dt-input" type="file" disabled={busy} onChange={(event) => setAttachmentFile(event.target.files?.[0] ?? null)} />
              </label>
              <button className="dt-btn dt-btn--secondary" type="submit" disabled={busy || !attachmentFile}>Anlage hochladen</button>
            </form>}
          </details>
        </aside>
        <article className="meeting-document" aria-label="Sitzungsprotokoll">
          <div className="meeting-document__head">
            <h2>Protokoll</h2>
            <span className="dt-muted">{canWrite ? (isDirty ? 'Ungespeicherte Änderungen' : 'Schreibrecht') : 'Nur lesen'}</span>
          </div>
          {canWrite && meeting.status === 'Published' && <p className="meeting-publish-hint">
            Veröffentlichte Sitzung: Änderungen sind nach dem Speichern für die freigegebene Zielgruppe sichtbar.
          </p>}
          {!hasContent && <p className="dt-muted">Noch kein Protokoll vorhanden.</p>}
          {renderSection(GENERAL, 'Allgemein', 'Allgemein')}
          {agendaItems.map((item, index) => renderSection(item.agendaItemId, `TOP ${index + 1}`, item.title))}
        </article>
      </div>
    </div>
  </>
}
