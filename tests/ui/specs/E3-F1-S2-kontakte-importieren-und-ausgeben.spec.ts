// Story: E3 Adressen und Kommunikation/F1 Adressbuch/S2 Kontakte importieren und ausgeben.md
// Gruppe „Gefilterte Kontakte exportieren“: AK 1.
// Gruppe „Exportfehler anzeigen“: AK 3.
// Nicht über die UI prüfbar: AK 2 (serverseitige Feldberechtigungen).
import { expect, test } from '../fixtures/test'
import { ContactsPage } from '../pages/ContactsPage'
import { MembersListPage } from '../pages/MembersListPage'
import { readFile } from 'node:fs/promises'

test.describe('S2 Kontakte importieren und ausgeben', () => {
  /**
   * Deckt ab:
   * - AK 1: Der Export berücksichtigt die aktuelle Filterung des Adressbuchs.
   */
  test('Gefilterte Kontakte exportieren', async ({ page }) => {
    await new MembersListPage(page).signIn()
    for (const companyName of ['Filterfirma', 'Andere Firma']) {
      expect((await page.request.post('/api/contacts', { data: { contactType: 'Company', companyName } })).ok()).toBeTruthy()
    }
    const contacts = new ContactsPage(page)
    await contacts.open()
    await contacts.filter('Filterfirma', 'Company', '')
    const downloadPromise = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Kontakte exportieren' }).click()
    const download = await downloadPromise
    const path = await download.path()
    expect(path).not.toBeNull()
    const csv = await readFile(path!, 'utf8')
    expect(csv).toContain('Filterfirma')
    expect(csv).not.toContain('Andere Firma')
  })

  /**
   * Deckt ab:
   * - AK 3: Ein fehlgeschlagener Export wird mit einer verständlichen Fehlermeldung angezeigt.
   */
  test('Exportfehler anzeigen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await new ContactsPage(page).open()
    await page.route('**/api/contacts/export**', (route) => route.fulfill({ status: 500, body: 'Fehler' }))
    await page.getByRole('button', { name: 'Kontakte exportieren' }).click()
    await expect(page.getByRole('alert')).toContainText('fehlgeschlagen')
  })
})
