import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import DfbNetDrafts from './DfbNetDrafts'
import DfbNetPaymentDetails from './DfbNetPaymentDetails'

type Match = { id: string; name: string }
type Contribution = { name: string; start: string | null; end: string | null; amount: string | null; interval: string | null; matches: Match[]; annualAmountSuggestion: number | null; intervalIssue: string | null }
type Department = { name: string; start: string | null; end: string | null; matches: Match[]; contributions: Contribution[] }
type Member = { row: number; externalNumber: string | null; firstName: string | null; lastName: string | null; birthDate: string | null; payer: string | null; payerIsSelf: boolean; payerHolderIsSelf: boolean; paysForOthers: boolean; errors: string[]; matches: Match[]; departments: Department[]; sourceValues: string[]; fieldIssues: { column: string; message: string }[]; problemCount: number; identityMemberId: string | null; identityMemberName: string | null; identityMemberInRecycleBin: boolean; oldNumberMatches: (Match & { inRecycleBin: boolean })[] }
type Preview = { columns: string[]; members: Member[]; revision: string; payerMembers: Match[]; externalPayers: Match[] }
type ContributionDecision = { departmentIndex: number; contributionIndex: number; groupChoice: string; includeFuture: boolean }
type DepartmentDecision = { departmentIndex: number; groupChoice: string; includeFuture: boolean }
type MemberDecision = { row: number; memberChoice: string; restoreMember: boolean; contributions: ContributionDecision[]; departments: DepartmentDecision[]; payer: { choice: string; externalName: string }; payment: { memberBank: boolean; payerBank: boolean; mandate: boolean } }
type ImportResponse = { importedMembers: number; errorCount: number; members: { row: number; memberId: string | null; imported: string[]; issues: string[] }[] }
type ResultMember = { member: Member; memberId: string | null; imported: string[]; issues: string[]; selected: boolean; skipped: boolean }
type ImportResult = { importedMembers: number; errorCount: number; columns: string[]; members: ResultMember[] }

const requiredColumns = ['Vorname', 'Nachname', 'Geburtsdatum', 'Straße', 'Ort', 'PLZ']

/** Liefert die CSV-Spalten einschließlich fehlender, editierbarer Adressfelder. */
function editableColumns(columns: string[]): string[] {
  return [...columns, ...requiredColumns.filter((column) => !columns.some((name) => name.toLocaleLowerCase('de-DE') === column.toLocaleLowerCase('de-DE')))]
}

/** Liest einen Quellwert unter Berücksichtigung unbestätigter Korrekturen. */
function sourceValue(member: Member, columns: string[], edits: Record<number, Record<string, string>>, column: string): string {
  const edited = edits[member.row]?.[column]
  if (edited !== undefined) return edited
  const index = columns.findIndex((name) => name.toLocaleLowerCase('de-DE') === column.toLocaleLowerCase('de-DE'))
  return index < 0 ? '' : member.sourceValues[index] ?? ''
}

/** Zeigt befüllte Quelldaten, erkannte Fehler und editierbare Pflichtfelder an. */
function displayedSourceColumns(member: Member, columns: string[], edits: Record<number, Record<string, string>>): string[] {
  return editableColumns(columns).filter((column) =>
    requiredColumns.includes(column) ||
    sourceValue(member, columns, edits, column).trim().length > 0 ||
    member.fieldIssues.some((issue) => issue.column.toLocaleLowerCase('de-DE') === column.toLocaleLowerCase('de-DE')))
}

/** Erkennt Zeilen, die noch Feld-, Zuordnungs- oder Beitragsfehler enthalten. */
function memberHasErrors(member: Member): boolean {
  return member.problemCount > 0 || member.errors.length > 0 || member.fieldIssues.length > 0 ||
    member.departments.some((department) => department.contributions.some((contribution) => contribution.intervalIssue !== null))
}

/** Erkennt Fehler aus der Vorschau und der tatsächlichen Übernahme einer Ergebniszeile. */
function resultHasErrors(item: ResultMember): boolean {
  return item.issues.length > 0 || memberHasErrors(item.member)
}

/** Meldet eine offene oder nicht ausführbare Zahlerzuordnung. */
function payerIssue(item: MemberDecision, selected: Set<number>, byRow: Map<number, MemberDecision>): string | undefined {
  if (item.memberChoice === 'skip') return undefined
  if (!item.payer.choice) return `Der Zahler konnte nicht eindeutig zugeordnet werden. Wählen Sie für Zeile ${item.row} einen Zahler aus.`
  if (item.payer.choice === 'new-external' && !item.payer.externalName.trim()) return `Geben Sie für Zeile ${item.row} den Namen des externen Zahlers ein.`
  if (item.payer.choice.startsWith('row:')) {
    const payerRow = Number(item.payer.choice.slice(4))
    const payer = byRow.get(payerRow)
    if (!payer || !selected.has(payerRow) || payer.memberChoice === 'skip') {
      return `Wählen Sie die als Zahler für Zeile ${item.row} zugeordnete Importzeile aus oder ändern Sie die Zahlerzuordnung.`
    }
    if (payer.payer.choice && !['keep', 'self'].includes(payer.payer.choice)) {
      const target = payer.payer.choice.startsWith('row:') ? ` (Zeile ${payer.payer.choice.slice(4)})` : ''
      return `Zeile ${item.row}: Der Zahler aus Zeile ${payerRow} hat selbst einen abweichenden Zahler${target}. Bitte wählen Sie einen direkten Zahler.`
    }
  }
  return undefined
}

/** Erklärt eine noch offene Entscheidung für eine ausgewählte Importzeile. */
function decisionBlocker(item: MemberDecision, payerError: string | undefined): string | undefined {
  if (!item.memberChoice) return `Wählen Sie für Zeile ${item.row} ein Mitglied aus.`
  if (item.memberChoice === 'skip') return undefined
  if (payerError) return payerError
  if (item.departments.some((entry) => !entry.groupChoice)) return `Entscheiden Sie für Zeile ${item.row} über alle Abteilungszuordnungen.`
  if (item.contributions.some((entry) => !entry.groupChoice)) return `Entscheiden Sie für Zeile ${item.row} über alle Beitragsgruppenzuordnungen.`
  return undefined
}

/** Liefert den sichtbaren Namen einer DFBNet-Zeile. */
function memberName(member: Member): string {
  return [member.firstName, member.lastName].filter(Boolean).join(' ') || 'Ohne Namen'
}

/** Escaped semicolon-CSV cell with quoting only when required. */
function quoteCsvField(value: string): string {
  return /[;"\r\n]/.test(value) || value.trim() !== value ? `"${value.replace(/"/g, '""')}"` : value
}

/** Kodiert die DFBNet-Zeilen mit den eingegebenen Korrekturen als sichere CSV-Datei. */
function correctedFile(columns: string[], members: Member[], edits: Record<number, Record<string, string>>, name: string): File {
  const headers = editableColumns(columns)
  const rows = [headers, ...members.map((member) => headers.map((column) => sourceValue(member, columns, edits, column)))]
  const csv = `${rows.map((row) => row.map(quoteCsvField).join(';')).join('\r\n')}\r\n`
  return new File([csv], name, { type: 'text/csv' })
}

/** Wählt einen eindeutigen Treffer oder die Neuanlage; mehrdeutige Treffer bleiben offen. */
function defaultGroupChoice(matches: Match[]): string {
  return matches.length === 0 ? 'new' : matches.length === 1 ? matches[0].id : ''
}

/** Belegt eindeutige Zahlerverknüpfungen und vorhandene Finanzangaben vor, ohne Kontoinhaber als Zahler zu werten. */
function defaultDecision(member: Member, preview: Preview): MemberDecision {
  const value = (column: string) => {
    const index = preview.columns.findIndex((name) => name.toLowerCase() === column.toLowerCase())
    return index < 0 ? '' : member.sourceValues[index].trim()
  }
  const payerMember = value('Abweichender Zahler Mitglied')
  const payerName = value('Abweichender Zahler Kontoinhaber')
  const payerFlagValue = value('Fremder Zahler')
  const payerFlag = payerFlagValue.toLocaleLowerCase('de-DE')
  const hasExternalPayer = Boolean(payerFlag && !['nein', 'no', 'false', '0'].includes(payerFlag))
  const flagName = ['ja', 'yes', 'true', 'wahr', '1', 'extern', 'external'].includes(payerFlag) ? '' : payerFlagValue
  const same = (left: string, right: string) =>
    left.trim().replace(/\s+/g, ' ').toLocaleLowerCase('de-DE') === right.trim().replace(/\s+/g, ' ').toLocaleLowerCase('de-DE')
  const payerReference = payerMember || (hasExternalPayer ? (flagName || payerName) : '')
  const payerNameParts = payerReference.split(',').map((part) => part.trim())
  const normalizedPayerName = payerNameParts.length === 2 ? `${payerNameParts[1]} ${payerNameParts[0]}` : payerReference
  const isSelf = Boolean(payerReference && (same(member.externalNumber ?? '', payerReference) ||
    same(memberName(member), normalizedPayerName) || member.payerIsSelf))
  const rows = payerReference ? preview.members.filter((candidate) => candidate.row !== member.row &&
    (same(candidate.externalNumber ?? '', payerReference) || same([candidate.firstName, candidate.lastName].filter(Boolean).join(' '), normalizedPayerName))) : []
  const existingMembers = payerReference ? preview.payerMembers.filter((candidate) => same(candidate.name, normalizedPayerName) &&
    !(isSelf && (candidate.id === member.identityMemberId || (member.matches.length === 1 && candidate.id === member.matches[0].id))) &&
    !rows.some((row) => row.identityMemberId === candidate.id || (row.matches.length === 1 && row.matches[0].id === candidate.id))) : []
  const externalPayerName = normalizedPayerName
  const external = !isSelf && rows.length === 0 && existingMembers.length === 0 && externalPayerName
    ? preview.externalPayers.filter((candidate) => same(candidate.name, externalPayerName)) : []
  const payerChoices = [...(isSelf ? ['self'] : []), ...rows.map((row) => `row:${row.row}`), ...existingMembers.map((match) => `member:${match.id}`),
    ...external.map((match) => `external:${match.id}`)]
  let payerChoice = !payerReference ? 'keep' : ''
  if (member.payerIsSelf) payerChoice = 'self'
  else if (payerChoices.length === 1) payerChoice = payerChoices[0]
  else if (payerChoices.length === 0 && payerReference && !/^\d+$/.test(externalPayerName)) payerChoice = 'new-external'
  const hasBankData = (prefix: string, ignoreHolder = false) => ['IBAN', 'BIC', 'Kontoinhaber', 'Kreditinstitut']
    .some((column) => !(ignoreHolder && column === 'Kontoinhaber') && value(prefix + column))
  const identityMatches = member.identityMemberId && member.matches.some((match) => match.id === member.identityMemberId)
  return {
    row: member.row,
    memberChoice: member.oldNumberMatches.length > 1 ? '' : member.identityMemberId ? (identityMatches || member.identityMemberInRecycleBin ? member.identityMemberId : '') : defaultGroupChoice(member.matches),
    restoreMember: false,
    payer: { choice: payerChoice, externalName: payerChoice === 'new-external' ? externalPayerName : '' },
    payment: { memberBank: hasBankData(''), payerBank: hasBankData('Abweichender Zahler ', member.payerIsSelf && member.payerHolderIsSelf), mandate: Boolean(value('Mandatsreferenz')) },
    departments: member.departments.map((department, departmentIndex) => ({
      departmentIndex, groupChoice: defaultGroupChoice(department.matches), includeFuture: true,
    })),
    contributions: member.departments.flatMap((department, departmentIndex) =>
      department.contributions.map((contribution, contributionIndex) => ({
        departmentIndex, contributionIndex, groupChoice: defaultGroupChoice(contribution.matches), includeFuture: true,
      }))),
  }
}

/** Wählt fehlerfreie Zeilen nur dann vor, wenn ihre Zahlerzeilen ebenfalls übernommen werden können. */
function initialSelection(members: Member[], decisions: MemberDecision[]): Set<number> {
  const allRows = new Set(members.map((member) => member.row))
  const decisionsByRow = new Map(decisions.map((decision) => [decision.row, decision]))
  const selected = new Set(members.filter((member) => {
    const decision = decisionsByRow.get(member.row)
    return decision && !memberHasErrors(member) && !payerIssue(decision, allRows, decisionsByRow)
  }).map((member) => member.row))
  const dependents = new Map<number, number[]>()
  const unavailable: number[] = []
  for (const decision of decisions) {
    if (!decision.payer.choice.startsWith('row:')) continue
    const payerRow = Number(decision.payer.choice.slice(4))
    const payerDependents = dependents.get(payerRow)
    if (payerDependents) payerDependents.push(decision.row)
    else dependents.set(payerRow, [decision.row])
    if (!selected.has(payerRow)) unavailable.push(decision.row)
  }
  for (const row of unavailable) {
    if (selected.delete(row)) unavailable.push(...(dependents.get(row) ?? []))
  }
  return selected
}

/** Zeigt eine vertrauliche DFBNet-Vorschau und übernimmt bestätigte Mitglieder und Beiträge. */
export default function DfbNetPreview({ canRestoreMember }: { canRestoreMember: boolean }) {
  const [file, setFile] = useState<File | null>(null)
  const [preview, setPreview] = useState<Preview | null>(null)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)
  const [opened, setOpened] = useState<Set<number>>(() => new Set())
  const [decisions, setDecisions] = useState<MemberDecision[]>([])
  const [selected, setSelected] = useState<Set<number>>(() => new Set())
  const [result, setResult] = useState<ImportResult | null>(null)
  const [sourceEdits, setSourceEdits] = useState<Record<number, Record<string, string>>>({})
  const [searchText, setSearchText] = useState('')
  const [errorsOnly, setErrorsOnly] = useState(false)
  const [resultStatus, setResultStatus] = useState('all')
  const [draftVersion, setDraftVersion] = useState(0)
  const [draftReference, setDraftReference] = useState<{ id: string; version: string } | null>(null)
  const hasPendingEdits = Object.keys(sourceEdits).length > 0

  /** Sendet die ausgewählte Datei zur serverseitigen Vorschau. */
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!file) return
    await createPreview(file)
  }

  /** Erstellt eine Vorschau für eine Datei oder einen gespeicherten Entwurf. */
  async function createPreview(selectedFile: File) {
    setError('')
    setPreview(null)
    setResult(null)
    setDecisions([])
    setSelected(new Set())
    setOpened(new Set())
    setSourceEdits({})
    setSearchText('')
    setErrorsOnly(false)
    setResultStatus('all')
    setLoading(true)
    try {
      const body = new FormData()
      body.append('file', selectedFile)
      const response = await fetch('/api/imports/dfbnet/preview', { method: 'POST', body })
      if (!response.ok) {
        const problem: unknown = await response.json()
        if (problem && typeof problem === 'object' && 'errors' in problem && problem.errors && typeof problem.errors === 'object') {
          const messages = Object.values(problem.errors).flat()
          throw new Error(messages.length ? String(messages[0]) : `Die Vorschau ist fehlgeschlagen (${response.status}).`)
        }
        if (problem && typeof problem === 'object' && 'title' in problem && typeof problem.title === 'string') throw new Error(problem.title)
        throw new Error(`Die Vorschau ist fehlgeschlagen (${response.status}).`)
      }
      const next = await response.json() as Preview
      const nextDecisions = next.members.map((member) => defaultDecision(member, next))
      setPreview(next)
      setDecisions(nextDecisions)
      setSelected(initialSelection(next.members, nextDecisions))
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Vorschau konnte nicht erstellt werden.')
    } finally {
      setLoading(false)
    }
  }

  /** Aktualisiert eine explizite Entscheidung für eine Mitgliederzeile. */
  function updateMember(row: number, memberChoice: string) {
    setDecisions((current) => current.map((item) => item.row === row ? { ...item, memberChoice } : item))
  }

  /** Aktualisiert die Auswahl einer Beitragsgruppe oder eines zukünftigen Zeitraums. */
  function updateContribution(row: number, departmentIndex: number, contributionIndex: number, change: Partial<ContributionDecision>) {
    setDecisions((current) => current.map((item) => item.row !== row ? item : {
      ...item, contributions: item.contributions.map((entry) =>
        entry.departmentIndex === departmentIndex && entry.contributionIndex === contributionIndex ? { ...entry, ...change } : entry),
    }))
  }

  /** Aktualisiert die bestätigte Gruppenzuordnung eines Abteilungszeitraums. */
  function updateDepartment(row: number, departmentIndex: number, change: Partial<DepartmentDecision>) {
    setDecisions((current) => current.map((item) => item.row !== row ? item : {
      ...item, departments: item.departments.map((entry) =>
        entry.departmentIndex === departmentIndex ? { ...entry, ...change } : entry),
    }))
  }

  /** Aktualisiert die bestätigte Zahlendenzuordnung einer Importzeile. */
  function updatePayer(row: number, change: Partial<MemberDecision['payer']>) {
    setDecisions((current) => current.map((item) => item.row === row ? { ...item, payer: { ...item.payer, ...change } } : item))
  }

  /** Aktualisiert die einzeln bestätigten Bank- und Mandatsdaten einer Importzeile. */
  function updatePayment(row: number, change: Partial<MemberDecision['payment']>) {
    setDecisions((current) => current.map((item) => item.row === row ? { ...item, payment: { ...item.payment, ...change } } : item))
  }

  /** Aktualisiert einen Quellwert, der vor dem Import serverseitig erneut geprüft wird. */
  function updateSourceValue(row: number, column: string, value: string) {
    setSourceEdits((current) => ({ ...current, [row]: { ...current[row], [column]: value } }))
  }

  /** Baut aus den korrigierten Vorschauzeilen eine Datei und erstellt eine neue Vorschau. */
  function checkPreviewEdits() {
    if (!file || !preview || !hasPendingEdits) return
    const updatedFile = correctedFile(preview.columns, preview.members, sourceEdits, file.name)
    setFile(updatedFile)
    setDraftReference(null)
    void createPreview(updatedFile)
  }

  /** Prüft Korrekturen aus der Ergebnisübersicht erneut, bevor sie erneut übernommen werden. */
  function checkResultEdits() {
    if (!file || !result || !hasPendingEdits) return
    const updatedFile = correctedFile(result.columns, result.members.map((item) => item.member), sourceEdits, file.name)
    setFile(updatedFile)
    setDraftReference(null)
    void createPreview(updatedFile)
  }

  /** Übermittelt die Datei und die ausdrücklich bestätigten Entscheidungen zur erneuten Prüfung. */
  async function importMembers() {
    if (!file || !preview || hasPendingEdits) return
    setLoading(true)
    setError('')
    try {
      const body = new FormData()
      body.append('file', file)
      body.append('decisions', JSON.stringify({ revision: preview.revision, members: decisions.filter((item) => selected.has(item.row)), draft: draftReference }))
      const response = await fetch('/api/imports/dfbnet/import', { method: 'POST', body })
      if (!response.ok) {
        if (response.status === 403) throw new Error('Die erforderliche Berechtigung für die Übernahme oder Wiederherstellung fehlt.')
        const problem: unknown = await response.json()
        if (problem && typeof problem === 'object' && 'errors' in problem && problem.errors && typeof problem.errors === 'object') {
          const messages = Object.values(problem.errors).flat()
          throw new Error(messages.length ? String(messages[0]) : `Die Übernahme ist fehlgeschlagen (${response.status}).`)
        }
        if (problem && typeof problem === 'object' && 'title' in problem && typeof problem.title === 'string') throw new Error(problem.title)
        throw new Error(`Die Übernahme ist fehlgeschlagen (${response.status}).`)
      }
      const imported = await response.json() as ImportResponse
      const importedByRow = new Map(imported.members.map((item) => [item.row, item]))
      const submittedByRow = new Map(decisions.filter((item) => selected.has(item.row)).map((item) => [item.row, item]))
      const resultMembers = preview.members.map((member): ResultMember => {
        const outcome = importedByRow.get(member.row)
        const decision = submittedByRow.get(member.row)
        const unresolvedPayer = !outcome ? payerIssues.get(member.row) : undefined
        const issues = [
          ...(outcome?.issues ?? []),
          ...(unresolvedPayer ? [unresolvedPayer] : []),
          ...member.errors,
          ...member.fieldIssues.map((issue) => `${issue.column}: ${issue.message}`),
          ...member.departments.flatMap((department) => department.contributions
            .map((contribution) => contribution.intervalIssue).filter((issue): issue is string => issue !== null)),
        ]
        return {
          member,
          memberId: outcome?.memberId ?? null,
          imported: outcome?.imported ?? [],
          issues: [...new Set(issues)],
          selected: selected.has(member.row),
          skipped: decision?.memberChoice === 'skip',
        }
      })
      setResult({ importedMembers: imported.importedMembers, errorCount: imported.errorCount, columns: preview.columns, members: resultMembers })
      setPreview(null)
      setDraftVersion((value) => value + 1)
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Die Übernahme ist fehlgeschlagen.')
    } finally {
      setLoading(false)
    }
  }

  const selectedDecisions = decisions.filter((item) => selected.has(item.row))
  const decisionsByRow = new Map(decisions.map((item) => [item.row, item]))
  const payerIssues = new Map(decisions.map((item) => [item.row, payerIssue(item, selected, decisionsByRow)]))
  const resultSummary = useRef<HTMLParagraphElement>(null)
  useEffect(() => {
    if (result) resultSummary.current?.focus()
  }, [result])
  const errorFreeMembers = preview?.members.filter((member) => !memberHasErrors(member) && !payerIssues.get(member.row)) ?? []
  const filteredPreviewMembers = preview?.members.filter((member) =>
    (!errorsOnly || memberHasErrors(member) || payerIssues.get(member.row)) && memberName(member).toLocaleLowerCase('de-DE').includes(searchText.trim().toLocaleLowerCase('de-DE'))) ?? []
  const filteredResultMembers = result?.members.filter((item) =>
    (!errorsOnly || resultHasErrors(item)) &&
    (resultStatus === 'all' ||
      (resultStatus === 'imported' && item.memberId) ||
      (resultStatus === 'not-imported' && !item.memberId) ||
      (resultStatus === 'imported-with-errors' && item.memberId && resultHasErrors(item)) ||
      (resultStatus === 'imported-without-errors' && item.memberId && !resultHasErrors(item))) &&
    memberName(item.member).toLocaleLowerCase('de-DE').includes(searchText.trim().toLocaleLowerCase('de-DE'))) ?? []
  const resultErrorRows = result?.members.filter(resultHasErrors).length ?? 0
  const importDisabledReason = loading
    ? 'Eine Anfrage wird gerade verarbeitet.'
    : hasPendingEdits
      ? 'Bitte prüfen Sie die korrigierten Daten erneut, bevor Sie den Import starten.'
      : selectedDecisions.length === 0
        ? 'Bitte wählen Sie mindestens eine Person zur Übernahme aus.'
        : selectedDecisions.map((item) => {
          const member = preview?.members.find((candidate) => candidate.row === item.row)
          if (member?.oldNumberMatches.some((match) => match.id === item.memberChoice && match.inRecycleBin) && !item.restoreMember)
            return canRestoreMember ? `Bestätigen Sie die Wiederherstellung für Zeile ${item.row}.` : `Für die Wiederherstellung in Zeile ${item.row} ist Administrationsschreibrecht erforderlich.`
          return decisionBlocker(item, payerIssues.get(item.row))
        }).find((reason) => reason !== undefined)

  return <section className="dt-card" aria-label="DFBNet-Vorschau">
      <h2>DFBNet-Datei prüfen<span className="dt-dot">.</span></h2>
      <p>Fehlerfreie Mitglieder sind vorausgewählt. Fehlerhafte Zeilen können Sie prüfen und korrigieren; alle Personen und einzelne Daten bleiben separat abwählbar. Neue Beitragsgruppen bleiben bis zur Ergänzung des Jahresbetrags unvollständig.</p>
      <p>Mehrere Ehrungen in einer CSV-Zelle werden durch Semikolon oder Zeilenumbruch getrennt; die Zelle muss in Anführungszeichen stehen. Bestehende Ehrungen bleiben erhalten.</p>
      <DfbNetDrafts version={draftVersion} onPrepareFile={(selectedFile, draft) => { setFile(selectedFile); setDraftReference(draft); void createPreview(selectedFile) }} />
      <form className="dt-form" onSubmit={(event) => void submit(event)}>
        <label className="dt-field"><span className="dt-field__label">DFBNet-CSV-Datei</span><input className="dt-input" type="file" accept=".csv,text/csv" required disabled={loading} onChange={(event) => { setFile(event.target.files?.[0] ?? null); setDraftReference(null); setPreview(null); setResult(null); setDecisions([]); setOpened(new Set()); setSourceEdits({}); setSearchText(''); setErrorsOnly(false); setResultStatus('all'); setError('') }} /></label>
        <div><button className="dt-btn dt-btn--secondary" type="submit" disabled={loading}>{loading ? 'Datei wird geprüft' : 'Vorschau erstellen'}</button></div>
      </form>
      {!preview && error && <p className="dt-error" role="alert">{error}</p>}
      {result && <div>
        <p ref={resultSummary} tabIndex={-1} role="status">Übernahme: {result.importedMembers} Mitglieder · {result.errorCount} Fehler bei der Übernahme · {resultErrorRows} fehlerhafte Zeilen.</p>
        <label className="dt-field"><span className="dt-field__label">Nach Namen filtern</span><input className="dt-input" type="search" value={searchText} onChange={(event) => setSearchText(event.target.value)} /></label>
        <label className="dt-field"><span className="dt-field__label">Nach Importstatus filtern</span><select className="dt-select" value={resultStatus} onChange={(event) => setResultStatus(event.target.value)}>
          <option value="all">Alle Importzeilen</option>
          <option value="imported">Übernommen</option>
          <option value="not-imported">Nicht übernommen</option>
          <option value="imported-without-errors">Übernommen ohne Fehler</option>
          <option value="imported-with-errors">Übernommen mit Fehlern</option>
        </select></label>
        <label className="dt-check"><input type="checkbox" checked={errorsOnly} onChange={(event) => setErrorsOnly(event.target.checked)} />Nur Zeilen mit Fehlern anzeigen</label>
        <div className="dt-table-scroll"><table className="dt-table" aria-label="Ergebnis des DFBNet-Imports">
          <thead><tr><th>Zeile</th><th>Name</th><th>Status</th><th>Ergebnis</th><th>Details</th></tr></thead>
          <tbody>{filteredResultMembers.map((item) => {
            const hasIssues = resultHasErrors(item)
            const status = item.memberId ? hasIssues ? 'Übernommen mit Fehlern' : 'Übernommen' : hasIssues ? 'Fehler' : !item.selected ? 'Nicht ausgewählt' : item.skipped ? 'Nicht übernommen' : 'Nicht übernommen'
            return <tr key={item.member.row}>
              <td>{item.member.row}</td>
              <td>{memberName(item.member)}</td>
              <td>{status}</td>
              <td><ul>{[...item.imported, ...item.issues].map((message, index) => <li key={`${index}-${message}`}>{message}</li>)}</ul></td>
              <td><details onToggle={(event) => {
                const isOpen = event.currentTarget.open
                setOpened((current) => {
                  if (current.has(item.member.row) === isOpen) return current
                  const next = new Set(current)
                  if (isOpen) next.add(item.member.row)
                  else next.delete(item.member.row)
                  return next
                })
              }}>
                <summary>Zeile {item.member.row}: {memberName(item.member)}{item.member.externalNumber ? ` (${item.member.externalNumber})` : ''}{hasIssues && <span className="dt-error"> · {item.issues.length || item.member.problemCount} offene Punkte</span>}</summary>
                {opened.has(item.member.row) && <>
                  <div className="dt-table-scroll"><table className="dt-table dfb-preview-table" aria-label={`Quelldaten Zeile ${item.member.row}`}>
                    <thead><tr><th>Feld</th><th>Wert</th><th>Prüfung</th></tr></thead>
                    <tbody>{displayedSourceColumns(item.member, result.columns, sourceEdits).map((column) => {
                      const issue = item.member.fieldIssues.find((entry) => entry.column.toLocaleLowerCase('de-DE') === column.toLocaleLowerCase('de-DE'))
                      const value = sourceValue(item.member, result.columns, sourceEdits, column)
                      return <tr key={column}>
                        <th scope="row">{column}</th>
                        <td>{column.toLocaleLowerCase('de-DE') === 'ehrungen'
                          ? <textarea className="dt-input" aria-label={`Quelldaten ${column}, Zeile ${item.member.row}`} value={value} disabled={loading} onChange={(event) => updateSourceValue(item.member.row, column, event.target.value)} />
                          : <input className="dt-input" aria-label={`Quelldaten ${column}, Zeile ${item.member.row}`} value={value} disabled={loading} onChange={(event) => updateSourceValue(item.member.row, column, event.target.value)} />}</td>
                        <td>{issue?.message ?? (value.trim() ? 'Fachlich prüfen' : 'Fehlende Angabe')}</td>
                      </tr>
                    })}</tbody>
                  </table></div>
                  {item.memberId && <DfbNetPaymentDetails memberId={item.memberId} />}
                </>}
              </details></td>
            </tr>
          })}</tbody>
        </table></div>
        {filteredResultMembers.length === 0 && <p>Keine passenden Importzeilen gefunden.</p>}
        {hasPendingEdits && <button className="dt-btn dt-btn--primary" type="button" disabled={loading} onClick={checkResultEdits}>Korrigierte Daten erneut prüfen</button>}
      </div>}
      {preview && <div>
        <p role="status">Vorschau: {preview.members.length} Mitglieder · {preview.members.reduce((count, member) => count + member.problemCount + (payerIssues.get(member.row) ? 1 : 0), 0)} Fehler. Es wurden keine Daten übernommen.</p>
        <label className="dt-check"><input type="checkbox" disabled={loading || hasPendingEdits || errorFreeMembers.length === 0} checked={errorFreeMembers.length > 0 && errorFreeMembers.every((member) => selected.has(member.row))} onChange={(event) => setSelected(event.target.checked ? new Set(errorFreeMembers.map((member) => member.row)) : new Set())} />Alle fehlerfreien Mitglieder auswählen</label>
        <p>{selected.size} Mitglieder ausgewählt. Offene Zuordnungen und Zahler aus abgewählten Zeilen müssen vor der Übernahme geprüft werden.</p>
        <label className="dt-field"><span className="dt-field__label">Nach Namen filtern</span><input className="dt-input" type="search" value={searchText} onChange={(event) => setSearchText(event.target.value)} /></label>
        <label className="dt-check"><input type="checkbox" checked={errorsOnly} onChange={(event) => setErrorsOnly(event.target.checked)} />Nur Zeilen mit Fehlern anzeigen</label>
        <div className="dt-table-scroll"><table className="dt-table" aria-label="DFBNet-Importvorschau">
          <thead><tr><th>Übernehmen</th><th>Zeile</th><th>Name</th><th>Fehler</th><th>Details</th></tr></thead>
          <tbody>{filteredPreviewMembers.map((member) => {
            const payerError = payerIssues.get(member.row)
            const errorCount = (member.problemCount || member.errors.length + member.fieldIssues.length) + (payerError ? 1 : 0)
            return <tr key={member.row}>
        <td><label className="dt-check"><input type="checkbox" disabled={loading || hasPendingEdits} checked={selected.has(member.row)} onChange={(event) => {
          const checked = event.target.checked
          setSelected((current) => {
            const next = new Set(current)
            if (checked) next.add(member.row)
            else next.delete(member.row)
            return next
          })
        }} aria-label={`Zeile ${member.row} zur Übernahme auswählen`} /></label></td>
        <td>{member.row}</td>
        <td>{memberName(member)}</td>
        <td>{memberHasErrors(member) || payerError ? <>
          <span className="dt-error">{errorCount} Fehler</span>
          <ul>{[
            ...member.fieldIssues.map((issue) => `${issue.column}: ${issue.message}`),
            ...member.errors.filter((message) => !member.fieldIssues.some((issue) =>
              message.toLocaleLowerCase('de-DE').startsWith(issue.column.toLocaleLowerCase('de-DE') + ' '))),
            ...member.departments.flatMap((department) => department.contributions
              .map((contribution) => contribution.intervalIssue).filter((issue): issue is string => issue !== null)),
            ...(payerError ? [payerError] : []),
          ].map((message, index) => <li key={`${index}-${message}`}>{message}</li>)}</ul>
        </> : 'Keine'}</td>
        <td><details onToggle={(event) => {
          const isOpen = event.currentTarget.open
          setOpened((current) => {
            if (current.has(member.row) === isOpen) return current
            const next = new Set(current)
            if (isOpen) next.add(member.row)
            else next.delete(member.row)
            return next
          })
        }}>
          <summary>Zeile {member.row}: {memberName(member)}{member.externalNumber ? ` (${member.externalNumber})` : ''}{(memberHasErrors(member) || payerError) && <span className="dt-error"> · {errorCount} Fehler</span>}</summary>
          {opened.has(member.row) && <>
          <label className="dt-field"><span className="dt-field__label">Mitglied in Zeile {member.row}</span><select className="dt-select" value={decisions.find((item) => item.row === member.row)?.memberChoice ?? ''} disabled={loading} onChange={(event) => updateMember(member.row, event.target.value)}>
            <option value="">Bitte entscheiden</option>
            <option value="new">Neues Mitglied anlegen</option>
            {member.oldNumberMatches.map((match) => <option key={match.id} value={match.id}>Alte Mitgliedsnummer: {match.name}{match.inRecycleBin ? ' (Papierkorb)' : ''}</option>)}
            {member.matches.filter((match) => !member.oldNumberMatches.some((old) => old.id === match.id)).map((match) => <option key={match.id} value={match.id}>{match.name} zuordnen</option>)}
          </select></label>
          {member.oldNumberMatches.some((match) => match.id === decisionsByRow.get(member.row)?.memberChoice && match.inRecycleBin) && <label className="dt-check"><input type="checkbox" disabled={loading || !canRestoreMember} checked={decisionsByRow.get(member.row)?.restoreMember ?? false} onChange={(event) => {
            const restoreMember = event.target.checked
            setDecisions((current) => current.map((item) => item.row === member.row ? { ...item, restoreMember } : item))
          }} />Mitglied aus dem Papierkorb wiederherstellen und übernehmen{!canRestoreMember && ' (Administrationsschreibrecht erforderlich)'}</label>}
          {(member.birthDate || member.payer) && <p>{member.birthDate && `Geburtsdatum: ${member.birthDate}`}{member.birthDate && member.payer && ' · '}{member.payer && `Zahler: ${member.payer}`}</p>}
          <label className="dt-field"><span className="dt-field__label">Zahler für Zeile {member.row}</span><select className="dt-select" disabled={loading || member.payerIsSelf} aria-invalid={Boolean(payerError)} aria-describedby={payerError ? `dfbnet-payer-error-${member.row}` : undefined} value={decisionsByRow.get(member.row)?.payer.choice ?? ''} onChange={(event) => updatePayer(member.row, { choice: event.target.value })}>
            <option value="">Bitte entscheiden</option><option value="keep">Vorhandene Zuordnung beibehalten</option><option value="self">Selbstzahlung bestätigen</option><option value="new-external">Neuen externen Zahler anlegen</option>
            {preview.payerMembers.map((payer) => <option key={payer.id} value={`member:${payer.id}`}>Mitglied: {payer.name}</option>)}
            {preview.externalPayers.map((payer) => <option key={payer.id} value={`external:${payer.id}`}>Externer Zahler: {payer.name}</option>)}
            {preview.members.filter((payer) => payer.row !== member.row).map((payer) => <option key={payer.row} value={`row:${payer.row}`}>Importzeile {payer.row}: {[payer.firstName, payer.lastName].filter(Boolean).join(' ')}</option>)}
          </select></label>
          {member.payerIsSelf && <p>Der angegebene Zahler entspricht dem Mitglied; die Zahlung wird dem Mitglied selbst zugeordnet.</p>}
          {member.paysForOthers && !member.payerIsSelf && <p>Dieses Mitglied ist als Zahler für andere Mitglieder gekennzeichnet.</p>}
          {payerError && <p className="dt-error" id={`dfbnet-payer-error-${member.row}`}>{payerError}</p>}
          {decisions.find((item) => item.row === member.row)?.payer.choice === 'new-external' && <label className="dt-field"><span className="dt-field__label">Name des externen Zahlers für Zeile {member.row}</span><input className="dt-input" maxLength={200} disabled={loading} value={decisions.find((item) => item.row === member.row)?.payer.externalName ?? ''} onChange={(event) => updatePayer(member.row, { externalName: event.target.value })} /></label>}
          <p>Das Mandat wird dem ausgewählten Zahler zugeordnet. Unklare Mandatsmerkmale werden zur Prüfung markiert.</p>
          <label className="dt-check"><input type="checkbox" disabled={loading} checked={decisions.find((item) => item.row === member.row)?.payment.memberBank ?? false} onChange={(event) => updatePayment(member.row, { memberBank: event.target.checked })} />Bankverbindung des Mitglieds übernehmen</label>
          <label className="dt-check"><input type="checkbox" disabled={loading} checked={decisions.find((item) => item.row === member.row)?.payment.payerBank ?? false} onChange={(event) => updatePayment(member.row, { payerBank: event.target.checked })} />Abweichende Bankverbindung übernehmen</label>
          <p>Der Kontoinhaber kann von der Zahlerzuordnung abweichen. Ein Kontoinhabername allein erstellt keine Zahlerzuordnung.</p>
          <label className="dt-check"><input type="checkbox" disabled={loading} checked={decisions.find((item) => item.row === member.row)?.payment.mandate ?? false} onChange={(event) => updatePayment(member.row, { mandate: event.target.checked })} />Mandat des Zahlers übernehmen</label>
          {member.matches.length > 0 && <p>Bestehende Mitglieder zur Prüfung: {member.matches.map((item) => item.name).join(', ')}</p>}
          {member.errors.length > 0 && <ul>{member.errors.map((item) => <li key={item}>{item}</li>)}</ul>}
          {member.departments.map((department, index) => <div key={`${department.name}-${index}`}>
            <p>Abteilung: {department.name}{department.start && ` · Beginn: ${department.start}`}{department.end && ` · Ende: ${department.end}`}{department.matches.length > 0 && ` · Vorschlag: ${department.matches.map((item) => item.name).join(', ')}`}</p>
            <label className="dt-field"><span className="dt-field__label">Gruppe für Abteilung {department.name}</span><select className="dt-select" disabled={loading} value={decisions.find((item) => item.row === member.row)?.departments[index]?.groupChoice ?? ''} onChange={(event) => updateDepartment(member.row, index, { groupChoice: event.target.value })}>
              <option value="">Bitte entscheiden</option><option value="skip">Nicht übernehmen</option><option value="new">Neue Gruppe anlegen</option>
              {department.matches.map((match) => <option key={match.id} value={match.id}>{match.name} zuordnen</option>)}
            </select></label>
            <label className="dt-check"><input type="checkbox" disabled={loading} checked={decisions.find((item) => item.row === member.row)?.departments[index]?.includeFuture ?? false} onChange={(event) => updateDepartment(member.row, index, { includeFuture: event.target.checked })} />Zukünftige Abteilung übernehmen</label>
            <ul>{department.contributions.map((contribution, itemIndex) => <li key={`${contribution.name}-${itemIndex}`}>{contribution.name}{contribution.amount && `: ${contribution.amount}`}{contribution.interval && `${contribution.amount ? ' / ' : ' · Intervall: '}${contribution.interval}`}{contribution.start && ` · Beginn: ${contribution.start}`}{contribution.end && ` · Ende: ${contribution.end}`}{contribution.matches.length > 0 && ` · Vorschlag: ${contribution.matches.map((item) => item.name).join(', ')}`}
              {contribution.annualAmountSuggestion !== null && <p>Jahresbetrag als Vorschlag: {new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR' }).format(contribution.annualAmountSuggestion)}. Der Betrag wird nicht automatisch gespeichert.</p>}
              {contribution.intervalIssue && <p className="dt-error">{contribution.intervalIssue}</p>}
              <label className="dt-field"><span className="dt-field__label">Beitragsgruppe für {department.name}: {contribution.name}</span><select className="dt-select" disabled={loading} value={decisions.find((item) => item.row === member.row)?.contributions.find((entry) => entry.departmentIndex === index && entry.contributionIndex === itemIndex)?.groupChoice ?? ''} onChange={(event) => updateContribution(member.row, index, itemIndex, { groupChoice: event.target.value })}>
                <option value="">Bitte entscheiden</option><option value="skip">Nicht übernehmen</option><option value="new">Neue eigene Beitragsgruppe mit offenem Jahresbetrag</option><option value="new-shared">Neue gemeinsame Beitragsgruppe für gleichnamige Beiträge</option>
                {contribution.matches.map((match) => <option key={match.id} value={match.id}>{match.name} zuordnen</option>)}
              </select></label>
              <label className="dt-check"><input type="checkbox" disabled={loading} checked={decisions.find((item) => item.row === member.row)?.contributions.find((entry) => entry.departmentIndex === index && entry.contributionIndex === itemIndex)?.includeFuture ?? false} onChange={(event) => updateContribution(member.row, index, itemIndex, { includeFuture: event.target.checked })} />Zukünftigen Beitrag übernehmen</label>
            </li>)}</ul>
          </div>)}
          <div className="dt-table-scroll"><table className="dt-table dfb-preview-table" aria-label={`Quelldaten Zeile ${member.row}`}>
            <thead><tr><th>Feld</th><th>Wert</th><th>Prüfung</th></tr></thead>
            <tbody>{displayedSourceColumns(member, preview.columns, sourceEdits).map((column) => {
              const issue = member.fieldIssues.find((entry) => entry.column.toLocaleLowerCase('de-DE') === column.toLocaleLowerCase('de-DE'))
              const value = sourceValue(member, preview.columns, sourceEdits, column)
              return <tr key={column}>
                <th scope="row">{column}</th>
                <td>{column.toLocaleLowerCase('de-DE') === 'ehrungen'
                  ? <textarea className="dt-input" aria-label={`Quelldaten ${column}, Zeile ${member.row}`} value={value} disabled={loading} onChange={(event) => updateSourceValue(member.row, column, event.target.value)} />
                  : <input className="dt-input" aria-label={`Quelldaten ${column}, Zeile ${member.row}`} value={value} disabled={loading} onChange={(event) => updateSourceValue(member.row, column, event.target.value)} />}</td>
                <td>{issue?.message ?? (value.trim() ? 'Fachlich prüfen' : 'Fehlende Angabe')}</td>
              </tr>
            })}</tbody>
          </table></div>
          </>}
        </details></td>
          </tr>})}</tbody>
        </table></div>
        {filteredPreviewMembers.length === 0 && <p>Keine passenden Importzeilen gefunden.</p>}
        {hasPendingEdits && <button className="dt-btn dt-btn--primary" type="button" disabled={loading} onClick={checkPreviewEdits}>Korrigierte Daten erneut prüfen</button>}
        <div className="member-import-action">
          {error && <p className="dt-error" role="alert">{error}</p>}
          <button className="dt-btn dt-btn--primary" type="button" aria-describedby={importDisabledReason ? 'dfbnet-import-disabled-reason' : undefined}
            disabled={Boolean(importDisabledReason)} onClick={() => void importMembers()}>Auswahl bestätigen und übernehmen</button>
          {importDisabledReason && <p id="dfbnet-import-disabled-reason" className="dt-muted" aria-live="polite">{importDisabledReason}</p>}
        </div>
      </div>}
  </section>
}
