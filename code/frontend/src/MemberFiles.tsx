import { useEffect, useState } from 'react'
import NavigationIcon from './NavigationIcon'
import { MemberRow } from './MemberPortalUi'
import { fileIcon, formatDay, formatFileSize, isViewable } from './fileManagement'
import type { FolderReference } from './fileManagement'
import { exchangeRequest, portalDatePart } from './memberPortalFormat'

type MemberFile = { fileEntryId: string; name: string; mimeType: string; sizeBytes: number; modifiedAt: string; expiresOn: string | null }
type MemberFileList = { folders: FolderReference[]; files: MemberFile[] }
type MemberFilesProps = { timeZone?: string; folderId: string; onOpen: (folder: FolderReference) => void }

/** Zeigt freigegebene Vereinsdateien schreibgeschützt nach Ordnern und durchsucht alle zugänglichen Ebenen. */
export default function MemberFiles({ timeZone, folderId, onOpen }: MemberFilesProps) {
  const [list, setList] = useState<MemberFileList | null>(null)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [error, setError] = useState('')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    const query = new URLSearchParams(search ? { search } : folderId ? { folderId } : {})
    exchangeRequest<MemberFileList>(`files?${query}`, 'Die Dateien konnten nicht geladen werden.', { signal: controller.signal })
      .then((result) => { setList(result); setError('') })
      .catch((cause: Error) => {
        if (controller.signal.aborted) return
        setList(null)
        setError(cause.cause === 404 ? 'Dieser Ordner ist nicht mehr verfügbar.' : 'Die Dateien konnten nicht geladen werden.')
      })
    return () => controller.abort()
  }, [folderId, search, attempt])

  /** Prüft die Verfügbarkeit, bevor die Datei geöffnet oder heruntergeladen wird. */
  async function openFile(file: MemberFile, view: boolean) {
    setError('')
    // Das Fenster muss direkt beim Antippen entstehen, sonst blockieren mobile Browser es nach der Prüfung.
    const target = view ? window.open('', '_blank') : null
    const url = `/api/member-access/files/${file.fileEntryId}/download${view ? '?view=true' : ''}`
    try {
      const response = await fetch(url, { method: 'HEAD', cache: 'no-store' })
      if (!response.ok) throw new Error(response.status === 404 ? `„${file.name}“ ist nicht mehr verfügbar.` : `„${file.name}“ konnte nicht geladen werden.`)
    } catch (cause) {
      target?.close()
      setError(cause instanceof TypeError ? `„${file.name}“ konnte nicht geladen werden. Prüfen Sie Ihre Internetverbindung.` : (cause as Error).message)
      return
    }
    if (target) { target.opener = null; target.location.href = url; return }
    if (view) { window.location.assign(url); return }
    const link = document.createElement('a')
    link.href = url
    link.download = file.name
    link.click()
  }

  const empty = list && list.folders.length + list.files.length === 0
  return <section className="member-files member-group" aria-label="Dateien des Vereins">
    <form className="member-search" role="search" onSubmit={(event) => { event.preventDefault(); setSearch(searchInput.trim()) }}>
      <label className="dt-field"><span className="dt-field__label">Dateien durchsuchen</span>
        <input className="dt-input" type="search" value={searchInput} onChange={(event) => { setSearchInput(event.target.value); if (!event.target.value) setSearch('') }} />
      </label>
      <button className="dt-btn dt-btn--secondary" type="submit" aria-label="Suchen"><NavigationIcon name="search" /></button>
    </form>
    <h2>{search ? 'Suchergebnisse' : 'Dateien des Vereins'}</h2>
    {error && <div className="member-app__feedback"><p role="alert">{error}</p>
      {!list && <button className="dt-btn dt-btn--secondary" type="button" onClick={() => setAttempt(attempt + 1)}><NavigationIcon name="refresh" />Erneut laden</button>}</div>}
    {!list ? !error && <p role="status">Dateien werden geladen.</p>
      : empty ? <p className="member-app__feedback">{search ? 'Keine Dateien oder Ordner gefunden.' : folderId ? 'In diesem Ordner sind derzeit keine Dateien verfügbar.' : 'Für Sie sind derzeit keine Dateien freigegeben.'}</p>
        : <ul className="member-group__card" aria-label="Ordner und Dateien">
          {list.folders.map((folder) => <MemberRow key={folder.fileFolderId} icon="files" title={folder.name} onClick={() => onOpen(folder)} />)}
          {list.files.map((file) => <li className="member-file" key={file.fileEntryId}>
            <button className="member-row" type="button" onClick={() => void openFile(file, isViewable(file.mimeType))}>
              <NavigationIcon name={fileIcon(file.mimeType)} />
              <span className="member-row__text"><strong>{file.name}</strong>
                <span>{formatFileSize(file.sizeBytes)} · Geändert {portalDatePart(file.modifiedAt, { dateStyle: 'medium' }, timeZone)}</span>
                {file.expiresOn && <span>Verfügbar bis {formatDay(file.expiresOn)}</span>}</span>
            </button>
            <button className="dt-iconbtn" type="button" aria-label={`${file.name} herunterladen`} onClick={() => void openFile(file, false)}><NavigationIcon name="import" /></button>
          </li>)}
        </ul>}
  </section>
}
