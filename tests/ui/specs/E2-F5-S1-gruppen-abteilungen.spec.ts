import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Gruppen und Abteilungen im Hauptbereich', () => {
  /** Prüft Menüeintrag, Gruppenübersicht mit Mitgliederzahl sowie die filterbare Mitgliederliste ohne Zuordnungsformular. */
  test('Gruppenübersicht mit Mitgliederzahl und Spaltenfiltern', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('navigation', { name: 'Hauptnavigation' })
      .getByRole('button', { name: 'Gruppen/Abteilungen', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Gruppen/Abteilungen.' })).toBeVisible()
    const mainRow = page.getByRole('row', { name: /Hauptverein/ })
    await expect(mainRow).toContainText('2')
    await mainRow.getByRole('button', { name: 'Mitglieder anzeigen' }).click()
    await expect(page.getByRole('heading', { name: 'Mitglieder: Hauptverein' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Mitglied zuordnen', exact: true })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Zuordnung entfernen' })).toHaveCount(0)

    await page.getByLabel('Name filtern').fill('Ada')
    await expect(page.getByRole('row', { name: /Ada Lovelace/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Grace Hopper/ })).toHaveCount(0)
    await page.getByLabel('Name filtern').fill('')
    await page.getByLabel('Status filtern').selectOption('Aktiv')
    await expect(page.getByRole('row', { name: /Ada Lovelace/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Grace Hopper/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Analytical Engines GmbH/ })).toHaveCount(0)
    await page.getByLabel('Name filtern').fill('Ada')
    await page.getByLabel('Status filtern').selectOption('Beendet')
    await expect(page.getByText('Keine Mitglieder für die Filter gefunden.')).toBeVisible()
    await page.getByLabel('Name filtern').fill('')
    await page.getByLabel('Status filtern').selectOption('')

    await page.getByRole('row', { name: /Ada Lovelace/ }).getByRole('button', { name: 'Ada Lovelace' }).click()
    await expect(page.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
  })
})
