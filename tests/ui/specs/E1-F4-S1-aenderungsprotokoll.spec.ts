// Story: E1 Vereinsbetrieb und Administration/F4 Sicherheit und Datenhistorie/S1 Änderungsprotokoll.md
// Gruppe „Protokoll filtern und unveränderbar anzeigen“: AK 3, 4
// Nicht über die UI prüfbar: AK 1, 2, 5 (Persistenz und Organisationsgrenze).
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Änderungsprotokoll', () => {
/**
 * Deckt ab:
 * - AK 3: Administrierende können Protokolleinträge nach Zeitraum und Objektart filtern.
 * - AK 4: Ein Änderungsprotokolleintrag kann über die Oberfläche nicht verändert oder gelöscht werden.
 */
test('Protokoll nach Objektart und Aktion filtern', async ({ page }) => {
  await new MembersListPage(page).signIn()
  expect((await page.request.post('/api/groups', { data: { name: 'Protokollgruppe' } })).ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Änderungsprotokoll', exact: true }).click()
  await page.getByLabel('Objektart').fill('Group')
  await page.getByLabel('Aktion').fill('GroupCreated')
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Berlin' }).format(new Date())
  await page.getByLabel('Von').fill(today)
  await page.getByLabel('Bis').fill(today)
  await page.getByRole('button', { name: 'Filter anwenden' }).click()
  const row = page.getByRole('row', { name: /GroupCreated/ })
  await expect(row).toBeVisible()
  await expect(row.getByRole('button')).toHaveCount(0)
})
})
