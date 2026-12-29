import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

//
// Gruppe „Hauptverein“ → S1 AK 6, 7, 8, 11; S2 AK 8; S2 Mitgliedschaftsstatus AK 16
//
// Nicht über die UI prüfbar: automatische Zuordnung bei Eintritt, Beenden aller Gruppen bei Austritt,
// Verweigerung ohne Hauptvereinszugehörigkeit → Backend-Tests (MainGroupTests).

import { GroupsAdminPage } from '../pages/GroupsAdminPage'

test.describe('S1 Gruppen organisieren', () => {
  /**
   * Deckt ab:
   * - AK 6: Das Backend legt je Organisation genau eine Gruppe `Hauptverein` an.
   * - AK 7: Die Gruppe `Hauptverein` ist in der Gruppenverwaltung gekennzeichnet.
   * - AK 8: Das Backend weist Löschen, Deaktivieren, Umbenennen und Unterordnen ab.
   * - AK 11: Die Gruppe `Hauptverein` ist nicht in den Papierkorb verschiebbar.
   */
  test('Hauptverein erscheint gekennzeichnet und ohne Bearbeitungsmöglichkeit', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Gruppen', exact: true }).click()

    const mainGroupCard = new GroupsAdminPage(page).card('Hauptverein')
    await expect(mainGroupCard).toBeVisible()
    await expect(mainGroupCard).toContainText('Vereinsmitgliedschaft')
    await expect(mainGroupCard).toContainText('Folgt der Mitgliedschaft')
    await mainGroupCard.getByLabel('Weitere Aktionen für Hauptverein').click()
    await expect(mainGroupCard.getByRole('button', { name: 'Bearbeiten' })).toHaveCount(0)
    await expect(mainGroupCard.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    await expect(mainGroupCard.getByRole('button', { name: 'Beitragsgruppe festlegen' })).toBeVisible()

    await mainGroupCard.getByRole('button', { name: /Zuordnungen/ }).click()
    await expect(page.getByText('Die Zugehörigkeit zum Hauptverein entsteht mit dem Eintrittsdatum')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Zuordnen' })).toHaveCount(0)
  })
})

test.describe('S2 Mitgliedschaftsstatus und Historie', () => {
  /**
   * Deckt ab:
   * - AK 16: Das Profil zeigt den `Hauptverein` als eigene Zeile der Mitgliedschaft mit Beginn und Ende.
   */
  test('Profil zeigt die Zugehörigkeit zum Hauptverein mit Beginn und Ende', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.openProfile('Analytical Engines GmbH')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await profile.getByRole('tab', { name: 'Mitgliedschaft' }).click()

    await expect(profile.getByRole('heading', { name: 'Mitgliedschaft im Hauptverein' })).toBeVisible()
    await expect(profile).toContainText('1.1.2018')
    await expect(profile).toContainText('31.12.2021')
  })
})
