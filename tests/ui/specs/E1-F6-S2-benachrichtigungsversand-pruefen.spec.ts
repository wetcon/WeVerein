// Story: E1 Vereinsbetrieb und Administration/F6 Sicherheits- und Benachrichtigungsprotokolle/S2 Benachrichtigungsversand prüfen.md
// Gruppe „Zustellfehler filtern und Vorgang öffnen“: AK 2, 3, 4, 5
// Nicht über die UI prüfbar: AK 1 (Persistenz).
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S2 Benachrichtigungsversand prüfen', () => {
/**
 * Deckt ab:
 * - AK 2: Administrierende können Benachrichtigungen nach Kanal, Status und Zeitraum filtern.
 * - AK 3: Ein Protokolleintrag enthält einen Link zum verknüpften Vorgang, wenn dieser noch vorhanden und zugänglich ist.
 * - AK 4: Das Backend zeigt einen Zustellfehler als Fehlerstatus und nicht als erfolgreiche Benachrichtigung an.
 * - AK 5: Das Protokoll ist schreibgeschützt.
 */
test('Zustellfehler filtern und verknüpftes Mitglied öffnen', async ({ page }) => {
  await new MembersListPage(page).signIn()
  const memberId = '10000000-0000-0000-0000-000000000003'
  const response = await page.request.post('/api/notification-logs', { data: {
    recipientId: memberId, channel: 'Email', status: 'Failed', relatedEntityType: 'Member', relatedEntityId: memberId,
  } })
  expect(response.ok()).toBeTruthy()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
  await page.getByLabel('Kanal').selectOption('Email')
  await page.getByLabel('Status').selectOption('Failed')
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Berlin' }).format(new Date())
  await page.getByLabel('Von').fill(today)
  await page.getByLabel('Bis').fill(today)
  await page.getByRole('button', { name: 'Filter anwenden' }).click()
  const row = page.getByRole('row', { name: /Fehlgeschlagen/ })
  await expect(row).toBeVisible()
  await expect(row.getByRole('button')).toHaveCount(1)
  await row.getByRole('button', { name: 'Mitglied öffnen' }).click()
  await expect(page.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
})
})
