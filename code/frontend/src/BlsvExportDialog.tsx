import { useEffect, useRef, useState } from 'react'

type BlsvExportIssue = {
  memberId: string
  memberNumber: number | null
  name: string
  missingFields: string[]
}

type BlsvExportPreview = {
  memberCount: number
  rowCount: number
  skippedCompanyCount: number
  groupsWithoutCode: string[]
  issues: BlsvExportIssue[]
}

type BlsvExportDialogProps = {
  onClose: () => void
  onOpenMember: (memberId: string) => void
}

const missingFieldLabels: Record<string, string> = {
  firstName: 'Vorname',
  lastName: 'Nachname',
  birthDate: 'Geburtsdatum',
  gender: 'Geschlecht',
  sportDivisionCode: 'Gruppe mit Spartenkennzeichen',
}

/** Liest die Fehlermeldung des Backends oder liefert den angegebenen Ersatztext. */
async function readProblem(response: Response, fallback: string) {
  try {
    const problem = await response.json() as { detail?: string; title?: string }
    return problem.detail ?? problem.title ?? fallback
  } catch {
    return fallback
  }
}

/** Prüft die BLSV-Bestandserhebung, zeigt fehlende Angaben und lädt die vollständige Excel-Datei herunter. */
export default function BlsvExportDialog({ onClose, onOpenMember }: BlsvExportDialogProps) {
  const [preview, setPreview] = useState<BlsvExportPreview | null>(null)
  const [error, setError] = useState('')
  const [exporting, setExporting] = useState(false)
  const dialogRef = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    dialogRef.current?.showModal()
    let active = true
    fetch('/api/members/export/blsv')
      .then(async (response) => {
        if (!response.ok) throw new Error(await readProblem(response, 'Die Prüfung konnte nicht geladen werden.'))
        return await response.json() as BlsvExportPreview
      })
      .then((result) => { if (active) setPreview(result) })
      .catch((cause: unknown) => {
        if (active) setError(cause instanceof Error ? cause.message : 'Die Prüfung konnte nicht geladen werden.')
      })
    return () => { active = false }
  }, [])

  /** Fordert die Excel-Datei an und schließt den Dialog nach erfolgreichem Download. */
  async function startExport() {
    setError('')
    setExporting(true)
    try {
      const response = await fetch('/api/members/export/blsv', { method: 'POST' })
      if (!response.ok) throw new Error(await readProblem(response, 'Die Datei konnte nicht erstellt werden.'))
      const fileName = /filename="?([^";]+)"?/.exec(response.headers.get('Content-Disposition') ?? '')?.[1]
      const url = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = url
      link.download = fileName ?? 'blsv-bestandserhebung.xlsx'
      link.click()
      URL.revokeObjectURL(url)
      onClose()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Datei konnte nicht erstellt werden.')
    } finally {
      setExporting(false)
    }
  }

  const blocked = !preview || preview.memberCount === 0 || preview.issues.length > 0

  return (
    <dialog
      ref={dialogRef}
      className="dt-modal blsv-dialog"
      aria-labelledby="blsv-dialog-title"
      onClose={onClose}
      onMouseDown={(event) => { if (event.target === event.currentTarget) onClose() }}
    >
      <header className="dt-modal__head">
        <div>
          <p className="dt-kicker">Mitgliederverwaltung</p>
          <h2 id="blsv-dialog-title">BLSV-Bestandserhebung<span className="dt-dot">.</span></h2>
        </div>
        <button className="dt-modal__close" type="button" aria-label="Dialog schließen" onClick={onClose}>Schließen</button>
      </header>
      <div className="dt-modal__body">
        <p className="dt-muted">Die Excel-Datei enthält immer alle aktuellen Personenmitglieder, unabhängig von Auswahl und Filtern. Jede Sparte eines Mitglieds steht in einer eigenen Zeile.</p>
        {!preview && !error && <p role="status">Mitgliederdaten werden geprüft.</p>}
        {preview && <>
          <dl className="member-profile-summary">
            <div><dt>Mitglieder</dt><dd>{preview.memberCount}</dd></div>
            <div><dt>Zeilen in der Datei</dt><dd>{preview.rowCount}</dd></div>
          </dl>
          {preview.skippedCompanyCount > 0 && <p className="dt-muted">Nicht enthalten sind Mitglieder vom Typ Organisation: {preview.skippedCompanyCount}.</p>}
          {preview.memberCount === 0 && <p className="dt-error" role="alert">Es sind keine aktuellen Personenmitglieder vorhanden.</p>}
          {preview.groupsWithoutCode.length > 0 && <section aria-label="Gruppen ohne Spartenkennzeichen">
            <h3>Gruppen ohne Spartenkennzeichen</h3>
            <p>{preview.groupsWithoutCode.join(', ')}</p>
            <p className="dt-muted">Diese Gruppen werden nicht gemeldet. Kennzeichen pflegen Sie unter Administration, Gruppen.</p>
          </section>}
          {preview.issues.length > 0 && <section aria-label="Mitglieder mit fehlenden Angaben">
            <h3>Fehlende Angaben</h3>
            <p className="dt-error" role="alert">Der Export ist erst möglich, wenn alle Angaben vollständig sind. Betroffene Mitglieder: {preview.issues.length}.</p>
            <ul className="blsv-issues" tabIndex={0} aria-label="Betroffene Mitglieder">
              {preview.issues.map((issue) => <li key={issue.memberId}>
                <button className="dt-btn dt-btn--secondary" type="button" onClick={() => onOpenMember(issue.memberId)}>{issue.name || `Mitglied ${issue.memberNumber ?? 'ohne Namen'}`}</button>
                <span>Es fehlt: {issue.missingFields.map((field) => missingFieldLabels[field] ?? field).join(', ')}</span>
              </li>)}
            </ul>
          </section>}
        </>}
        {error && <p className="dt-error" role="alert">{error}</p>}
        <div className="dt-modal__foot">
          <button className="dt-btn dt-btn--secondary" type="button" onClick={onClose} disabled={exporting}>Abbrechen</button>
          <button className="dt-btn dt-btn--primary" type="button" onClick={() => void startExport()} disabled={blocked || exporting}>{exporting ? 'Export läuft' : 'Excel-Datei herunterladen'}</button>
        </div>
      </div>
    </dialog>
  )
}
