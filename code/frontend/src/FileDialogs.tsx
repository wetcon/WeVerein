import { useEffect, useId, useLayoutEffect, useRef, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import NavigationIcon from './NavigationIcon'
import {
  FileApiError, countLabel, currentDay, fileChange, fileJson, fileRequest, folderOrder, folderSubtree, formatFileSize,
  groupLabel, selectionIds, selectionLabel,
} from './fileManagement'
import type { FileGroup, FileItem, FileSelection, FileShares, FolderItem, FolderNode } from './fileManagement'

type DialogProps = {
  kicker: string
  title: string
  small?: boolean
  busy?: boolean
  error?: string
  onClose: () => void
  onSubmit?: () => void
  actions?: ReactNode
  closeLabel?: string
  children?: ReactNode
}

/** Zeigt einen modalen Dialog mit Fokusführung, Fehlerhinweis und einheitlichem Aktionsfuß. */
export function FileDialog({ kicker, title, small, busy, error, onClose, onSubmit, actions, closeLabel = 'Abbrechen', children }: DialogProps) {
  const dialog = useRef<HTMLDialogElement>(null)
  const headingId = useId()

  useLayoutEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  /** Schließt den Dialog nur, solange kein Vorgang läuft. */
  function close() { if (!busy) onClose() }

  /** Übergibt das Absenden an den jeweiligen Dialog, ohne die Seite neu zu laden. */
  function submit(event: FormEvent) { event.preventDefault(); onSubmit?.() }

  return <dialog className={`dt-modal file-dialog${small ? ' dt-modal--sm' : ''}`} ref={dialog} aria-labelledby={headingId}
    onCancel={(event) => { event.preventDefault(); close() }}
    onClick={(event) => { if (event.target === event.currentTarget) close() }}>
    <form onSubmit={submit}>
      <div className="dt-modal__head">
        <div><p className="dt-kicker">{kicker}</p><h2 id={headingId}>{title}<span className="dt-dot">.</span></h2></div>
        <button className="dt-iconbtn" type="button" aria-label="Dialog schließen" disabled={busy} onClick={close}><NavigationIcon name="close" /></button>
      </div>
      <div className="dt-modal__body">
        {error && <p className="dt-error" role="alert">{error}</p>}
        {children}
      </div>
      <div className="dt-modal__foot">
        <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={close}>{closeLabel}</button>
        {actions}
      </div>
    </form>
  </dialog>
}

/** Führt eine Dialogaktion aus und verwaltet Wartezustand und Fehlermeldung. */
function useDialogAction() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  /** Startet die Aktion und zeigt einen Fehler im geöffneten Dialog. */
  async function run(action: () => Promise<void>) {
    setBusy(true); setError('')
    try { await action() }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Die Aktion ist fehlgeschlagen.') }
    finally { setBusy(false) }
  }
  return { busy, error, setError, run }
}

/** Lädt den Ordnerbaum für Zielauswahl und Löschbestätigung. */
function useFolderNodes(onError: (message: string) => void) {
  const [nodes, setNodes] = useState<FolderNode[] | null>(null)
  const report = useRef(onError)
  useEffect(() => {
    const controller = new AbortController()
    fileJson<FolderNode[]>('/folders', { signal: controller.signal }).then(setNodes)
      .catch((cause: Error) => { if (!controller.signal.aborted) report.current(cause.message) })
    return () => controller.abort()
  }, [])
  return nodes
}

type NameDialogProps = { target: FolderItem | FileItem | null; parentFolderId: string | null; onClose: () => void; onDone: (notice: string) => void }

/** Legt einen Ordner an oder benennt eine Datei beziehungsweise einen Ordner um. */
export function NameDialog({ target, parentFolderId, onClose, onDone }: NameDialogProps) {
  const [name, setName] = useState(target?.name ?? '')
  const { busy, error, run } = useDialogAction()
  const file = target && 'fileEntryId' in target ? target : null

  /** Speichert den Namen über den passenden Endpunkt. */
  const save = () => run(async () => {
    if (!target) await fileRequest('/folders', fileChange('POST', { name, parentFolderId }))
    else if (file) await fileRequest(`/${file.fileEntryId}`, fileChange('PATCH', { name }))
    else await fileRequest(`/folders/${(target as FolderItem).fileFolderId}`, fileChange('PATCH', { name }))
    onDone(target ? 'Der Name wurde gespeichert.' : 'Der Ordner wurde angelegt.')
  })

  return <FileDialog small kicker={file ? 'Datei' : 'Ordner'} title={target ? 'Umbenennen' : 'Ordner anlegen'} busy={busy} error={error}
    onClose={onClose} onSubmit={() => void save()}
    actions={<button className="dt-btn dt-btn--primary" type="submit" disabled={busy || !name.trim()}>{target ? 'Namen speichern' : 'Ordner speichern'}</button>}>
    <label className="dt-field"><span className="dt-field__label">{file ? 'Dateiname' : 'Ordnername'}</span>
      <input className="dt-input" required autoFocus maxLength={file ? 300 : 200} value={name} onChange={(event) => setName(event.target.value)} />
    </label>
  </FileDialog>
}

type UploadState = 'waiting' | 'running' | 'done' | 'failed' | 'conflict' | 'skipped'
type UploadItem = { id: number; file: File; state: UploadState; message?: string }
type UploadDialogProps = {
  initialFiles: File[]; folderId: string | null; location: string; groups: FileGroup[]; timeZone: string
  onClose: (uploaded: number) => void
}

const uploadLabels: Record<UploadState, string> = {
  waiting: 'Bereit', running: 'Upload läuft', done: 'Abgeschlossen', failed: 'Fehlgeschlagen', conflict: 'Bereits vorhanden', skipped: 'Übersprungen',
}
let uploadSequence = 0

/** Bereitet ausgewählte Dateien für die Statusliste vor. */
function toUploadItems(files: File[]): UploadItem[] {
  return files.map((file) => ({ id: ++uploadSequence, file, state: 'waiting' }))
}

/** Lädt mehrere Dateien nacheinander hoch und lässt Namenskonflikte je Datei entscheiden. */
export function UploadDialog({ initialFiles, folderId, location, groups, timeZone, onClose }: UploadDialogProps) {
  const [items, setItems] = useState<UploadItem[]>(() => toUploadItems(initialFiles))
  const [expiresOn, setExpiresOn] = useState('')
  const [busy, setBusy] = useState(false)
  const open = items.filter((item) => item.state === 'waiting' || item.state === 'failed')
  const uploaded = items.filter((item) => item.state === 'done').length

  /** Aktualisiert den sichtbaren Status einer Datei. */
  function update(id: number, state: UploadState, message?: string) {
    setItems((current) => current.map((item) => item.id === id ? { ...item, state, message } : item))
  }

  /** Überträgt eine Datei und unterscheidet Namenskonflikte von anderen Fehlern. */
  async function send(item: UploadItem, conflict?: 'replace' | 'keepBoth') {
    update(item.id, 'running')
    const form = new FormData()
    form.append('File', item.file)
    if (folderId) form.append('FolderId', folderId)
    if (expiresOn) form.append('ExpiresOn', expiresOn)
    if (conflict) form.append('Conflict', conflict)
    try {
      await fileRequest('', { method: 'POST', body: form })
      update(item.id, 'done')
    } catch (cause) {
      if (cause instanceof FileApiError && cause.status === 409) update(item.id, 'conflict', cause.message)
      else update(item.id, 'failed', cause instanceof FileApiError ? cause.message : 'Die Datei konnte nicht übertragen werden.')
    }
  }

  /** Startet alle wartenden und zuvor fehlgeschlagenen Uploads. */
  async function start() {
    setBusy(true)
    for (const item of open) await send(item)
    setBusy(false)
  }

  /** Wiederholt eine Datei mit der gewählten Konfliktlösung. */
  async function resolve(item: UploadItem, conflict: 'replace' | 'keepBoth') {
    setBusy(true)
    await send(item, conflict)
    setBusy(false)
  }

  return <FileDialog kicker="Upload" title="Dateien hochladen" busy={busy} onClose={() => onClose(uploaded)} onSubmit={() => void start()}
    closeLabel={uploaded ? 'Schließen' : 'Abbrechen'}
    actions={(open.length > 0 || items.length === 0) && <button className="dt-btn dt-btn--primary" type="submit" disabled={busy || open.length === 0}>
      {busy ? 'Upload läuft' : open.length ? `${countLabel(open.length, 'Datei', 'Dateien')} hochladen` : 'Hochladen'}</button>}>
    <p>Zielordner: <strong>{location}</strong></p>
    <p>{groups.length ? <>Zugriff über den Zielordner: <strong>{groups.map(groupLabel).join(', ')}</strong></>
      : 'Der Zielordner ist für keine Gruppe freigegeben. Die Dateien sind zunächst nur für die Verwaltung sichtbar.'}</p>
    <label className="dt-field"><span className="dt-field__label">Dateien auswählen</span>
      <input className="dt-input" type="file" multiple disabled={busy} onChange={(event) => {
        const chosen = Array.from(event.target.files ?? [])
        event.target.value = ''
        setItems((current) => [...current, ...toUploadItems(chosen)])
      }} />
    </label>
    <label className="dt-field"><span className="dt-field__label">Ablaufdatum (optional)</span>
      <input className="dt-input" type="date" min={currentDay(timeZone)} disabled={busy} value={expiresOn} onChange={(event) => setExpiresOn(event.target.value)} />
    </label>
    {items.length > 0 && <ul className="file-share-list" aria-label="Ausgewählte Dateien" aria-live="polite">
      {items.map((item) => <li key={item.id}>
        <span className="file-upload__name"><strong>{item.file.name}</strong> · {formatFileSize(item.file.size)}
          {item.message && <span className="dt-error">{item.message}</span>}</span>
        <span className={`dt-badge ${item.state === 'done' ? 'dt-badge--green' : item.state === 'failed' || item.state === 'conflict' ? 'dt-badge--orange' : 'dt-badge--neutral'}`}>{uploadLabels[item.state]}</span>
        {item.state === 'conflict' && <span className="files-actions">
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void resolve(item, 'replace')}>Ersetzen</button>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void resolve(item, 'keepBoth')}>Beide behalten</button>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => update(item.id, 'skipped')}>Überspringen</button>
        </span>}
        {(item.state === 'waiting' || item.state === 'failed') && <button className="dt-iconbtn" type="button" disabled={busy}
          aria-label={`${item.file.name} aus der Auswahl entfernen`} onClick={() => setItems((current) => current.filter((other) => other.id !== item.id))}><NavigationIcon name="close" /></button>}
      </li>)}
    </ul>}
  </FileDialog>
}

type SelectionDialogProps = { selection: FileSelection; onClose: () => void; onDone: (notice: string) => void }

/** Verschiebt die Auswahl und nennt vorab hinzukommende und wegfallende Gruppen. */
export function MoveDialog({ selection, onClose, onDone }: SelectionDialogProps) {
  const [target, setTarget] = useState<string | null>()
  const { busy, error, setError, run } = useDialogAction()
  const nodes = useFolderNodes(setError)
  const blocked = new Set(folderSubtree(nodes ?? [], selection.folders.map((folder) => folder.fileFolderId)).map((node) => node.fileFolderId))
  const targetGroups = nodes?.find((node) => node.fileFolderId === target)?.groups ?? []
  const added = new Map<string, string>()
  const removed = new Map<string, string>()
  if (target !== undefined) {
    for (const item of [...selection.folders, ...selection.files]) {
      const before = new Set(item.groups.map((group) => group.groupId))
      const inherited = new Set(targetGroups.map((group) => group.groupId))
      for (const group of targetGroups) if (!before.has(group.groupId)) added.set(group.groupId, groupLabel(group))
      for (const group of item.groups) if (!inherited.has(group.groupId) && !item.ownGroupIds.includes(group.groupId)) removed.set(group.groupId, groupLabel(group))
    }
  }

  /** Verschiebt alle ausgewählten Einträge gemeinsam. */
  const move = () => run(async () => {
    await fileRequest('/batch-move', fileChange('POST', { ...selectionIds(selection), targetFolderId: target }))
    onDone(`${selectionLabel(selection)} verschoben.`)
  })

  /** Zeigt einen auswählbaren Zielordner mit seiner Tiefe im Baum. */
  const option = (id: string | null, name: string, depth: number) => <label className="file-tree__item" key={id ?? 'root'} style={{ paddingInlineStart: 12 + Math.min(depth, 8) * 16 }}>
    <input type="radio" name="target" checked={target === id} onChange={() => setTarget(id)} /><NavigationIcon name="files" />{name}
  </label>

  return <FileDialog kicker="Dateien" title={`${selectionLabel(selection)} verschieben`} busy={busy} error={error} onClose={onClose} onSubmit={() => void move()}
    actions={<button className="dt-btn dt-btn--primary" type="submit" disabled={busy || target === undefined}>Hierher verschieben</button>}>
    {!nodes ? !error && <p role="status">Ordner werden geladen.</p> : <fieldset className="file-tree"><legend className="dt-field__label">Zielordner</legend>
      {option(null, 'Dateien', 0)}
      {folderOrder(nodes).filter(({ node }) => !blocked.has(node.fileFolderId)).map(({ node, depth }) => option(node.fileFolderId, node.name, depth))}
    </fieldset>}
    <div role="status">
      {added.size > 0 && <p>Zusätzlich Zugriff erhalten: <strong>{[...added.values()].join(', ')}</strong></p>}
      {removed.size > 0 && <p>Zugriff verlieren: <strong>{[...removed.values()].join(', ')}</strong></p>}
    </div>
  </FileDialog>
}

/** Löscht die Auswahl erst nach Anzeige des gesamten enthaltenen Umfangs. */
export function DeleteDialog({ selection, onClose, onDone }: SelectionDialogProps) {
  const { busy, error, setError, run } = useDialogAction()
  const nodes = useFolderNodes(setError)
  const verb = selection.folders.length + selection.files.length === 1 ? 'wird' : 'werden'
  const roots = selection.folders.map((folder) => folder.fileFolderId)
  const contained = folderSubtree(nodes ?? [], roots)
  const subfolders = contained.filter((node) => !roots.includes(node.fileFolderId)).length
  const files = contained.reduce((sum, node) => sum + node.fileCount, 0)

  /** Löscht alle ausgewählten Einträge gemeinsam. */
  const remove = () => run(async () => {
    await fileRequest('/batch-delete', fileChange('POST', { ...selectionIds(selection), confirmed: true }))
    onDone(`${selectionLabel(selection)} gelöscht.`)
  })

  return <FileDialog small kicker="Löschen" title="Endgültig löschen" busy={busy} error={error} onClose={onClose} onSubmit={() => void remove()}
    actions={<button className="dt-btn dt-btn--danger" type="submit" disabled={busy || !nodes}>Endgültig löschen</button>}>
    <p>{selectionLabel(selection)} {verb} endgültig gelöscht und kann nicht wiederhergestellt werden.</p>
    {roots.length > 0 && (nodes ? <p>In den ausgewählten Ordnern enthalten: <strong>{countLabel(subfolders, 'Unterordner', 'Unterordner')} und {countLabel(files, 'Datei', 'Dateien')}</strong>.</p>
      : !error && <p role="status">Der Inhalt wird ermittelt.</p>)}
  </FileDialog>
}

/** Setzt ein gemeinsames Ablaufdatum für die ausgewählten Dateien oder entfernt es. */
export function ExpiryDialog({ files, timeZone, onClose, onDone }: { files: FileItem[]; timeZone: string; onClose: () => void; onDone: (notice: string) => void }) {
  const shared = files.every((file) => file.expiresOn === files[0].expiresOn) ? files[0].expiresOn : null
  const [expiresOn, setExpiresOn] = useState(shared ?? '')
  const { busy, error, run } = useDialogAction()

  /** Speichert das Datum oder entfernt es bei leerem Wert. */
  const save = (value: string) => run(async () => {
    await fileRequest('/batch-expiry', fileChange('POST', { fileEntryIds: files.map((file) => file.fileEntryId), expiresOn: value || null }))
    onDone(value ? 'Das Ablaufdatum wurde gespeichert.' : 'Das Ablaufdatum wurde entfernt.')
  })

  return <FileDialog small kicker="Ablaufdatum" title={selectionLabel({ folders: [], files })} busy={busy} error={error} onClose={onClose} onSubmit={() => void save(expiresOn)}
    actions={<>
      {files.some((file) => file.expiresOn) && <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void save('')}>Datum entfernen</button>}
      <button className="dt-btn dt-btn--primary" type="submit" disabled={busy || !expiresOn}>Datum speichern</button>
    </>}>
    <p>Bis zum Ende dieses Tages können Mitglieder und öffentliche Links die Datei abrufen. Danach bleibt sie nur für die Verwaltung sichtbar.</p>
    <label className="dt-field"><span className="dt-field__label">Verfügbar bis</span>
      <input className="dt-input" type="date" required min={currentDay(timeZone)} value={expiresOn} onChange={(event) => setExpiresOn(event.target.value)} />
    </label>
  </FileDialog>
}

/** Lädt die Auswahl nach Bestätigung als ZIP-Archiv herunter. */
export function DownloadDialog({ selection, onClose, onDone }: SelectionDialogProps) {
  const { busy, error, run } = useDialogAction()

  const verb = selection.folders.length + selection.files.length === 1 ? 'wird' : 'werden'

  /** Fordert das Archiv an und übergibt es an den Browser. */
  const download = () => run(async () => {
    const response = await fileRequest('/batch-download', fileChange('POST', { ...selectionIds(selection), confirmed: true }))
    const url = URL.createObjectURL(await response.blob())
    const link = document.createElement('a')
    link.href = url
    link.download = 'dateien.zip'
    link.click()
    window.setTimeout(() => URL.revokeObjectURL(url), 60_000)
    onDone('Der Sammeldownload wurde erstellt.')
  })

  return <FileDialog small kicker="Sammeldownload" title="Sammeldownload bestätigen" busy={busy} error={error} onClose={onClose} onSubmit={() => void download()}
    actions={<button className="dt-btn dt-btn--primary" type="submit" disabled={busy}>{busy ? 'Archiv wird erstellt' : 'Download starten'}</button>}>
    <p>{selectionLabel(selection)} {verb} als ZIP-Archiv heruntergeladen.</p>
  </FileDialog>
}

type AccessDialogProps = { target: FolderItem | FileItem; onClose: () => void; onDone: (notice: string) => void; onChanged: () => void }

/** Verwaltet eigene Gruppenfreigaben, zeigt geerbte Freigaben und steuert den öffentlichen Link einer Datei. */
export function AccessDialog({ target, onClose, onDone, onChanged }: AccessDialogProps) {
  const file = 'fileEntryId' in target ? target : null
  const path = 'fileEntryId' in target ? `/${target.fileEntryId}` : `/folders/${target.fileFolderId}`
  const [shares, setShares] = useState<FileShares | null>(null)
  const [selected, setSelected] = useState<string[]>([])
  const [publicUrl, setPublicUrl] = useState(file?.publicUrl ?? null)
  const [confirming, setConfirming] = useState(false)
  const [linkNotice, setLinkNotice] = useState('')
  const { busy, error, setError, run } = useDialogAction()
  const linkField = useRef<HTMLInputElement>(null)

  useEffect(() => {
    const controller = new AbortController()
    fileJson<FileShares>(`${path}/shares`, { signal: controller.signal }).then((result) => {
      setShares(result)
      setSelected(result.own.map((group) => group.groupId))
    }).catch((cause: Error) => { if (!controller.signal.aborted) setError(cause.message) })
    return () => controller.abort()
  }, [path, setError])

  /** Speichert die gewählten Gruppen als vollständige Liste eigener Freigaben. */
  const save = () => run(async () => {
    await fileRequest(`${path}/shares`, fileChange('PUT', { groupIds: selected }))
    onDone('Der Zugriff wurde gespeichert.')
  })

  /** Erstellt den ausdrücklich bestätigten öffentlichen Link. */
  const createLink = () => run(async () => {
    const updated = await fileJson<FileItem>(`${path}/public-link`, fileChange('POST', { confirmed: true }))
    setPublicUrl(updated.publicUrl); setConfirming(false); setLinkNotice('Der öffentliche Link wurde erstellt.')
    onChanged()
  })

  /** Deaktiviert den öffentlichen Link, ohne Gruppenfreigaben zu ändern. */
  const revokeLink = () => run(async () => {
    await fileRequest(`${path}/public-link`, { method: 'DELETE' })
    setPublicUrl(null); setLinkNotice('Der öffentliche Link wurde deaktiviert.')
    onChanged()
  })

  /** Kopiert den Link oder markiert ihn, wenn der Browser den Zugriff auf die Zwischenablage verweigert. */
  async function copyLink() {
    try {
      await navigator.clipboard.writeText(linkField.current!.value)
      setLinkNotice('Der Link wurde kopiert.')
    } catch {
      linkField.current?.select()
      setLinkNotice('Der Link ist markiert und kann jetzt kopiert werden.')
    }
  }

  const groups = shares ? [...shares.available, ...shares.own.filter((group) => !group.isActive)] : []
  return <FileDialog kicker="Zugriff verwalten" title={target.name} busy={busy} error={error} onClose={onClose} onSubmit={() => void save()}
    closeLabel="Schließen"
    actions={<button className="dt-btn dt-btn--primary" type="submit" disabled={busy || !shares}>Zugriff speichern</button>}>
    {!shares ? !error && <p role="status">Freigaben werden geladen.</p> : <>
      <fieldset className="file-groups"><legend className="dt-field__label">Gruppen mit Lesezugriff</legend>
        {groups.map((group) => <label className="dt-check" key={group.groupId}>
          <input type="checkbox" checked={selected.includes(group.groupId)} onChange={(event) => setSelected((current) =>
            event.target.checked ? [...current, group.groupId] : current.filter((id) => id !== group.groupId))} />{groupLabel(group)}
        </label>)}
      </fieldset>
      {!file && <p className="dt-muted">Die Freigabe gilt für alle Dateien und Unterordner in diesem Ordner.</p>}
      {shares.inherited.length > 0 && <section aria-label="Geerbter Zugriff">
        <h3>Geerbter Zugriff</h3>
        <ul className="file-share-list">{shares.inherited.map((share) => <li key={`${share.fileFolderId}-${share.group.groupId}`}>
          <strong>{groupLabel(share.group)}</strong><span className="dt-muted">aus Ordner „{share.folderName}“</span>
        </li>)}</ul>
        <p className="dt-muted">Geerbter Zugriff kann nur am genannten Ordner entfernt werden.</p>
      </section>}
    </>}
    {file && <section aria-label="Öffentlicher Link">
      <h3>Öffentlicher Link</h3>
      <div role="status">{linkNotice && <p className="dt-success">{linkNotice}</p>}</div>
      {publicUrl ? <>
        {file.isExpired && <p>Die Datei ist abgelaufen. Der Link funktioniert erst nach einer Verlängerung wieder.</p>}
        <label className="dt-field"><span className="dt-field__label">Adresse</span>
          <input className="dt-input" ref={linkField} readOnly value={new URL(publicUrl, window.location.origin).toString()} /></label>
        <div className="files-actions">
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void copyLink()}><NavigationIcon name="link" />Link kopieren</button>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => void revokeLink()}>Link deaktivieren</button>
        </div>
      </> : confirming ? <>
        <p>Jede Person mit diesem Link kann die Datei ohne Anmeldung öffnen und weitergeben.</p>
        <div className="files-actions">
          <button className="dt-btn dt-btn--primary" type="button" disabled={busy} onClick={() => void createLink()}>Öffentlich verlinken</button>
          <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => setConfirming(false)}>Nicht verlinken</button>
        </div>
      </> : <>
        <p className="dt-muted">Kein öffentlicher Link aktiv.</p>
        <button className="dt-btn dt-btn--secondary" type="button" disabled={busy} onClick={() => { setLinkNotice(''); setConfirming(true) }}><NavigationIcon name="link" />Öffentlichen Link erstellen</button>
      </>}
    </section>}
  </FileDialog>
}
