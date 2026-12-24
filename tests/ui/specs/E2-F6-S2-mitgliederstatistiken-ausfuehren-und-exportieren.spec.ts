// E2 F6 S2: Mitgliederstatistiken ausführen und exportieren
// Gruppe 1: Auswertung mit Stichtag, Tabelle, CSV und Löschung (AK 1–3, 5, 8–13, 18–21)

import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S2 Mitgliederstatistiken ausführen und exportieren', () => {
  /**
   * Prüft Ausführung für einen historischen Stichtag, Ergebnisanzeige, CSV-Export und unabhängige Löschung.
   */
  test('Historische Auswertung anzeigen, exportieren und löschen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const navigation = page.getByRole('navigation', { name: 'Hauptnavigation' })
    await navigation.getByRole('button', { name: 'Verbände' }).click()
    await navigation.getByRole('button', { name: 'Mitgliederstatistiken' }).click()
    await expect(page.getByRole('heading', { name: /Mitgliederstatistiken/ })).toBeVisible()

    const templates = page.getByRole('region', { name: 'Statistikvorlagen' })
    await templates.getByLabel('Name').fill('Vereinszahlen')
    await templates.getByLabel(/Geschlechteraufschlüsselung/).check()
    await templates.getByRole('button', { name: 'Vorlage anlegen' }).click()
    await expect(templates.getByText('Vereinszahlen')).toBeVisible()

    const execute = page.getByRole('region', { name: 'Statistik ausführen' })
    await execute.getByLabel('Vorlage').selectOption({ label: 'Vereinszahlen' })
    await execute.getByLabel('Stichtag').fill('2020-12-31')
    await execute.getByLabel('Umfang').selectOption('Club')
    await execute.getByRole('button', { name: 'Auswertung erstellen' }).click()

    const result = page.getByRole('region', { name: 'Ergebnis der Statistikauswertung' })
    await expect(result).toBeVisible()
    await expect(result).toContainText('Alter unbekannt')
    await expect(result).toContainText('Personen gesamt')
    await expect(result).toContainText('Firmen')
    await expect(result.getByRole('table', { name: /Altersstufen für Gesamtverein/ })).toContainText('1')

    const evaluations = page.getByRole('region', { name: 'Gespeicherte Auswertungen' })
    await expect(evaluations.getByRole('row', { name: /Vereinszahlen/ })).toContainText('1')
    const downloadPromise = page.waitForEvent('download')
    await evaluations.getByRole('button', { name: 'CSV exportieren' }).click()
    const download = await downloadPromise
    expect(download.suggestedFilename()).toBe('mitgliederstatistik-2020-12-31.csv')

    await evaluations.getByRole('button', { name: 'Löschen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Löschen bestätigen' })
    await dialog.getByRole('button', { name: 'Löschen' }).click()
    await expect(evaluations.getByText('Noch keine Auswertungen gespeichert.')).toBeVisible()
  })
})
