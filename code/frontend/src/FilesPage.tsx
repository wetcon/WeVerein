import { useEffect, useRef, useState } from 'react'
import type { DragEvent, MouseEvent } from 'react'
import AppSidebar from './AppSidebar'
import type { AdministrationSection } from './AdministrationNavigation'
import type { CommunicationSection } from './CommunicationNavigation'
import NavigationIcon from './NavigationIcon'
import { AccessDialog, DeleteDialog, DownloadDialog, ExpiryDialog, MoveDialog, NameDialog, UploadDialog } from './FileDialogs'
import { countLabel, fileIcon, fileJson, formatDay, formatFileSize, groupLabel, isViewable, selectionLabel } from './fileManagement'
import type { FileItem, FileListing, FileSelection, FolderItem } from './fileManagement'
import { portalDateTime } from './memberPortalFormat'

type Props = {
  email: string
  organizationName: string
  organizationLogoUrl: string | null
  organizationLogoError: string
  canRead: boolean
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
  onNavigateAdministration: (section?: AdministrationSection) => void
}
type SortKey = 'name' | 'modified' | 'size' | 'expiry'
type OpenDialog =
  | { type: 'folder' }
  | { type: 'upload'; files: File[] }
  | { type: 'rename' | 'access'; target: FolderItem | FileItem }
  | { type: 'expiry'; files: FileItem[] }
  | { type: 'move' | 'delete' | 'download'; selection: FileSelection }

/** Liest den geöffneten Ordner aus der Adresse. */
function folderFromAddress() {
  return new URLSearchParams(window.location.search).get('ordner')
}

/** Liefert die Kennung eines Eintrags für Auswahl und Listenschlüssel. */
function itemId(item: FolderItem | FileItem) {
  return 'fileEntryId' in item ? item.fileEntryId : item.fileFolderId
}

/** Bildet aus einem Eintrag die Auswahl für eine Sammelaktion. */
function single(item: FolderItem | FileItem): FileSelection {
  return 'fileEntryId' in item ? { folders: [], files: [item] } : { folders: [item], files: [] }
}

/** Sortiert Ordner oder Dateien nach der gewählten Spalte; fehlende Ablaufdaten stehen immer am Ende. */
function sortItems<T extends FolderItem | FileItem>(items: T[], key: SortKey, descending: boolean) {
  const direction = descending ? -1 : 1
  return [...items].sort((left, right) => {
    const byName = left.name.localeCompare(right.name, 'de', { numeric: true, sensitivity: 'base' })
    if (key === 'name') return byName * direction
    if (key === 'modified') return (Date.parse(left.modifiedAt) - Date.parse(right.modifiedAt)) * direction || byName
    if (key === 'size') {
      const size = (item: FolderItem | FileItem) => 'fileEntryId' in item ? item.sizeBytes : item.itemCount
      return (size(left) - size(right)) * direction || byName
    }
    const expiry = (item: FolderItem | FileItem) => 'fileEntryId' in item ? item.expiresOn : null
    const [first, second] = [expiry(left), expiry(right)]
    if (!first || !second) return first ? -1 : second ? 1 : byName
    return first.localeCompare(second) * direction || byName
  })
}

/** Zeigt die Dateiverwaltung als Ordneransicht mit Upload, Freigaben, Ablaufdatum und Sammelaktionen. */
export default function FilesPage({
  email, organizationName, organizationLogoUrl, organizationLogoError, canRead, canWrite, permissions, busy, onLogout,
  onNavigateMembers, onNavigateContacts, onNavigateCommunication, onNavigateEvents, onNavigateMeetings,
  onNavigateContributions, onNavigateContributionRuns, onNavigateGroups, onNavigateAdministration,
}: Props) {
  const [folderId, setFolderId] = useState(folderFromAddress)
  const [listing, setListing] = useState<FileListing | null>(null)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [expiredOnly, setExpiredOnly] = useState(false)
  const [sort, setSort] = useState<{ key: SortKey; descending: boolean }>({ key: 'name', descending: false })
  const [selectedIds, setSelectedIds] = useState<string[]>([])
  const [dialog, setDialog] = useState<OpenDialog | null>(null)
  const [menuItem, setMenuItem] = useState<FolderItem | FileItem | null>(null)
  const [dragging, setDragging] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [refresh, setRefresh] = useState(0)
  const menu = useRef<HTMLDivElement>(null)
  const allLevels = expiredOnly || search !== ''

  useEffect(() => {
    /** Übernimmt Zurück und Vorwärts des Browsers in die Ordneransicht. */
    const sync = () => { setFolderId(folderFromAddress()); resetView() }
    window.addEventListener('popstate', sync)
    return () => window.removeEventListener('popstate', sync)
  }, [])

  useEffect(() => {
    if (!canRead) return
    const controller = new AbortController()
    const query = new URLSearchParams()
    if (folderId) query.set('folderId', folderId)
    if (search) query.set('search', search)
    if (expiredOnly) query.set('expired', 'true')
    fileJson<FileListing>(`?${query}`, { signal: controller.signal }).then((result) => {
      setListing(result)
      setError('')
    }).catch((cause: Error) => {
      if (controller.signal.aborted) return
      setListing(null)
      setError(cause.message)
    })
    return () => controller.abort()
  }, [canRead, folderId, search, expiredOnly, refresh])

  /** Verwirft Suche, Filter, Auswahl und Meldungen beim Wechsel des Ordners. */
  function resetView() {
    setListing(null); setSearchInput(''); setSearch(''); setExpiredOnly(false); setSelectedIds([]); setNotice(''); setError(''); setDialog(null)
    setRefresh((value) => value + 1)
  }

  /** Öffnet einen Ordner als neuen Verlaufseintrag, damit Zurück und Neuladen funktionieren. */
  function openFolder(id: string | null) {
    if (id !== folderId) {
      const url = new URL(window.location.href)
      if (id) url.searchParams.set('ordner', id)
      else url.searchParams.delete('ordner')
      window.history.pushState(null, '', url)
      setFolderId(id)
    }
    resetView()
  }

  /** Schließt den Dialog nach einer Änderung und lädt die Ansicht neu. */
  function finish(message: string) {
    setDialog(null); setSelectedIds([]); setNotice(message); setRefresh((value) => value + 1)
  }

  /** Öffnet das Aktionsmenü neben dem auslösenden Eintrag und innerhalb des Fensters. */
  function openMenu(event: MouseEvent<HTMLButtonElement>, item: FolderItem | FileItem) {
    const button = event.currentTarget.getBoundingClientRect()
    setMenuItem(item)
    window.requestAnimationFrame(() => {
      const element = menu.current
      if (!element) return
      element.showPopover()
      element.style.left = `${Math.max(8, button.right - element.offsetWidth)}px`
      element.style.top = `${button.bottom + element.offsetHeight > window.innerHeight ? Math.max(8, button.top - element.offsetHeight) : button.bottom}px`
      element.querySelector<HTMLElement>('a, button')?.focus()
    })
  }

  /** Startet eine Menüaktion und schließt das Menü. */
  function choose(next: OpenDialog) {
    menu.current?.hidePopover()
    setNotice(''); setDialog(next)
  }

  /** Übernimmt gezogene Dateien in den Uploaddialog und weist Ordner verständlich ab. */
  function drop(event: DragEvent) {
    event.preventDefault()
    setDragging(false)
    if (!canWrite || !listing || dialog) return
    const items = Array.from(event.dataTransfer.items).filter((item) => item.kind === 'file')
    const files = items.filter((item) => !item.webkitGetAsEntry()?.isDirectory).map((item) => item.getAsFile()).filter((file) => file !== null)
    setNotice(''); setError(files.length < items.length ? 'Ordner können nicht hochgeladen werden. Legen Sie den Ordner hier an und laden Sie seine Dateien hoch.' : '')
    if (files.length) setDialog({ type: 'upload', files })
  }

  /** Zeigt eine sortierbare Spaltenüberschrift mit zugänglicher Sortierangabe. */
  function heading(key: SortKey, label: string) {
    const active = sort.key === key
    return <th scope="col" aria-sort={active ? sort.descending ? 'descending' : 'ascending' : undefined}>
      <button className="member-sort" type="button" onClick={() => setSort({ key, descending: active && !sort.descending })}>
        {label}{active && <NavigationIcon name={sort.descending ? 'desc' : 'asc'} />}
      </button>
    </th>
  }

  if (!canRead) {
    return <div className="dt-app"><main className="dt-main"><header className="dt-topbar"><h1>Kein Zugriff<span className="dt-dot">.</span></h1></header><div className="dt-content"><section className="dt-card"><p role="alert">Keine Leseberechtigung für Dateien.</p></section></div></main></div>
  }

  const folders = sortItems(listing?.folders ?? [], sort.key, sort.descending)
  const files = sortItems(listing?.files ?? [], sort.key, sort.descending)
  const items = [...folders, ...files]
  const selection: FileSelection = {
    folders: folders.filter((folder) => selectedIds.includes(folder.fileFolderId)),
    files: files.filter((file) => selectedIds.includes(file.fileEntryId)),
  }
  const selectedCount = selection.folders.length + selection.files.length
  const path = listing?.path ?? []
  const timeZone = listing?.timeZone ?? 'UTC'
  const menuFile = menuItem && 'fileEntryId' in menuItem ? menuItem : null

  return <div className="dt-app">
    <AppSidebar
      email={email}
      organizationName={organizationName}
      organizationLogoUrl={organizationLogoUrl}
      organizationLogoError={organizationLogoError}
      permissions={permissions}
      busy={busy}
      onLogout={onLogout}
      filesActive="files"
      onNavigateMembers={onNavigateMembers}
      onNavigateContacts={onNavigateContacts}
      onNavigateCommunication={onNavigateCommunication}
      onNavigateEvents={onNavigateEvents}
      onNavigateMeetings={onNavigateMeetings}
      onNavigateFiles={() => openFolder(null)}
      onNavigateGroups={onNavigateGroups}
      onNavigateAdministration={(section) => onNavigateAdministration(section)}
      onNavigateContributions={onNavigateContributions}
      onNavigateContributionRuns={onNavigateContributionRuns}
    />
    <main className="dt-main">
      <header className="dt-topbar">
        <div><p className="dt-kicker">Dateiverwaltung</p><h1>Dateien<span className="dt-dot">.</span></h1></div>
        {canWrite && listing && <button className="dt-btn dt-btn--primary" type="button" onClick={() => { setNotice(''); setDialog({ type: 'upload', files: [] }) }}><NavigationIcon name="upload" />Dateien hochladen</button>}
      </header>
      <div className={`dt-content files-drop${dragging ? ' is-dragging' : ''}`} onDrop={drop}
        onDragOver={(event) => { if (event.dataTransfer.types.includes('Files')) { event.preventDefault(); setDragging(canWrite && !dialog) } }}
        onDragLeave={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setDragging(false) }}>
        {notice && <p className="dt-success" role="status">{notice}</p>}
        {error && <p className="dt-error" role="alert">{error}</p>}
        <div className="files-toolbar">
          <form className="member-search files-search" role="search" onSubmit={(event) => { event.preventDefault(); setSelectedIds([]); setSearch(searchInput.trim()) }}>
            <label className="dt-field"><span className="dt-field__label">Dateien und Ordner durchsuchen</span>
              <input className="dt-input" type="search" value={searchInput} onChange={(event) => { setSearchInput(event.target.value); if (!event.target.value) setSearch('') }} />
            </label>
            <button className="dt-btn dt-btn--secondary" type="submit"><NavigationIcon name="search" />Suchen</button>
          </form>
          <label className="dt-check"><input type="checkbox" checked={expiredOnly} onChange={(event) => { setSelectedIds([]); setExpiredOnly(event.target.checked) }} />Nur abgelaufene Dateien</label>
          {canWrite && listing && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => { setNotice(''); setDialog({ type: 'folder' }) }}><NavigationIcon name="add" />Ordner anlegen</button>}
        </div>
        <nav className="files-path" aria-label="Ordnerpfad"><ol>
          {[{ fileFolderId: null, name: 'Dateien' }, ...path].map((folder, index) => <li key={folder.fileFolderId ?? 'root'}>
            {index === path.length && !allLevels && !error ? <span aria-current="page">{folder.name}</span>
              : <button className="member-link" type="button" onClick={() => openFolder(folder.fileFolderId)}>{folder.name}</button>}
          </li>)}
        </ol></nav>
        {selectedCount > 0 && <div className="member-selection-bar" role="status">
          <span>{countLabel(selectedCount, 'Eintrag', 'Einträge')} ausgewählt</span>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setSelectedIds([])}>Auswahl aufheben</button>
          <button className="dt-btn dt-btn--secondary" type="button" onClick={() => choose({ type: 'download', selection })}>Auswahl herunterladen</button>
          {canWrite && <>
            <button className="dt-btn dt-btn--secondary" type="button" onClick={() => choose({ type: 'move', selection })}>Verschieben</button>
            {selection.folders.length === 0 && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => choose({ type: 'expiry', files: selection.files })}>Ablaufdatum setzen</button>}
            <button className="dt-btn dt-btn--secondary" type="button" onClick={() => choose({ type: 'delete', selection })}>Löschen</button>
          </>}
        </div>}
        <section className="dt-tablecard" aria-label={allLevels ? 'Treffer in allen Ordnern' : 'Ordnerinhalt'}>
          {!listing ? !error && <p role="status">Dateien werden geladen.</p> : <>
            <div className="dt-tablecard__head"><span>{allLevels && 'Treffer in allen Ordnern: '}{countLabel(folders.length, 'Ordner', 'Ordner')}, {countLabel(files.length, 'Datei', 'Dateien')}</span></div>
            {items.length === 0 ? allLevels ? <p className="dt-muted">Keine Dateien oder Ordner gefunden.</p> : <div className="files-empty">
              <NavigationIcon name="files" /><p>Dieser Ordner ist leer.</p>
              {canWrite && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => choose({ type: 'upload', files: [] })}>Dateien hochladen</button>}
            </div> : <table className="dt-table files-table">
              <thead><tr>
                <th><input type="checkbox" aria-label="Alle Einträge auswählen" checked={selectedCount === items.length}
                  onChange={(event) => setSelectedIds(event.target.checked ? items.map(itemId) : [])} /></th>
                {heading('name', 'Name')}{heading('modified', 'Geändert')}{heading('size', 'Größe')}<th scope="col">Zugriff</th>{heading('expiry', 'Ablaufdatum')}
                <th scope="col"><span className="visually-hidden">Aktionen</span></th>
              </tr></thead>
              <tbody>{items.map((item) => {
                const file = 'fileEntryId' in item ? item : null
                const id = itemId(item)
                const view = file && isViewable(file.mimeType)
                return <tr key={id}>
                  <td><input type="checkbox" aria-label={`${item.name} auswählen`} checked={selectedIds.includes(id)}
                    onChange={(event) => setSelectedIds((current) => event.target.checked ? [...current, id] : current.filter((other) => other !== id))} /></td>
                  <td className="files-name"><NavigationIcon name={file ? fileIcon(file.mimeType) : 'files'} /><span>
                    {file ? <a className="member-link" href={`/api/files/${id}/download${view ? '?view=true' : ''}`} {...(view ? { target: '_blank', rel: 'noreferrer' } : { download: file.name })}>{file.name}</a>
                      : <button className="member-link" type="button" onClick={() => openFolder(id)}>{item.name}</button>}
                    {allLevels && <span className="dt-muted">{item.location}</span>}
                  </span></td>
                  <td>{portalDateTime(item.modifiedAt, timeZone)}</td>
                  <td className="dt-cell-mono">{file ? formatFileSize(file.sizeBytes) : countLabel((item as FolderItem).itemCount, 'Eintrag', 'Einträge')}</td>
                  <td className="files-access"><span className="files-badges">
                    {canWrite && <button className="dt-btn dt-btn--secondary files-access__edit" type="button" aria-label={`Zugriff für ${item.name} verwalten`}
                      onClick={() => choose({ type: 'access', target: item })}><NavigationIcon name="groups" />Zugriff</button>}
                    {item.groups.map((group) => <span className="dt-badge dt-badge--neutral" key={group.groupId}>{groupLabel(group)}</span>)}
                    {file?.publicUrl && <span className="dt-badge dt-badge--orange">Öffentlich</span>}
                    {item.groups.length === 0 && !file?.publicUrl && <span className="dt-muted">Nur Verwaltung</span>}
                  </span></td>
                  <td>{file?.expiresOn && <span className="files-badges">{formatDay(file.expiresOn)}{file.isExpired && <span className="dt-badge dt-badge--orange">Abgelaufen</span>}</span>}</td>
                  <td><button className="dt-iconbtn" type="button" aria-label={`Aktionen für ${item.name}`} aria-haspopup="true" onClick={(event) => openMenu(event, item)}><NavigationIcon name="more" /></button></td>
                </tr>
              })}</tbody>
            </table>}
          </>}
        </section>
        {dragging && <p className="files-drop__hint" aria-hidden="true">Dateien in „{path.at(-1)?.name ?? 'Dateien'}“ ablegen</p>}
      </div>
    </main>
    <div className="files-menu" popover="auto" ref={menu} role="group" aria-label={menuItem ? `Aktionen für ${menuItem.name}` : undefined}>
      {menuItem && <>
        {menuFile ? <a href={`/api/files/${menuFile.fileEntryId}/download`} download={menuFile.name} onClick={() => menu.current?.hidePopover()}><NavigationIcon name="import" />Herunterladen</a>
          : <button type="button" onClick={() => choose({ type: 'download', selection: single(menuItem) })}><NavigationIcon name="import" />Herunterladen</button>}
        {canWrite && <>
          <button type="button" onClick={() => choose({ type: 'access', target: menuItem })}><NavigationIcon name="groups" />Zugriff verwalten</button>
          <button type="button" onClick={() => choose({ type: 'rename', target: menuItem })}><NavigationIcon name="customFields" />Umbenennen</button>
          <button type="button" onClick={() => choose({ type: 'move', selection: single(menuItem) })}><NavigationIcon name="exits" />Verschieben</button>
          {menuFile && <button type="button" onClick={() => choose({ type: 'expiry', files: [menuFile] })}><NavigationIcon name="calendar" />Ablaufdatum</button>}
          <button type="button" onClick={() => choose({ type: 'delete', selection: single(menuItem) })}><NavigationIcon name="recycle" />Löschen</button>
        </>}
      </>}
    </div>
    {dialog?.type === 'folder' && <NameDialog target={null} parentFolderId={folderId} onClose={() => setDialog(null)} onDone={finish} />}
    {dialog?.type === 'rename' && <NameDialog target={dialog.target} parentFolderId={null} onClose={() => setDialog(null)} onDone={finish} />}
    {dialog?.type === 'upload' && listing && <UploadDialog initialFiles={dialog.files} folderId={folderId} groups={listing.groups} timeZone={timeZone}
      location={['Dateien', ...path.map((folder) => folder.name)].join(' / ')}
      onClose={(uploaded) => uploaded ? finish(`${countLabel(uploaded, 'Datei wurde', 'Dateien wurden')} hochgeladen.`) : setDialog(null)} />}
    {dialog?.type === 'access' && <AccessDialog target={dialog.target} onClose={() => setDialog(null)} onDone={finish} onChanged={() => setRefresh((value) => value + 1)} />}
    {dialog?.type === 'expiry' && <ExpiryDialog files={dialog.files} timeZone={timeZone} onClose={() => setDialog(null)} onDone={finish} />}
    {dialog?.type === 'move' && <MoveDialog key={selectionLabel(dialog.selection)} selection={dialog.selection} onClose={() => setDialog(null)} onDone={finish} />}
    {dialog?.type === 'delete' && <DeleteDialog selection={dialog.selection} onClose={() => setDialog(null)} onDone={finish} />}
    {dialog?.type === 'download' && <DownloadDialog selection={dialog.selection} onClose={() => setDialog(null)} onDone={finish} />}
  </div>
}
