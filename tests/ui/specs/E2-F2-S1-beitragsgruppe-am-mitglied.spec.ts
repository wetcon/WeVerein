import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { GroupsAdminPage } from '../pages/GroupsAdminPage'

test.describe('S1 Mitgliederprofile verwalten', () => {
  /** Prüft Beitragsgruppe an der Gruppe sowie Auswahl und Änderung für Hauptverein und Abteilung am Mitglied. */
  test('Beitragsgruppe für Gruppe festlegen und am Mitglied auswählen und ändern', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    for (const [name, scope] of [['Jugendbeitrag', 'Group'], ['Erwachsene', 'Group'], ['Hauptbeitrag', 'Main'], ['Familienbeitrag', 'Main']]) {
      const response = await page.request.post('/api/contributions/groups', {
        data: { name, annualAmount: 100, currency: 'EUR', entryRule: 'FullYear', isActive: true, scope },
      })
      expect(response.ok()).toBeTruthy()
    }

    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Gruppen', exact: true }).click()
    await page.getByLabel('Gruppenname').fill('Jugend')
    await page.getByRole('button', { name: 'Gruppe anlegen', exact: true }).click()
    const groups = new GroupsAdminPage(page)
    const youthCard = groups.card('Jugend')
    await expect(youthCard).toBeVisible()
    await youthCard.getByLabel('Weitere Aktionen für Jugend').click()
    await youthCard.getByRole('button', { name: 'Bearbeiten' }).click()
    await page.getByRole('checkbox', { name: 'Jugendbeitrag' }).check()
    await page.getByRole('button', { name: 'Gruppe speichern' }).click()
    await expect(groups.card('Jugend')).toContainText('Jugendbeitrag')

    const mainCard = groups.card('Hauptverein')
    await mainCard.getByLabel('Weitere Aktionen für Hauptverein').click()
    await mainCard.getByRole('button', { name: 'Beitragsgruppe festlegen' }).click()
    await page.getByLabel('Beitragsgruppe').selectOption({ label: 'Hauptbeitrag' })
    await page.getByRole('button', { name: 'Beitragsgruppe speichern' }).click()
    await expect(groups.card('Hauptverein')).toContainText('Hauptbeitrag')

    await page.getByRole('navigation', { name: 'Hauptnavigation' })
      .getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()
    await expect(profile.getByLabel('Gruppe auswählen')).toBeVisible()
    const mainContributionSelect = profile.getByLabel('Beitragsgruppe Hauptverein')
    await expect(mainContributionSelect.locator('option', { hasText: 'Hauptbeitrag' })).toHaveCount(1)
    await expect(mainContributionSelect.locator('option', { hasText: 'Jugendbeitrag' })).toHaveCount(0)
    await profile.getByLabel('Gruppe auswählen').selectOption({ label: 'Jugend' })
    await expect(profile.getByLabel('Beitragsgruppe für Gruppe').locator('option', { hasText: 'Hauptbeitrag' })).toHaveCount(0)
    await expect(profile.getByLabel('Beitragsgruppe für Gruppe').locator('option:checked')).toHaveText('Keine Beitragsgruppe')
    await profile.getByLabel('Beitragsgruppe für Gruppe').selectOption({ label: 'Jugendbeitrag' })
    await profile.getByLabel('Gültig ab').fill('2025-01-01')
    await profile.getByRole('button', { name: 'Gruppe zuordnen', exact: true }).click()
    await expect(profile).toContainText('Gruppe wurde zugeordnet.')
    await expect(profile.getByLabel('Beitragsgruppe Jugend').locator('option:checked')).toHaveText('Jugendbeitrag')
    await expect(profile.getByLabel('Beitragsgruppe Jugend').locator('option', { hasText: 'Hauptbeitrag' })).toHaveCount(0)
    await profile.getByLabel('Beitragsgruppe Jugend').selectOption({ label: 'Erwachsene' })
    await expect(profile).toContainText('Die Beitragsgruppe wurde gespeichert.')
    await expect(profile.getByLabel('Beitragsgruppe Jugend').locator('option:checked')).toHaveText('Erwachsene')

    await expect(profile.getByLabel('Beitragsgruppe Hauptverein').locator('option:checked')).toHaveText('Keine Beitragsgruppe')
    await profile.getByLabel('Beitragsgruppe Hauptverein').selectOption({ label: 'Hauptbeitrag' })
    await expect(profile.getByLabel('Beitragsgruppe Hauptverein').locator('option:checked')).toHaveText('Hauptbeitrag')
    await profile.getByLabel('Beitragsgruppe Hauptverein').selectOption({ label: 'Familienbeitrag' })
    await expect(profile.getByLabel('Beitragsgruppe Hauptverein').locator('option:checked')).toHaveText('Familienbeitrag')
  })
})
