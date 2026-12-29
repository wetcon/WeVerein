// E2 F6 S3: Gruppenzugehörigkeiten historisch erhalten
// Gruppe 1: Reguläres Beenden und getrennte Korrektur in der Gruppenverwaltung (AK 8, 9)

import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { GroupsAdminPage } from '../pages/GroupsAdminPage'

test.describe('S3 Gruppenzugehörigkeiten historisch erhalten', () => {
  /**
   * Prüft, dass im Zuordnungsdialog neben dem Entfernen die Aktion Beenden mit Datum angeboten wird.
   */
  test('Zuordnung beenden und entfernen sind getrennte Aktionen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const group = await page.request.post('/api/groups', { data: { name: 'Turnen' } })
    expect(group.ok()).toBeTruthy()
    const groupId = (await group.json() as { groupId: string }).groupId
    const assigned = await page.request.post(`/api/groups/${groupId}/members`, {
      data: { personType: 'Member', personId: '10000000-0000-0000-0000-000000000003', validFrom: '2020-01-01' },
    })
    expect(assigned.ok()).toBeTruthy()

    await page.getByRole('button', { name: 'Administration' }).click()
    await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
    await new GroupsAdminPage(page).card('Turnen').getByRole('button', { name: /Zuordnungen/ }).click()
    const row = page.getByRole('row', { name: /Ada Lovelace/ })
    await expect(row.getByRole('button', { name: 'Beenden' })).toBeVisible()
    await expect(row.getByRole('button', { name: 'Zuordnung entfernen' })).toBeVisible()
    await row.getByRole('button', { name: 'Beenden' }).click()
    const dialog = page.getByRole('dialog', { name: 'Gruppenzuordnung beenden' })
    await expect(dialog).toBeVisible()
    await dialog.getByLabel('Enddatum').fill('2024-06-30')
    await dialog.getByRole('button', { name: 'Zuordnung beenden' }).click()
    await expect(page.getByRole('row', { name: /Ada Lovelace/ })).toContainText('bis 2024-06-30')
  })
})
