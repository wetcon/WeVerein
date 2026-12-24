// Story: E1 Vereinsbetrieb und Administration/F6 Sicherheits- und Benachrichtigungsprotokolle/S3 Daten prüfen und korrigieren.md
// Gruppe „Doppelte E-Mail korrigieren“: AK 1, 3, 6.
// Nicht über die UI prüfbar: AK 2, 4, 5 (Persistenz, Aktualitätsprüfung und Audit).
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S3 Daten prüfen und korrigieren', () => {
/**
 * Deckt ab:
 * - AK 1: Jede Prüffeststellung benennt die betroffene Datensatzart und den betroffenen Datensatz.
 * - AK 3: Eine vorgeschlagene Korrektur verändert keinen Datensatz vor der ausdrücklichen Bestätigung.
 * - AK 6: Bei einer doppelten E-Mail-Adresse kann die Adresse eines Mitglieds nach Bestätigung geändert werden, ohne Mitglieder zusammenzuführen.
 */
test('Doppelte E-Mail nach Prüfung und Bestätigung korrigieren', async ({ page }) => {
  await new MembersListPage(page).signIn()
  const memberId = '10000000-0000-0000-0000-000000000009'
  expect((await page.request.patch(`/api/members/${memberId}`, { data: { primaryEmail: 'ada@example.invalid' } })).ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Datenqualität', exact: true }).click()
  const row = page.getByRole('row', { name: /Grace Hopper.*Doppelte E-Mail/ })
  await expect(row).toBeVisible()
  await expect(row).toContainText('Mitglied')
  await row.getByRole('button', { name: 'E-Mail korrigieren' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toContainText('Beide Mitgliedsdatensätze bleiben erhalten.')
  await dialog.getByLabel('Neue E-Mail-Adresse').fill('grace-new@example.invalid')
  await dialog.getByRole('button', { name: 'Abbrechen' }).click()
  await expect(row).toContainText('ada@example.invalid')
  await row.getByRole('button', { name: 'E-Mail korrigieren' }).click()
  await dialog.getByLabel('Neue E-Mail-Adresse').fill('grace-new@example.invalid')
  await dialog.getByRole('button', { name: 'Korrektur bestätigen' }).click()
  await expect(page.getByRole('status')).toContainText('korrigiert')
  await expect(page.getByRole('row', { name: /Gelöst/ })).toBeVisible()
})

test('Korrektur bleibt ohne Schreibrecht gesperrt', async ({ page }) => {
  await new MembersListPage(page).signIn('reader@example.invalid')
  const memberId = '10000000-0000-0000-0000-000000000009'
  const response = await page.request.post('/api/data-quality/correct-duplicate-email', { data: {
    memberId, expectedEmail: 'grace@example.invalid', newEmail: 'other@example.invalid', confirmed: true,
  } })
  expect(response.status()).toBe(403)
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Datenqualität', exact: true }).click()
  await expect(page.getByRole('button', { name: 'E-Mail korrigieren' })).toHaveCount(0)
})
})
