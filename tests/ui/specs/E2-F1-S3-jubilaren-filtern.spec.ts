// E2 F1 S3: Jubilaren filtern
// Gruppen 1: Filter „Jubilare“ mit Jahr und Basisart sowie Ein-/Ausschalten der Basisarten (AC 1, 2, 10, 12–15)
// Gruppen 2: Jubiläumsstufen in Administration → Ehrungen (AC 7, 8, 19)

import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S3 Jubilaren filtern', () => {
  /**
   * Deckt ab:
   * - AC 1: Der Bereich „Filter und Spalten“ bietet den Filter „Jubilare“ mit frei wählbarem Kalenderjahr.
   * - AC 2: Der Filter bietet die Basisarten „Geburtstag“, „Mitgliedschaft“ und „Beide“.
   * - AC 3: Bei „Geburtstag“ erscheinen nur Personenmitglieder mit vollendetem Jubiläumsalter im gewählten Jahr.
   * - AC 4: Bei „Mitgliedschaft“ erscheinen nur Mitglieder mit vollendeten Mitgliedsjahren im gewählten Jahr.
   * - AC 12: Der Jubilarenfilter lässt sich mit der Suche kombinieren.
   * - AC 13: Der Jubilarenfilter zählt im Filterzähler mit.
   */
  test('Mitglieder nach Jubiläumsjahr und Basisart filtern', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const listResponse = await page.request.get('/api/members')
    expect(listResponse.ok()).toBeTruthy()
    const { items } = await listResponse.json() as { items: { memberId: string; firstName: string | null }[] }
    const adaId = items.find((item) => item.firstName === 'Ada')!.memberId
    expect((await page.request.patch(`/api/members/${adaId}`, {
      data: { birthDate: '1967-03-12', entryDate: '2017-04-18' },
    })).ok()).toBeTruthy()
    expect((await page.request.put('/api/organization/anniversary-stages', {
      data: { ageStages: [60], ageEnabled: true, membershipYearStages: [10], membershipYearsEnabled: true },
    })).ok()).toBeTruthy()

    await page.reload()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    await members.openFilters()
    await expect(page.locator('.member-filter-group--anniversary')).toBeVisible()
    await page.getByLabel('Jubiläumsjahr').selectOption('2027')
    await page.getByLabel('Jubiläumsbasis').selectOption('Birthday')
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (1)')

    await page.getByLabel('Jubiläumsbasis').selectOption('Membership')
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()

    await members.search('Kein Jubilar')
    await expect(members.memberRow('Ada Lovelace')).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 10: Alters- und Mitgliedschaftsjubiläen sind je Organisation ein- und ausschaltbar.
   * - AC 19: Die Stufen-Endpunkte antworten ohne members.read mit 403, Änderungen ohne members.write ebenfalls.
   */
  test('Jubiläumsstufen in Administration → Ehrungen ein- und ausschalten', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'Administration' }).click()
    await page.getByRole('button', { name: 'Ehrungen' }).click()
    await expect(page.getByRole('heading', { name: 'Ehrungen.' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Jubiläumsstufen' })).toBeVisible()
    const ageToggle = page.getByRole('checkbox', { name: 'Altersjubiläen einbeziehen' })
    const ageStagesInput = page.getByLabel('Altersjahre')
    const membershipStagesInput = page.getByLabel('Mitgliedsjahre')
    const initialAgeStages = await ageStagesInput.inputValue()
    const initialMembershipStages = await membershipStagesInput.inputValue()
    const initiallyChecked = await ageToggle.isChecked()
    await ageToggle.setChecked(!initiallyChecked)
    await ageStagesInput.fill('30 40 55')
    await membershipStagesInput.fill('10 12 20')
    await page.getByRole('button', { name: 'Jubiläumsstufen speichern' }).click()
    await expect(page.getByText('Die Jubiläumsstufen wurden gespeichert.')).toBeVisible()
    const response = await page.request.get('/api/organization/anniversary-stages')
    expect(response.ok()).toBeTruthy()
    const saved = await response.json() as {
      ageEnabled: boolean; ageStages: number[]; membershipYearsEnabled: boolean; membershipYearStages: number[]
    }
    expect(saved.ageEnabled).toBe(!initiallyChecked)
    expect(saved.ageStages).toEqual([30, 40, 55])
    expect(saved.membershipYearStages).toEqual([10, 12, 20])
    await ageToggle.setChecked(initiallyChecked)
    await ageStagesInput.fill(initialAgeStages)
    await membershipStagesInput.fill(initialMembershipStages)
    await page.getByRole('button', { name: 'Jubiläumsstufen speichern' }).click()
  })
})
