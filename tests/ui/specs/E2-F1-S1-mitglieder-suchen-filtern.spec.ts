import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Mitglieder suchen und filtern', () => {
  /**
   * Deckt ab:
   * - AC 1: Die Suche berücksichtigt die aktuell sichtbaren Tabellenspalten.
   * - AC 2: Administrierende können die Liste nach Mitgliedschaftsstatus filtern.
   * - AC 3: Administrierende können die Liste nach mehreren unterstützten Feldwerten filtern.
   * - AC 6: Das Backend wendet alle Filter zusätzlich zur Anzeige serverseitig auf den Vereinsdatenbestand an.
   */
  test('Mitglieder in sichtbaren Spalten suchen und mehrere Filter kombinieren', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Vorname' }).uncheck()
    await page.getByRole('checkbox', { name: 'E-Mail' }).uncheck()
    await members.search('Ada')
    await expect(members.memberRow('Ada')).toHaveCount(0)

    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Vorname' }).check()
    await members.search('Ada')
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()

    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Aktiv' }).check()
    await page.getByRole('checkbox', { name: 'Ausgetreten' }).check()
    await page.getByRole('checkbox', { name: 'Person' }).check()
    await members.search('')
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 27: Der Filterbereich bietet ein Auswahlfeld „Gruppe“ mit „Alle Gruppen“ und allen nicht gelöschten Gruppen.
   * - AC 28: Gruppen erscheinen wie in der Gruppenübersicht sortiert; inaktive Gruppen bleiben wählbar.
   * - AC 29: Bei gewählter Gruppe erscheinen nur Mitglieder mit gültiger Zuordnung zu genau dieser Gruppe.
   * - AC 31: Gruppenfilter kombinierbar mit Status und in „Austritte“ zusammen mit festem Status „Ausgetreten“.
   * - AC 32: Gruppenfilter zählt im Filterzähler mit.
   */
  test('Mitglieder nach Gruppe filtern und mit Status kombinieren', async ({ page }) => {
    test.setTimeout(60000)
    const members = new MembersListPage(page)
    await members.signIn()
    const listResponse = await page.request.get('/api/members')
    expect(listResponse.ok()).toBeTruthy()
    const { items } = await listResponse.json() as {
      items: { memberId: string; firstName: string | null; companyName: string | null }[]
    }
    const adaId = items.find((item) => item.firstName === 'Ada')!.memberId
    const formerId = items.find((item) => item.companyName === 'Analytical Engines GmbH')!.memberId
    const groupResponse = await page.request.post('/api/groups', { data: { name: 'Tennis' } })
    expect(groupResponse.ok()).toBeTruthy()
    const tennis = await groupResponse.json() as { groupId: string }
    expect((await page.request.post('/api/groups', { data: { name: 'Archiv', isActive: false } })).ok()).toBeTruthy()
    for (const memberId of [adaId, formerId]) {
      expect((await page.request.post(`/api/member-groups/${tennis.groupId}/members`, { data: { memberId } })).ok()).toBeTruthy()
    }

    await page.reload()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    await members.openFilters()
    await expect(page.getByRole('combobox', { name: 'Gruppe' }).locator('option'))
      .toHaveText(['Alle Gruppen', 'Hauptverein', 'Archiv', 'Tennis'])
    await page.getByLabel('Ada Lovelace auswählen').check()
    await expect(page.getByRole('status')).toContainText('1 Mitglieder ausgewählt')
    await page.getByLabel('Gruppe', { exact: true }).selectOption({ label: 'Tennis' })
    await expect(page.locator('.member-selection-bar')).toHaveCount(0)
    await members.closeFilters()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toHaveCount(0)
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (1)')

    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Person' }).check()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toHaveCount(0)
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (2)')

    await page.getByRole('checkbox', { name: 'Person' }).uncheck()
    await members.closeFilters()
    await page.getByRole('button', { name: 'Austritte' }).click()
    await expect(page.getByRole('heading', { name: 'Austritte.' })).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toBeVisible()
    await expect(members.memberRow('Ada Lovelace')).toHaveCount(0)
    await expect(members.memberRow('Grace Hopper')).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 35: Der Filterbereich bietet die Mehrfachauswahl „Ehrungen“ mit allen Katalog-Ehrungen, inklusive deaktivierter.
   * - AC 36: Bei mehreren gewählten Ehrungen erscheinen Mitglieder mit mindestens einer gewählten Ehrung.
   * - AC 38: Der Ehrungsfilter lässt sich mit Status kombinieren.
   * - AC 39: Der Ehrungsfilter zählt im Filterzähler mit.
   */
  test('Mitglieder nach mehreren Ehrungen filtern und mit Status kombinieren', async ({ page }) => {
    test.setTimeout(60000)
    const members = new MembersListPage(page)
    await members.signIn()
    const listResponse = await page.request.get('/api/members')
    expect(listResponse.ok()).toBeTruthy()
    const { items } = await listResponse.json() as {
      items: { memberId: string; firstName: string | null; companyName: string | null }[]
    }
    const adaId = items.find((item) => item.firstName === 'Ada')!.memberId
    const graceId = items.find((item) => item.firstName === 'Grace')!.memberId
    const companyId = items.find((item) => item.companyName === 'Analytical Engines GmbH')!.memberId
    const honorAResponse = await page.request.post('/api/honors', {
      data: { name: 'Ehrenmitglied', feeExemptionScope: 'None', isActive: true },
    })
    expect(honorAResponse.ok()).toBeTruthy()
    const honorA = await honorAResponse.json() as { honorId: string }
    const honorBResponse = await page.request.post('/api/honors', {
      data: { name: 'Ehrennadel', feeExemptionScope: 'None', isActive: true },
    })
    expect(honorBResponse.ok()).toBeTruthy()
    const honorB = await honorBResponse.json() as { honorId: string }
    const inactiveResponse = await page.request.post('/api/honors', {
      data: { name: 'Ehrenadel', feeExemptionScope: 'None', isActive: false },
    })
    expect(inactiveResponse.ok()).toBeTruthy()
    expect((await page.request.put(`/api/members/${adaId}/honors`, {
      data: { honors: [{ honorId: honorA.honorId, awardedAt: null, comment: null }] },
    })).ok()).toBeTruthy()
    expect((await page.request.put(`/api/members/${graceId}/honors`, {
      data: { honors: [{ honorId: honorB.honorId, awardedAt: null, comment: null }] },
    })).ok()).toBeTruthy()
    expect((await page.request.put(`/api/members/${companyId}/honors`, {
      data: { honors: [{ honorId: honorA.honorId, awardedAt: null, comment: null }, { honorId: honorB.honorId, awardedAt: null, comment: null }] },
    })).ok()).toBeTruthy()

    await page.reload()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    await members.openFilters()
    await expect(page.getByRole('checkbox', { name: 'Ehrenadel (deaktiviert)' })).toBeVisible()
    await page.getByLabel('Ada Lovelace auswählen').check()
    await expect(page.locator('.member-selection-bar')).toHaveCount(1)
    await page.getByRole('checkbox', { name: 'Ehrenmitglied', exact: true }).check()
    await expect(page.locator('.member-selection-bar')).toHaveCount(0)
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (1)')
    await members.closeFilters()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toHaveCount(0)

    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Ehrennadel', exact: true }).check()
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (2)')
    await members.closeFilters()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toBeVisible()

    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Ausgetreten' }).check()
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (3)')
    await members.closeFilters()
    await expect(members.memberRow('Analytical Engines GmbH')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toHaveCount(0)
    await expect(members.memberRow('Ada Lovelace')).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 4: Administrierende können die Ergebnisliste nach einer sichtbaren Spalte auf- oder absteigend sortieren.
   * - AC 5: Die Auswahl sichtbarer Spalten und die Seitengröße werden je Administrationskonto gespeichert.
   */
  test('Sortierung, sichtbare Spalten und Seitengröße bleiben gespeichert', async ({ page }) => {
    test.setTimeout(60000)
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openFilters()
    await page.getByRole('checkbox', { name: 'Person' }).check()
    await members.closeFilters()
    await expect(members.memberRow('Analytical Engines GmbH')).toHaveCount(0)
    await page.getByRole('button', { name: 'Nachname' }).click()
    await expect(members.memberRow('Ada Lovelace')).toHaveAttribute('aria-rowindex', '2')
    await expect(members.memberRow('Grace Hopper')).toHaveAttribute('aria-rowindex', '3')

    await members.openFilters()
    await expect(page.getByRole('checkbox', { name: 'Verein / Firma' })).toHaveCount(0)
    await page.getByRole('checkbox', { name: 'Status' }).uncheck()
    await members.closeFilters()
    const saved = page.waitForResponse((response) =>
      response.url().endsWith('/api/members/table-preference') &&
      response.request().method() === 'PUT' &&
      response.request().postDataJSON().pageSize === 10 &&
      response.ok())
    await page.getByLabel('Seitengröße').selectOption('10')
    expect(await (await saved).json()).toMatchObject({ pageSize: 10 })
    await page.reload()
    await expect(page.getByLabel('Seitengröße')).toHaveValue('10')
    await members.openFilters()
    await expect(page.getByRole('checkbox', { name: 'Status' })).not.toBeChecked()
    await expect(page.getByRole('columnheader', { name: /Verein \/ Firma/ })).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 9: „Filter und Spalten“ öffnet einen gemeinsamen, aufklappbaren Bereich mit Filteroptionen und Spaltenauswahl.
   * - AC 10: Bei geschlossenem Bereich zeigt die Schaltfläche die Anzahl der aktiv gefilterten Felder und fasst die aktiven Filter zusammen.
   * - AC 11: Der geöffnete Bereich gruppiert die Filter nebeneinander und zeigt die Spaltenauswahl in einem eigenen Abschnitt.
   * - AC 42: Die Mitgliederliste bietet die Aktion „BLSV-Bestandserhebung“ nicht mehr an.
   */
  test('Filter und Spalten im gemeinsamen Bereich bedienen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await expect(page.getByRole('button', { name: 'BLSV-Bestandserhebung' })).toHaveCount(0)
    await expect(page.locator('.member-filter-panel__body')).toHaveCount(0)

    await members.openFilters()
    await expect(page.locator('.member-filter-panel__body')).toBeVisible()
    await page.getByRole('checkbox', { name: 'Person' }).check()
    await members.closeFilters()
    await expect(page.locator('.member-filter-panel__body')).toHaveCount(0)
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Filter und Spalten (1)')
    await expect(page.locator('.member-filter-panel__summary')).toContainText('Typ: Person')
  })

  /**
   * Deckt ab:
   * - AC 7: Das Menüangebot der Mitgliederverwaltung ist für Konten ohne Leseberechtigung nicht sichtbar.
   */
  test('Mitgliederbereich ist ohne Leserecht nicht zugänglich', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('noaccess@example.invalid', 'Kein Zugriff.')
    await expect(page.getByRole('button', { name: 'Mitglieder', exact: true })).toHaveCount(0)
    await expect(page.getByRole('alert')).toContainText('keine Leseberechtigung')
  })
})
