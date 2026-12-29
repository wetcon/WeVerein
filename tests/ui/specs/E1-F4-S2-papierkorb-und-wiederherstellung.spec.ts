// Story: E1 Vereinsbetrieb und Administration/F4 Sicherheit und Datenhistorie/S2 Papierkorb und Wiederherstellung.md
// Gruppe „Gruppe wiederherstellen“: AK 1, 2, 3; Gruppe „Löschung bestätigen“: AK 5.
// Nicht über die UI prüfbar: AK 4 (serverseitiger Konflikt; Backend-Test).
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

import { GroupsAdminPage } from '../pages/GroupsAdminPage'

test.describe('S2 Papierkorb und Wiederherstellung', () => {
/**
 * Deckt ab:
 * - AK 1: Ein in den Papierkorb verschobener Datensatz ist in der normalen Modulliste nicht sichtbar.
 * - AK 2: Der Papierkorb zeigt Datensatzart, Löschzeitpunkt und löschendes Administrationskonto an.
 * - AK 3: Das Backend stellt einen wiederhergestellten Datensatz mit seinen noch gültigen Verknüpfungen wieder her.
 */
test('Gruppe im Papierkorb bestätigen und wiederherstellen', async ({ page }) => {
  await new MembersListPage(page).signIn()
  const created = await page.request.post('/api/groups', { data: { name: 'Archivgruppe' } })
  expect(created.ok()).toBeTruthy()
  const group: { groupId: string } = await created.json()
  expect((await page.request.post(`/api/groups/${group.groupId}/administrators`, { data: {
    personType: 'Administrator', personId: '10000000-0000-0000-0000-000000000002',
  } })).ok()).toBeTruthy()
  expect((await page.request.delete(`/api/recycle-bin/Group/${group.groupId}`, { data: { confirmed: true } })).ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  const groups = new GroupsAdminPage(page)
  await expect(groups.card('Archivgruppe')).toHaveCount(0)
  await page.getByRole('button', { name: 'Papierkorb', exact: true }).click()
  const row = page.getByRole('row', { name: new RegExp(group.groupId, 'i') })
  await expect(row).toContainText('admin@example.invalid')
  await expect(row).toContainText('Gruppe')
  await expect(row).toContainText(/\d{2}\.\d{2}\.\d{2}/)
  await row.getByRole('button', { name: 'Wiederherstellen' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Wiederherstellung bestätigen' }).click()
  await expect(page.getByRole('status')).toContainText('wiederhergestellt')
  await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
  const restoredGroup = groups.card('Archivgruppe')
  await expect(restoredGroup).toBeVisible()
  await restoredGroup.getByRole('button', { name: /Zuordnungen/ }).click()
  await expect(page.getByRole('row', { name: /admin@example.invalid/ })).toBeVisible()
})

/** Deckt ab: AK 5: Eine endgültige Löschung wird erst nach einer ausdrücklichen Bestätigung ausgeführt. */
test('Endgültiges Löschen benötigt Bestätigung', async ({ page }) => {
  await new MembersListPage(page).signIn()
  const created = await page.request.post('/api/groups', { data: { name: 'Löschgruppe' } })
  const group: { groupId: string } = await created.json()
  expect((await page.request.delete(`/api/recycle-bin/Group/${group.groupId}`, { data: { confirmed: true } })).ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Papierkorb', exact: true }).click()
  const row = page.getByRole('row', { name: new RegExp(group.groupId, 'i') })
  await row.getByRole('button', { name: 'Endgültig löschen' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Abbrechen' }).click()
  await expect(row).toBeVisible()
  await row.getByRole('button', { name: 'Endgültig löschen' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Löschung bestätigen' }).click()
  await expect(row).toHaveCount(0)
})
})
