// Story: E1 Vereinsbetrieb und Administration/F6 Sicherheits- und Benachrichtigungsprotokolle/S1 Anmeldeereignisse prüfen.md
// Gruppe „Anmeldeereignisse filtern und anzeigen“: AK 2, 4, 5
// Nicht über die UI prüfbar: AK 1, 3 (Persistenz und Organisationsgrenze).
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

test.describe('S1 Anmeldeereignisse prüfen', () => {
/**
 * Deckt ab:
 * - AK 2: Administrierende können Anmeldeeinträge nach Zeitraum und Ergebnis filtern.
 * - AK 4: Ein Anmeldeeintrag kann über die Oberfläche nicht geändert oder gelöscht werden.
 * - AK 5: Eine fehlende IP- oder Geräteinformation verhindert nicht die Anzeige des Anmeldeeintrags.
 */
test('Anmeldeereignisse nach Ergebnis filtern', async ({ page }) => {
  await new MembersListPage(page).signIn()
  await page.request.post('/api/auth/login', { data: { email: 'admin@example.invalid', password: 'wrong', rememberMe: false } })
  await page.route('**/api/login-entries**', async (route) => {
    const response = await route.fetch()
    const body: { items: { ipAddress: string | null; device: string | null }[] } = await response.json()
    for (const item of body.items) { item.ipAddress = null; item.device = null }
    await route.fulfill({ response, json: body })
  })
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Anmeldeprotokoll', exact: true }).click()
  await page.getByLabel('Ergebnis').selectOption('Failed')
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Berlin' }).format(new Date())
  await page.getByLabel('Von').fill(today)
  await page.getByLabel('Bis').fill(today)
  await page.getByRole('button', { name: 'Filter anwenden' }).click()
  const row = page.getByRole('row', { name: /admin@example.invalid.*Fehlgeschlagen/ })
  await expect(row).toBeVisible()
  await expect(row.getByText('Nicht verfügbar')).toHaveCount(2)
  await expect(row.getByRole('button')).toHaveCount(0)
})

/** Prüft Trennung der Tabs, Mitgliedereinträge, Tastaturbedienung und beibehaltene Filter. */
test('Anmeldungen im Mitgliederbereich in eigenem Tab anzeigen', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const member = await openMemberPortal(browser, page, 'ada@example.invalid')
  await member.page.request.post('/api/member-access/login', { data: { email: 'ada@example.invalid', password: 'FalschesPasswort1!' } })
  await member.context.close()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Anmeldeprotokoll', exact: true }).click()
  const administrationTab = page.getByRole('tab', { name: 'Vereinsverwaltung' })
  await expect(administrationTab).toHaveAttribute('aria-selected', 'true')
  const panel = page.getByRole('tabpanel')
  await expect(panel.getByRole('row', { name: /admin@example\.invalid/ }).first()).toBeVisible()
  await expect(panel).not.toContainText('ada@example.invalid')

  await administrationTab.press('ArrowRight')
  await expect(page.getByRole('tab', { name: 'Mitgliederbereich' })).toBeFocused()
  await expect(panel.getByRole('row', { name: /ada@example\.invalid.*Erfolgreich/ })).toHaveCount(1)
  await expect(panel.getByRole('row', { name: /ada@example\.invalid.*Fehlgeschlagen/ })).toHaveCount(1)
  await expect(panel).not.toContainText('admin@example.invalid')
  await page.getByLabel('Ergebnis').selectOption('Failed')
  await page.getByRole('button', { name: 'Filter anwenden' }).click()
  await expect(panel).toContainText('1 Einträge')
  await administrationTab.click()
  await expect(panel).toContainText('0 Einträge')
})
})
