// Story: E1 Vereinsbetrieb und Administration/F5 Gruppenverwaltung/S3 Familiengruppen auswerten.md
// UI-Abdeckung: Flagge Familienbeitrag und Personengrenzen im Beitragsdialog, Menüpunkt Familiengruppen,
// Auswahl des Familienbeitrags, nur Mitglieder mit diesem Beitrag, weitere Personen der Familiengruppe mit Alter,
// Beitragszusammensetzung, Personengrenzen, rot/grün OK/Nicht OK, Fortschrittsanzeige und Mitgliederlinks.
// Serverseitig geprüft: Validierung der Flagge und Grenzen, Rechte, Ablehnung von Nicht-Familienbeiträgen und Unveränderlichkeit der Daten.
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { ContributionsPage } from '../pages/ContributionsPage'

/** Liefert ein ISO-Datum für den Tag vor der angegebenen Anzahl Jahre. */
function birthDateYearsAgo(years: number) {
  const date = new Date()
  date.setFullYear(date.getFullYear() - years)
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const day = String(date.getDate()).padStart(2, '0')
  return `${date.getFullYear()}-${month}-${day}`
}

/** Ermittelt das am heutigen Tag vollendete Alter zu einem ISO-Geburtsdatum. */
function ageAt(birthDate: string) {
  const birth = new Date(`${birthDate}T00:00:00`)
  const today = new Date()
  let age = today.getFullYear() - birth.getFullYear()
  if (today.getMonth() < birth.getMonth() ||
      (today.getMonth() === birth.getMonth() && today.getDate() < birth.getDate())) {
    age -= 1
  }
  return age
}

test('Familienbeitrag und Personengrenzen im Beitragsdialog pflegen', async ({ page }) => {
  await new MembersListPage(page).signIn()
  await new ContributionsPage(page).open()
  await page.getByRole('button', { name: 'Beitragsgruppe anlegen' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Name', { exact: true }).fill('Familien-Tarif')
  await dialog.getByLabel('Jahresbetrag in Euro').fill('120,00')
  const familyFlag = dialog.getByLabel('Familienbeitrag')
  await expect(familyFlag).toBeVisible()
  await expect(dialog.getByLabel('Maximale Erwachsene')).toHaveCount(0)
  await familyFlag.check()
  await expect(dialog.getByLabel('Maximale Erwachsene')).toBeVisible()
  await dialog.getByLabel('Maximale Erwachsene').fill('2')
  await dialog.getByLabel('Maximale Personen bis einschließlich 18 Jahre').fill('1')
  await familyFlag.uncheck()
  await expect(dialog.getByLabel('Maximale Erwachsene')).toHaveCount(0)
  await familyFlag.check()
  await expect(dialog.getByLabel('Maximale Erwachsene')).toHaveValue('2')
  await expect(dialog.getByLabel('Maximale Personen bis einschließlich 18 Jahre')).toHaveValue('1')
  await dialog.getByLabel('Jahresbetrag in Euro').fill('0')
  await expect(dialog.getByLabel('Maximale Erwachsene')).toHaveCount(0)
  await dialog.getByLabel('Jahresbetrag in Euro').fill('120,00')
  await expect(dialog.getByLabel('Maximale Erwachsene')).toHaveValue('2')
  await dialog.getByRole('button', { name: 'Beitragsgruppe speichern' }).click()

  const row = page.getByRole('row', { name: /Familien-Tarif/ })
  await expect(row).toContainText('Hauptverein')
  await row.getByRole('button', { name: 'Bearbeiten' }).click()
  await expect(familyFlag).toBeChecked()
  await expect(dialog.getByLabel('Maximale Erwachsene')).toHaveValue('2')
  await expect(dialog.getByLabel('Maximale Personen bis einschließlich 18 Jahre')).toHaveValue('1')
  await dialog.getByLabel('Geltungsbereich').selectOption('Group')
  await expect(familyFlag).toBeChecked()
  await expect(dialog.getByLabel('Maximale Erwachsene')).toBeVisible()
})

test('Familiengruppen je Mitglied eines Familienbeitrags auswerten', async ({ page }) => {
  await new MembersListPage(page).signIn()
  async function createContribution(data: Record<string, unknown>) {
    const response = await page.request.post('/api/contributions/groups', { data })
    expect(response.ok()).toBeTruthy()
    return await response.json() as { contributionGroupId: string }
  }
  const familyMain = await createContribution({
    name: 'Familienbeitrag Auswertung', annualAmount: 100, currency: 'EUR', entryRule: 'FullYear',
    isActive: true, scope: 'Main', isFamilyContribution: true, maxAdults: 1, maxPersonsUpTo18: 1,
  })
  const familyCompanion = await createContribution({
    name: 'Freies Familienmitglied Auswertung', annualAmount: 0, currency: 'EUR', entryRule: 'FullYear',
    isActive: true, scope: 'Main', isFamilyContribution: true,
  })
  const normalAdult = await createContribution({
    name: 'Normaltarif Auswertung', annualAmount: 70, currency: 'EUR', entryRule: 'FullYear',
    isActive: true, scope: 'Main', isFamilyContribution: false,
  })

  const memberSearch = await page.request.get('/api/members?search=Ada&pageSize=10')
  expect(memberSearch.ok()).toBeTruthy()
  const ada = (await memberSearch.json() as { items: { memberId: string; firstName: string }[] }).items
    .find((item) => item.firstName === 'Ada')
  const graceSearch = await page.request.get('/api/members?search=Grace&pageSize=10')
  expect(graceSearch.ok()).toBeTruthy()
  const grace = (await graceSearch.json() as { items: { memberId: string; firstName: string }[] }).items
    .find((item) => item.firstName === 'Grace')
  expect(ada).toBeTruthy()
  expect(grace).toBeTruthy()

  async function createMember(firstName: string, lastName: string, birthDate: string, email: string) {
    const response = await page.request.post('/api/members', {
      data: {
        memberType: 'Person', firstName, lastName, birthDate,
        address: { street: '1 Teststraße', city: 'Testort', postalCode: '12345' },
        primaryEmail: email, entryDate: '2020-01-01', status: 'Active',
      },
    })
    expect(response.ok()).toBeTruthy()
    return (await response.json() as { memberId: string }).memberId
  }
  const childId = await createMember('Kind', 'Test', birthDateYearsAgo(10), 'kind@example.invalid')
  const daughterId = await createMember('Tochter', 'Alt', birthDateYearsAgo(25), 'tochter@example.invalid')
  const soloId = await createMember('Solo', 'Mitglied', birthDateYearsAgo(30), 'solo@example.invalid')
  const doppelAId = await createMember('Doppel', 'A', birthDateYearsAgo(40), 'doppel-a@example.invalid')
  const doppelBId = await createMember('Doppel', 'B', birthDateYearsAgo(42), 'doppel-b@example.invalid')
  const okayId = await createMember('Okay', 'Zahler', birthDateYearsAgo(32), 'okay@example.invalid')
  const okayChildId = await createMember('Okay', 'Kind', birthDateYearsAgo(10), 'okay-kind@example.invalid')

  async function assign(memberId: string, contributionGroupId: string) {
    const response = await page.request.post(`/api/contributions/members/${memberId}/assignments`, {
      data: { contributionGroupId },
    })
    expect(response.ok()).toBeTruthy()
  }
  await assign(ada!.memberId, familyMain.contributionGroupId)
  await assign(grace!.memberId, familyCompanion.contributionGroupId)
  await assign(childId, familyCompanion.contributionGroupId)
  await assign(daughterId, normalAdult.contributionGroupId)
  await assign(soloId, familyMain.contributionGroupId)
  await assign(doppelAId, familyMain.contributionGroupId)
  await assign(doppelBId, familyMain.contributionGroupId)
  await assign(okayId, familyMain.contributionGroupId)
  await assign(okayChildId, familyCompanion.contributionGroupId)
  for (const [memberId, payerMemberId] of [
    [grace!.memberId, ada!.memberId],
    [childId, ada!.memberId],
    [daughterId, ada!.memberId],
    [doppelBId, doppelAId],
    [okayChildId, okayId],
  ]) {
    const payerResponse = await page.request.put(`/api/contributions/members/${memberId}/payer`, {
      data: { payerMemberId, externalPayerId: null },
    })
    expect(payerResponse.ok()).toBeTruthy()
  }

  const navigation = page.getByRole('navigation', { name: 'Hauptnavigation' })
  const membersMenu = navigation.getByRole('button', { name: 'Mitglieder', exact: true })
  if (await membersMenu.getAttribute('aria-expanded') !== 'true') await membersMenu.click()
  await navigation.locator('#members-subnav').getByRole('button', { name: 'Familiengruppen', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Familiengruppen.' })).toBeVisible()

  const panel = page.getByRole('region', { name: 'Familiengruppen auswerten' })
  const memberRow = (name: string) => panel.getByRole('row').filter({
    has: page.getByRole('link', { name, exact: true }),
  })
  await panel.getByLabel('Familienbeitrag').selectOption({ label: 'Familienbeitrag Auswertung' })
  await expect(panel).toContainText('Maximal Erwachsene: 1')
  await expect(panel).toContainText('Maximal Personen bis einschließlich 18 Jahre: 1')

  const adaAge = ageAt('1815-12-10')
  const graceAge = ageAt('1906-12-09')
  const adaRow = memberRow('Ada Lovelace')
  await expect(adaRow.getByRole('link', { name: 'Ada Lovelace' })).toHaveAttribute(
    'href', `/?bereich=mitglieder&mitglied=${ada!.memberId}`)
  await expect(adaRow.getByRole('cell', { name: String(adaAge), exact: true })).toBeVisible()
  await expect(adaRow).toContainText(`Grace Hopper (Alter: ${graceAge}) · gezahlt · Freies Familienmitglied Auswertung`)
  await expect(adaRow).toContainText('Kind Test (Alter: 10) · gezahlt · Freies Familienmitglied Auswertung')
  await expect(adaRow).not.toContainText('Tochter Alt')
  await expect(adaRow).not.toContainText(`Ada Lovelace (Alter: ${adaAge})`)
  await expect(adaRow).toContainText('Erwachsene: 2 · Personen bis einschließlich 18 Jahre: 1')
  await expect(adaRow).toContainText('Nicht OK')
  await expect(adaRow).toContainText('Erwachsene: 2 Personen, zulässig höchstens 1.')
  await expect(memberRow('Grace Hopper')).toHaveCount(0)
  await expect(memberRow('Kind Test')).toHaveCount(0)
  await expect(memberRow('Tochter Alt')).toHaveCount(0)
  const soloRow = memberRow('Solo Mitglied')
  await expect(soloRow).toContainText('Nicht OK')
  await expect(soloRow).toContainText('Zahler ohne weitere Familienmitglieder')
  await expect(soloRow).toContainText('Keine weiteren Personen')
  const okayRow = memberRow('Okay Zahler')
  await expect(okayRow).toContainText('OK')
  await expect(okayRow).toContainText('Okay Kind (Alter: 10) · gezahlt · Freies Familienmitglied Auswertung')
  await expect(okayRow).toContainText('Regeln eingehalten')
  const doppelARow = memberRow('Doppel A')
  await expect(doppelARow).toContainText('Nicht OK')
  await expect(doppelARow).toContainText('Beitragszusammensetzung: 2 Mitglieder haben einen Beitrag größer als 0 € (erwartet: genau eines).')
  await expect(doppelARow).toContainText('Doppel B (Alter: 42) · gezahlt · Familienbeitrag Auswertung')
  await expect(memberRow('Doppel B')).toContainText('Doppel A (Alter: 40) · zahlt · Familienbeitrag Auswertung')

  await panel.getByLabel('Regelstatus', { exact: true }).selectOption('ok')
  await expect(memberRow('Okay Zahler')).toBeVisible()
  await expect(memberRow('Solo Mitglied')).toHaveCount(0)
  await expect(memberRow('Ada Lovelace')).toHaveCount(0)
  await expect(memberRow('Doppel A')).toHaveCount(0)
  await panel.getByLabel('Regelstatus', { exact: true }).selectOption('notOk')
  await expect(memberRow('Ada Lovelace')).toBeVisible()
  await expect(memberRow('Doppel A')).toBeVisible()
  await expect(memberRow('Solo Mitglied')).toBeVisible()
  await expect(memberRow('Okay Zahler')).toHaveCount(0)
  await panel.getByLabel('Regelstatus', { exact: true }).selectOption('all')
  await expect(memberRow('Okay Zahler')).toBeVisible()
  await expect(memberRow('Solo Mitglied')).toBeVisible()
  await expect(memberRow('Ada Lovelace')).toBeVisible()

  const releaseEvaluation: { current: (() => void) | null } = { current: null }
  const evaluationPattern = '**/api/contributions/groups/*/family-groups*'
  await page.route(evaluationPattern, async (route) => {
    await new Promise<void>((resolve) => { releaseEvaluation.current = resolve })
    await route.continue()
  })
  await panel.getByLabel('Familienbeitrag').selectOption({ label: 'Freies Familienmitglied Auswertung' })
  await expect(panel.getByRole('progressbar')).toBeVisible()
  await expect(panel).toContainText('Mitglieder werden geladen …')
  releaseEvaluation.current?.()
  await expect(memberRow('Grace Hopper')).toBeVisible()
  await page.unroute(evaluationPattern)
  await expect(panel).toContainText('Maximal Erwachsene: Keine Begrenzung')
  await expect(panel).toContainText('Für diesen Familienbeitrag ist keine Begrenzung konfiguriert.')
  await expect(panel.getByLabel('Regelstatus', { exact: true })).toHaveValue('all')
  await expect(memberRow('Ada Lovelace')).toHaveCount(0)
  await expect(memberRow('Solo Mitglied')).toHaveCount(0)
  await expect(memberRow('Tochter Alt')).toHaveCount(0)
  const graceAsMemberRow = memberRow('Grace Hopper')
  await expect(graceAsMemberRow).toContainText('OK')
  await expect(graceAsMemberRow).toContainText('Keine Begrenzung konfiguriert')
  await expect(graceAsMemberRow).toContainText(`Ada Lovelace (Alter: ${adaAge}) · zahlt · Familienbeitrag Auswertung`)
  await expect(graceAsMemberRow).toContainText('Kind Test (Alter: 10) · gezahlt · Freies Familienmitglied Auswertung')
  await expect(graceAsMemberRow).not.toContainText(`Grace Hopper (Alter: ${graceAge})`)

  await panel.getByLabel('Familienbeitrag').selectOption({ label: 'Familienbeitrag Auswertung' })
  await memberRow('Ada Lovelace').getByRole('link', { name: 'Ada Lovelace' }).click()
  await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
})
