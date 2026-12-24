export type FileGroup = { groupId: string; name: string; isMainGroup: boolean; isActive: boolean }
export type FolderReference = { fileFolderId: string; name: string }
export type FolderItem = FolderReference & {
  parentFolderId: string | null; location: string; itemCount: number; modifiedAt: string
  groups: FileGroup[]; ownGroupIds: string[]
}
export type FolderNode = FolderReference & { parentFolderId: string | null; fileCount: number; groups: FileGroup[] }
export type FileItem = {
  fileEntryId: string; name: string; folderId: string | null; location: string; mimeType: string; sizeBytes: number
  uploaderName: string; createdAt: string; modifiedAt: string; expiresOn: string | null; isExpired: boolean
  publicUrl: string | null; groups: FileGroup[]; ownGroupIds: string[]
}
export type FileListing = {
  path: FolderReference[]; groups: FileGroup[]; folders: FolderItem[]; files: FileItem[]; timeZone: string
}
export type FileShares = {
  own: FileGroup[]; inherited: { group: FileGroup; fileFolderId: string; folderName: string }[]; available: FileGroup[]
}
export type FileSelection = { folders: FolderItem[]; files: FileItem[] }

const viewableTypes = ['application/pdf', 'image/png', 'image/jpeg', 'image/gif', 'image/webp']

/** Bewahrt den HTTP-Status eines API-Fehlers für die Behandlung von Namenskonflikten. */
export class FileApiError extends Error {
  readonly status: number

  /** Verbindet die verständliche Meldung mit dem HTTP-Status. */
  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

/** Führt eine Anfrage der Dateiverwaltung aus und wandelt Fehlerantworten in verständliche Meldungen um. */
export async function fileRequest(path: string, init?: RequestInit): Promise<Response> {
  const response = await fetch(`/api/files${path}`, { ...init, cache: 'no-store' })
  if (response.ok) return response
  let message = `Die Anfrage ist fehlgeschlagen (${response.status}).`
  try {
    const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
    message = Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? message
  } catch { /* Standardmeldung verwenden */ }
  throw new FileApiError(message, response.status)
}

/** Liest eine JSON-Antwort der Dateiverwaltung. */
export async function fileJson<T>(path: string, init?: RequestInit): Promise<T> {
  return await (await fileRequest(path, init)).json() as T
}

/** Erstellt die Optionen für eine Änderung mit JSON-Inhalt. */
export function fileChange(method: string, body: object): RequestInit {
  return { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }
}

/** Übersetzt die Auswahl in die Kennungen einer Sammelaktion. */
export function selectionIds({ folders, files }: FileSelection) {
  return { fileFolderIds: folders.map((folder) => folder.fileFolderId), fileEntryIds: files.map((file) => file.fileEntryId) }
}

/** Beschreibt die Auswahl mit dem Namen eines einzelnen Eintrags oder der Anzahl. */
export function selectionLabel({ folders, files }: FileSelection) {
  const items = [...folders, ...files]
  return items.length === 1 ? `„${items[0].name}“` : `${items.length} Einträge`
}

/** Formatiert Anzahl und passende Einzahl oder Mehrzahl. */
export function countLabel(count: number, singular: string, plural: string) {
  return `${count} ${count === 1 ? singular : plural}`
}

/** Benennt eine Gruppe und kennzeichnet Hauptverein sowie deaktivierte Gruppen. */
export function groupLabel(group: FileGroup) {
  return `${group.name}${group.isMainGroup ? ' (Alle Mitglieder)' : ''}${group.isActive ? '' : ' (deaktiviert)'}`
}

/** Prüft, ob der Browser den Dateityp sicher anzeigen kann. */
export function isViewable(mimeType: string) {
  return viewableTypes.includes(mimeType.toLowerCase())
}

/** Wählt das passende Symbol für einen Dateityp. */
export function fileIcon(mimeType: string): 'image' | 'file' {
  return mimeType.startsWith('image/') ? 'image' : 'file'
}

/** Formatiert eine Dateigröße in passenden Binär-Einheiten. */
export function formatFileSize(bytes: number) {
  if (bytes < 1024) return `${bytes} B`
  const [value, unit] = bytes < 1024 * 1024 ? [bytes / 1024, 'KiB'] : [bytes / (1024 * 1024), 'MiB']
  return `${value.toFixed(1).replace('.', ',')} ${unit}`
}

/** Formatiert einen Kalendertag ohne Zeitzonenumrechnung. */
export function formatDay(value: string) {
  return value.split('-').reverse().join('.')
}

/** Liefert den aktuellen Kalendertag der Organisation als Untergrenze für Datumsfelder. */
export function currentDay(timeZone: string) {
  const options: Intl.DateTimeFormatOptions = { year: 'numeric', month: '2-digit', day: '2-digit' }
  try { return new Intl.DateTimeFormat('en-CA', { ...options, timeZone }).format(new Date()) }
  catch { return new Intl.DateTimeFormat('en-CA', options).format(new Date()) }
}

/** Liefert alle Ordner unterhalb der angegebenen Ordner einschließlich dieser selbst. */
export function folderSubtree(nodes: FolderNode[], rootIds: string[]) {
  const ids = new Set(rootIds)
  for (let size = -1; size !== ids.size;) {
    size = ids.size
    for (const node of nodes) if (node.parentFolderId && ids.has(node.parentFolderId)) ids.add(node.fileFolderId)
  }
  return nodes.filter((node) => ids.has(node.fileFolderId))
}

/** Ordnet die Ordner in Baumreihenfolge und ergänzt ihre Tiefe. */
export function folderOrder(nodes: FolderNode[], parentId: string | null = null, depth = 1): { node: FolderNode; depth: number }[] {
  return nodes.filter((node) => node.parentFolderId === parentId)
    .flatMap((node) => [{ node, depth }, ...folderOrder(nodes, node.fileFolderId, depth + 1)])
}
