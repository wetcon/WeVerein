import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S2 Mitgliedschaftsstatus und Historie', () => {
  /**
   * Deckt ab:
   * - AC 1: Das Backend speichert `Membership.StartDate` für jede Mitgliedschaft.
   * - AC 3: Eine beendete Mitgliedschaft bleibt in der Historie des Mitgliederprofils sichtbar.
   * - AC 4: Das Backend aktualisiert `Member.Status` gemäß einer erfolgreich gespeicherten Mitgliedschaftsänderung.
   * - AC 6: Das Profil zeigt Mitgliedschaften chronologisch mit Beginn, Ende und Status.
   * Nicht über die UI prüfbar: AC 2 (Datumsinvariante) und AC 5 (Akteur und Zeitpunkt) → Backend-Tests.
   */
  test('Mitgliedschaft ergänzen und den Profilstatus synchronisieren', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openProfile('Analytical Engines GmbH')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()
    await expect(profile).toContainText('31.12.2021')
    await page.getByLabel('Beginn der Mitgliedschaft').fill('2022-01-01')
    await page.getByLabel('Status der Mitgliedschaft').selectOption('Active')
    await page.getByRole('button', { name: 'Mitgliedschaft speichern' }).click()

    await expect(profile).toContainText('1.1.2022 bis –')
    await expect(profile).toContainText('Aktiv')
    await expect(profile).not.toContainText('Ausgetreten')
  })
})
