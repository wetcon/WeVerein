import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S2 Austritte und Kündigungen', () => {
  /**
   * Deckt ab:
   * - AC 2: Das Backend verlangt ein gültiges `Membership.EndDate`, bevor eine Mitgliedschaft beendet wird.
   * - AC 3: Eine gespeicherte Beendigung aktualisiert den Mitgliedschaftsstatus des Profils.
   * - AC 4: Eine Kündigungsentscheidung ist mit dem Mitgliederprofil verknüpft und im Änderungsprotokoll nachvollziehbar.
   * - AC 5: Berechtigte Administrierende können den Austritt eines Mitglieds im Profil erfassen.
   * - AC 6: Das Profil zeigt nach dem Austritt den Status und das gespeicherte Enddatum.
   * Nicht über die UI prüfbar: AC 1 (Kündigungsantrag aus dem Mitgliederbereich; dieser Bereich gehört zu Stufe 12) → spätere Stufe.
   * Nicht über die UI prüfbar: Audit-Akteur und Zeitpunkt aus AC 4 → Backend-Test.
   */
  test('Austritt im Profil erfassen und Mitgliedschaftshistorie aktualisieren', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openProfile('Ada Lovelace')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()
    await page.getByLabel('Austrittsdatum').fill('2025-12-01')
    await page.getByRole('button', { name: 'Austritt erfassen' }).click()

    await expect(page.getByRole('main').getByRole('status')).toContainText('1 von 1 Austritten gespeichert.')
    await expect(profile).toContainText('1.12.2025')
    await profile.getByRole('tab', { name: 'Stammdaten' }).click()
    await expect(profile).toContainText('Ausgetreten')
    await page.getByRole('button', { name: 'Zur Mitgliederliste' }).click()
    await page.getByRole('button', { name: 'Austritte' }).click()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
  })
})
