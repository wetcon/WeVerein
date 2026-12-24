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
    await page.getByText('Spalten', { exact: true }).click()
    await page.getByRole('checkbox', { name: 'Vorname' }).uncheck()
    await page.getByRole('checkbox', { name: 'E-Mail' }).uncheck()
    await members.search('Ada')
    await expect(members.memberRow('Ada')).toHaveCount(0)

    await page.getByRole('checkbox', { name: 'Vorname' }).check()
    await members.search('Ada')
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()

    await page.getByText('Filter', { exact: false }).first().click()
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
   * - AC 4: Administrierende können die Ergebnisliste nach einer sichtbaren Spalte auf- oder absteigend sortieren.
   * - AC 5: Die Auswahl sichtbarer Spalten und die Seitengröße werden je Administrationskonto gespeichert.
   */
  test('Sortierung, sichtbare Spalten und Seitengröße bleiben gespeichert', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByText('Filter', { exact: false }).first().click()
    await page.getByRole('checkbox', { name: 'Person' }).check()
    await expect(members.memberRow('Analytical Engines GmbH')).toHaveCount(0)
    await page.getByRole('button', { name: 'Nachname' }).click()
    await expect(members.memberRow('Ada Lovelace')).toHaveAttribute('aria-rowindex', '2')
    await expect(members.memberRow('Grace Hopper')).toHaveAttribute('aria-rowindex', '3')

    await page.getByText('Spalten', { exact: true }).click()
    await expect(page.getByRole('checkbox', { name: 'Verein / Firma' })).toHaveCount(0)
    await page.getByRole('checkbox', { name: 'Status' }).uncheck()
    const saved = page.waitForResponse((response) =>
      response.url().endsWith('/api/members/table-preference') &&
      response.request().method() === 'PUT' &&
      response.request().postDataJSON().pageSize === 10 &&
      response.ok())
    await page.getByLabel('Seitengröße').selectOption('10')
    expect(await (await saved).json()).toMatchObject({ pageSize: 10 })
    await page.reload()
    await expect(page.getByLabel('Seitengröße')).toHaveValue('10')
    await page.getByText('Spalten', { exact: true }).click()
    await expect(page.getByRole('checkbox', { name: 'Status' })).not.toBeChecked()
    await expect(page.getByRole('columnheader', { name: /Verein \/ Firma/ })).toHaveCount(0)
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
