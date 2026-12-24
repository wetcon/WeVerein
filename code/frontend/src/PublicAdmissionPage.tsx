import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import BrandWordmark from './BrandWordmark'

type PublicField = { key: string; label: string; required: boolean; type: string }
type PublicContribution = { contributionGroupId: string; name: string; annualAmount: number | null; currency: string; isMandatory: boolean }
type PublicDepartment = { departmentId: string; name: string; contributions: PublicContribution[] }
type PublicForm = { admissionFormId: string; name: string; organizationName: string; freeText: string | null; fields: PublicField[]; departments: PublicDepartment[] }

/** Liest eine Fehlerantwort als verständliche Meldung ohne interne Details. */
async function publicError(response: Response, fallback: string) {
  try {
    const body = await response.json() as { title?: string; errors?: Record<string, string[]> }
    return Object.values(body.errors ?? {}).flat()[0] ?? body.title ?? fallback
  } catch { return fallback }
}

/** Formatiert einen optionalen Jahresbeitrag in deutscher Währungsdarstellung. */
function formatContributionAmount(contribution: PublicContribution) {
  return contribution.annualAmount === null
    ? 'Betrag auf Anfrage'
    : new Intl.NumberFormat('de-DE', { style: 'currency', currency: contribution.currency }).format(contribution.annualAmount)
}

/** Zeigt ein veröffentlichtes Aufnahmeformular für die öffentliche Einreichung ohne Administrationszugang. */
export default function PublicAdmissionPage({ formId }: { formId: string }) {
  const [form, setForm] = useState<PublicForm | null>(null)
  const [values, setValues] = useState<Record<string, string>>({})
  const [selectedDepartmentIds, setSelectedDepartmentIds] = useState<string[]>([])
  const [contributionConsent, setContributionConsent] = useState(false)
  const [idempotencyKey] = useState(() => crypto.randomUUID())
  const [loading, setLoading] = useState(true)
  const [unavailable, setUnavailable] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let active = true
    fetch(`/api/public/admission-forms/${encodeURIComponent(formId)}`, { cache: 'no-store' })
      .then(async (response) => {
        if (response.status === 404) { if (active) setUnavailable(true); return null }
        if (!response.ok) throw new Error('Das Formular konnte nicht geladen werden.')
        return await response.json() as PublicForm
      })
      .then((result) => { if (active && result) setForm(result) })
      .catch(() => { if (active) setError('Das Formular konnte nicht geladen werden.') })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [formId])

  const selectedDepartments = form?.departments.filter((department) =>
    selectedDepartmentIds.includes(department.departmentId)) ?? []
  const selectedContributions = selectedDepartments.flatMap((department) =>
    department.contributions.map((contribution) => ({ departmentName: department.name, contribution })))

  /** Aktualisiert die Mehrfachauswahl der Abteilungen und setzt eine bisherige Beitragszustimmung zurück. */
  function toggleDepartment(departmentId: string, checked: boolean) {
    setSelectedDepartmentIds((current) => checked
      ? current.includes(departmentId) ? current : [...current, departmentId]
      : current.filter((item) => item !== departmentId))
    setContributionConsent(false)
    setError('')
  }

  /** Validiert über das Backend und übermittelt die eingegebenen Antragsdaten. */
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (selectedDepartments.length === 0) {
      setMessage('')
      setError('Bitte wählen Sie mindestens eine Abteilung.')
      return
    }
    if (selectedContributions.length > 0 && !contributionConsent) {
      setMessage('')
      setError(selectedContributions.length === 1
        ? 'Bitte bestätigen Sie den Beitrag der gewählten Abteilung.'
        : 'Bitte bestätigen Sie die Beiträge der gewählten Abteilungen.')
      return
    }
    setBusy(true); setError(''); setMessage('')
    try {
      const response = await fetch(`/api/admission-forms/${encodeURIComponent(formId)}/submissions`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          values: {
            ...values,
            departmentIds: selectedDepartments.map((department) => department.departmentId).join(','),
            contributionConsent: selectedContributions.length > 0 && contributionConsent ? 'true' : 'false',
          },
          idempotencyKey,
        }),
      })
      if (!response.ok) throw new Error(await publicError(response, 'Der Antrag konnte nicht übermittelt werden.'))
      const result = await response.json() as { admissionRequestId: string; alreadySubmitted: boolean }
      setMessage(result.alreadySubmitted
        ? 'Ihr Mitgliedsantrag wurde bereits übermittelt.'
        : 'Vielen Dank. Ihr Mitgliedsantrag ist eingegangen und wird geprüft.')
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Der Antrag konnte nicht übermittelt werden.')
    } finally {
      setBusy(false)
    }
  }

  return <main className="dt-centered">
    <section className="dt-card dt-access-card">
      <p className="dt-brand"><BrandWordmark /></p>
      <p className="dt-kicker">Online-Aufnahme</p>
      {loading && <p role="status">Formular wird geladen.</p>}
      {unavailable && <><h1>Formular nicht verfügbar<span className="dt-dot">.</span></h1><p>Dieses Aufnahmeformular ist nicht freigegeben oder wurde deaktiviert.</p></>}
      {error && <p className="dt-error" role="alert">{error}</p>}
      {form && (message ? <>
        <h1>Antrag eingegangen<span className="dt-dot">.</span></h1>
        <p role="status">{message}</p>
      </> : <>
        <h1>{form.name}<span className="dt-dot">.</span></h1>
        <p>Mitgliedsantrag bei {form.organizationName}. Pflichtfelder sind gekennzeichnet.</p>
        {form.freeText && <div className="public-admission-freetext" role="note" aria-label="Hinweis zum Formular"><p>{form.freeText}</p></div>}
        <form className="dt-form" onSubmit={(event) => void submit(event)}>
          <fieldset className="dt-field public-department-selection">
            <legend className="dt-field__label">Abteilungen *</legend>
            {form.departments.length === 0 && <p className="dt-error" role="alert">Derzeit ist keine Abteilung für das Formular freigegeben.</p>}
            <div className="public-department-options">
              {form.departments.map((department) => <label className="dt-check" key={department.departmentId}>
                <input type="checkbox" checked={selectedDepartmentIds.includes(department.departmentId)}
                  onChange={(event) => toggleDepartment(department.departmentId, event.target.checked)} />
                {department.name}
              </label>)}
            </div>
          </fieldset>
          {selectedContributions.length > 0 && <div className="public-contribution-confirmation">
            <p>Für die gewählten Abteilungen werden folgende Beiträge erhoben:</p>
            <ul>{selectedContributions.map(({ departmentName, contribution }) => <li key={`${departmentName}-${contribution.contributionGroupId}`}>
              {departmentName} – {contribution.name}: {formatContributionAmount(contribution)}
            </li>)}</ul>
            <label className="dt-check">
              <input type="checkbox" checked={contributionConsent}
                onChange={(event) => setContributionConsent(event.target.checked)} />
              Ich bin mit den angezeigten Beiträgen einverstanden.
            </label>
          </div>}
          {form.fields.map((field) => field.type === 'checkbox' ? <label className="dt-check" key={field.key}>
            <input type="checkbox" required={field.required} checked={values[field.key] === 'true'}
              onChange={(event) => setValues({ ...values, [field.key]: event.target.checked ? 'true' : 'false' })} />
            {field.label}{field.required && ' *'}
          </label> : field.type === 'textarea' ? <label className="dt-field" key={field.key}>
            <span className="dt-field__label">{field.label}{field.required && ' *'}</span>
            <textarea className="dt-input" rows={4} maxLength={4000} required={field.required} value={values[field.key] ?? ''}
              onChange={(event) => setValues({ ...values, [field.key]: event.target.value })} />
          </label> : <label className="dt-field" key={field.key}>
            <span className="dt-field__label">{field.label}{field.required && ' *'}</span>
            <input className="dt-input" type={field.type === 'date' ? 'date' : field.type === 'email' ? 'email' : 'text'}
              required={field.required} maxLength={field.key === 'iban' ? 34 : field.key === 'bic' ? 11 : field.key === 'accountHolder' ? 200 : undefined}
              value={values[field.key] ?? ''}
              onChange={(event) => setValues({ ...values, [field.key]: event.target.value })} />
          </label>)}
          <button className="dt-btn dt-btn--primary" type="submit" disabled={busy || form.departments.length === 0}>{busy ? 'Antrag wird übermittelt' : 'Mitgliedsantrag absenden'}</button>
        </form>
      </>)}
    </section>
  </main>
}
