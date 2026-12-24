// Story: E3 Adressen und Kommunikation/F1 Adressbuch/S1 Kontakte verwalten.md
// Gruppe „Kontakte filtern“: AK 4.
// Gruppe „Verknüpftes Mitglied öffnen“: AK 5.
// Gruppe „Kontakt anlegen und bearbeiten“: AK 6.
// Nicht über die UI prüfbar: AK 1, 2, 3 (Speicherung und serverseitige Validierung).
import { expect, test } from '../fixtures/test'
import { ContactsPage } from '../pages/ContactsPage'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Kontakte verwalten', () => {
  /**
   * Deckt ab:
   * - AK 4: Administrierende können Kontakte nach Name, Kontaktart und E-Mail-Adresse filtern.
   */
  test('Kontakte nach Name, Art und E-Mail filtern', async ({ page }) => {
    await new MembersListPage(page).signIn()
    for (const data of [
      { contactType: 'Company', companyName: 'Testfirma', email: 'info@example.invalid' },
      { contactType: 'Person', firstName: 'Alex', lastName: 'Testfirma', email: 'alex@example.invalid' },
    ]) expect((await page.request.post('/api/contacts', { data })).ok()).toBeTruthy()
    const contacts = new ContactsPage(page)
    await contacts.open()
    await contacts.filter('Testfirma', 'Company', 'info@')
    await expect(page.getByRole('row', { name: /Testfirma.*Firma.*info@example.invalid/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Alex/ })).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AK 5: Ein mit einem Mitglied verknüpfter Kontakt zeigt den zugehörigen Mitgliedsdatensatz an.
   */
  test('Verknüpftes Mitglied öffnen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const result = await page.request.post('/api/contacts', { data: {
      contactType: 'Person', firstName: 'Ada', lastName: 'Lovelace',
      memberId: '10000000-0000-0000-0000-000000000003',
    } })
    expect(result.ok()).toBeTruthy()
    await new ContactsPage(page).open()
    await page.getByRole('row', { name: /Ada Lovelace/ }).getByRole('button', { name: 'Mitglied öffnen' }).click()
    await expect(page.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 6: Administrierende mit Schreibberechtigung können Kontakte anlegen und bearbeiten.
   */
  test('Kontakt anlegen und bearbeiten', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await new ContactsPage(page).open()
    await page.getByRole('button', { name: 'Kontakt anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Kontaktart').selectOption('Company')
    await dialog.getByLabel('Firmenname').fill('Testfirma')
    await dialog.getByLabel('E-Mail').fill('kontakt@example.invalid')
    await dialog.getByRole('button', { name: 'Kontakt speichern' }).click()
    const row = page.getByRole('row', { name: /Testfirma/ })
    await expect(row).toContainText('kontakt@example.invalid')
    await row.getByRole('button', { name: 'Bearbeiten' }).click()
    await dialog.getByLabel('Firmenname').fill('Neue Testfirma')
    await dialog.getByRole('button', { name: 'Kontakt speichern' }).click()
    await expect(page.getByRole('row', { name: /Neue Testfirma/ })).toBeVisible()
  })
})
