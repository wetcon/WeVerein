// E14 F1 S1: BLSV-Zuordnungsliste importieren und Gruppen zuordnen
// Gruppen 1: Navigation, Import und manuelle Zuordnung (AK 1–5, 19–22, 24)
// Gruppen 2: Schreibrechte des Lesekontos (AK 3, 25)

import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Zuordnungsliste importieren und Gruppen zuordnen', () => {
  /**
   * Deckt ab:
   * - AK 1: Hauptnavigation zeigt Verbände mit BLSV.
   * - AK 2: Export öffnet den bisherigen Dialog der BLSV-Bestandserhebung.
   * - AK 3: Zuordnungsseite ist mit members.read und administration.read sichtbar.
   * - AK 4: Verbände steht vor Administration; Administration bleibt letzter Hauptpunkt.
   * - AK 5: Seite bietet CSV-Upload mit den Pflichtspalten.
   * - AK 19–22: Zusammenfassung, Report, offene Gruppen und manuelle Zuordnung.
   * - AK 24: Leerer Zustand ohne Import wird erklärt.
   */
  test('Verbände-Menü, CSV-Import und manuelle Zuordnung', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const navigation = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const associations = navigation.getByRole('button', { name: 'Verbände' })
    const administration = navigation.getByRole('button', { name: 'Administration' })
    await expect(associations).toBeVisible()
    const labels = await navigation.getByRole('button').allTextContents()
    expect(labels.findIndex((label) => label.includes('Verbände')))
      .toBeLessThan(labels.findIndex((label) => label.includes('Administration')))
    expect(labels.at(-1)).toContain('Administration')

    await associations.click()
    await expect(navigation.getByRole('button', { name: 'Mitgliederstatistiken' })).toBeVisible()
    await navigation.getByRole('button', { name: 'BLSV', exact: true }).click()
    await navigation.getByRole('button', { name: 'Export', exact: true }).click()
    await expect(page.getByRole('dialog', { name: 'BLSV-Bestandserhebung' })).toBeVisible()
    await page.getByRole('button', { name: 'Dialog schließen' }).click()
    await navigation.getByRole('button', { name: 'BLSV', exact: true }).click()
    await navigation.getByRole('button', { name: 'BLSV-Bestandserhebung', exact: true }).click()
    await expect(page.getByRole('dialog', { name: 'BLSV-Bestandserhebung' })).toBeVisible()
    await page.getByRole('button', { name: 'Dialog schließen' }).click()

    await navigation.getByRole('button', { name: 'Zuordnen der Gruppen auf Basis der Liste' }).click()
    await expect(page.getByRole('heading', { name: /Zuordnen der Gruppen/ })).toBeVisible()
    await expect(page.getByText('Es wurde noch keine BLSV-Zuordnungsliste importiert.')).toBeVisible()

    expect((await page.request.post('/api/groups', { data: { name: 'Fußball Jugend' } })).ok()).toBeTruthy()
    expect((await page.request.post('/api/groups', { data: { name: 'Förderverein' } })).ok()).toBeTruthy()
    const csv = 'Sportart/Disziplin;Fachsportart im Sportverband;SFV-Nummer\nFußball;Fußball;9\n'
    await page.getByLabel('CSV-Datei').setInputFiles({ name: 'liste.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) })
    await page.getByRole('button', { name: 'CSV-Datei importieren' }).click()

    const report = page.getByRole('region', { name: 'Zuordnungsreport' })
    await expect(report.getByRole('row', { name: /Fußball Jugend/ })).toContainText('Automatisch zugeordnet')
    const openRow = report.getByRole('row', { name: /Förderverein/ })
    await expect(openRow).toContainText('Nicht zugeordnet')
    await expect(openRow).toContainText('Offen')
    await expect(report.getByRole('row', { name: /Fußball Jugend/ })).toContainText('09')

    await openRow.getByLabel('Eintrag der BLSV-Liste für Förderverein').selectOption({ label: '09 · Fußball · Fußball' })
    await openRow.getByRole('button', { name: 'Zuordnen' }).click()
    await expect(report.getByRole('row', { name: /Förderverein/ })).toContainText('Manuell zugeordnet')
    await expect(report.getByRole('row', { name: /Förderverein/ })).toContainText('09')
  })

  /**
   * Deckt ab:
   * - AK 3: Zuordnungsseite ist für Konten mit members.read und administration.read sichtbar.
   * - AK 25: Ohne administration.write sind Import und manuelle Zuordnung nicht auslösbar.
   */
  test('Schreibaktionen sind ohne Administrationsschreibrecht gesperrt', async ({ page }) => {
    await new MembersListPage(page).signIn('reader@example.invalid')
    const navigation = page.getByRole('navigation', { name: 'Hauptnavigation' })
    await navigation.getByRole('button', { name: 'Verbände' }).click()
    await navigation.getByRole('button', { name: 'BLSV', exact: true }).click()
    await expect(navigation.getByRole('button', { name: 'Zuordnen der Gruppen auf Basis der Liste' })).toBeVisible()
    await navigation.getByRole('button', { name: 'Zuordnen der Gruppen auf Basis der Liste' }).click()
    await expect(page.getByLabel('CSV-Datei')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'CSV-Datei importieren' })).toBeDisabled()
  })
})
