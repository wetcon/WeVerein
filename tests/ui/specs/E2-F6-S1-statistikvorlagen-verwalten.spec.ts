// E2 F6 S1: Statistikvorlagen verwalten
// Gruppe 1: Vorlage anlegen, bearbeiten und bestätigt löschen (AK 1–3, 5–12)

import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Statistikvorlagen verwalten', () => {
  /**
   * Prüft Navigation, Anlage, Bearbeitung und bestätigtes Löschen einer Vorlage.
   */
  test('Vorlage mit Altersstufen und Geschlechteroption pflegen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const navigation = page.getByRole('navigation', { name: 'Hauptnavigation' })
    await navigation.getByRole('button', { name: 'Verbände' }).click()
    await navigation.getByRole('button', { name: 'Mitgliederstatistiken' }).click()
    await expect(page.getByRole('heading', { name: /Mitgliederstatistiken/ })).toBeVisible()
    await expect(page.getByText(/Endgültig gelöschte Mitglieder, Gruppen oder Zuordnungen stehen neuen Berechnungen nicht mehr zur Verfügung/)).toBeVisible()

    const templates = page.getByRole('region', { name: 'Statistikvorlagen' })
    await templates.getByLabel('Name').fill('Altersstruktur')
    await templates.getByLabel('Altersberechnung').selectOption('CompletedAge')
    await templates.getByLabel(/Geschlechteraufschlüsselung/).check()
    await templates.getByRole('button', { name: 'Vorlage anlegen' }).click()
    await expect(templates.getByText('Altersstruktur')).toBeVisible()
    await expect(templates.getByText('0–17 Jahre, 18 Jahre und älter')).toBeVisible()

    await templates.getByRole('button', { name: 'Bearbeiten' }).click()
    await templates.getByLabel('Name').fill('Altersstruktur neu')
    await templates.getByRole('button', { name: 'Vorlage speichern' }).click()
    await expect(templates.getByText('Altersstruktur neu')).toBeVisible()

    await templates.getByRole('button', { name: 'Löschen' }).click()
    await expect(page.getByRole('dialog', { name: 'Löschen bestätigen' })).toBeVisible()
    await page.getByRole('dialog', { name: 'Löschen bestätigen' }).getByRole('button', { name: 'Löschen' }).click()
    await expect(templates.getByText('Keine Statistikvorlagen vorhanden.')).toBeVisible()
  })
})
