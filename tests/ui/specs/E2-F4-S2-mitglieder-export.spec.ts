import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S2 Mitgliederdaten exportieren', () => {
  /** Prüft den Download der sichtbaren Felder eines ausdrücklich ausgewählten Mitglieds. */
  test('Ausgewählte sichtbare Mitgliederfelder exportieren', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.getByLabel('Ada Lovelace auswählen').check()
    await page.getByRole('button', { name: 'Exportieren', exact: true }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('CSV', { exact: true }).check()
    const downloadPromise = page.waitForEvent('download')
    await dialog.getByLabel('Geburtsdatum', { exact: true }).check()
    await dialog.getByRole('button', { name: 'Export starten' }).click()
    const download = await downloadPromise
    const stream = await download.createReadStream()
    const chunks: Buffer[] = []
    for await (const chunk of stream) chunks.push(Buffer.from(chunk))
    const csv = Buffer.concat(chunks).toString('utf8')
    expect(csv).toContain('Ada')
    expect(csv).toContain('Lovelace')
    expect(csv).toContain('birthDate')
  })

  /** Prüft Bestätigung und Browser-Download des vollständigen XML-Exports. */
  test('Bestätigten vollständigen XML-Export herunterladen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.getByLabel('Ada Lovelace auswählen').check()
    await page.getByRole('button', { name: 'Exportieren', exact: true }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByLabel('XML (vollständiger Datensatz)', { exact: true })).toBeChecked()
    await expect(dialog.getByText('Die XML-Datei enthält sensible personenbezogene Daten und Finanzdaten.')).toBeVisible()
    const start = dialog.getByRole('button', { name: 'Export starten' })
    await expect(start).toBeDisabled()
    await dialog.getByLabel('Ich bestätige den Hinweis auf sensible Daten und möchte die XML-Datei herunterladen.', { exact: true }).check()
    await expect(start).toBeEnabled()
    const downloadPromise = page.waitForEvent('download')
    await start.click()
    const download = await downloadPromise
    expect(download.suggestedFilename()).toBe('mitglieder.xml')
    const stream = await download.createReadStream()
    const chunks: Buffer[] = []
    for await (const chunk of stream) chunks.push(Buffer.from(chunk))
    const xml = Buffer.concat(chunks).toString('utf8')
    expect(xml).toContain('<MembersExport formatVersion="1"')
    expect(xml).toContain('<FirstName>Ada</FirstName>')
    expect(xml).toContain('<LastName>Lovelace</LastName>')
    expect(xml).toContain('<Memberships>')
    expect(xml).not.toContain('MemberAccount')
  })

  /** Prüft Mehrfachauswahl, Alle-Auswahl und den standardmäßig vollständigen XML-Export. */
  test('Alle gefilterten Mitglieder auswählen und vollständigen XML-Export herunterladen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.getByLabel('Alle sichtbaren Mitglieder auswählen').check()
    await expect(page.getByRole('status')).toContainText('3 Mitglieder ausgewählt')
    await page.getByRole('button', { name: 'Auswahl aufheben' }).click()
    await page.getByRole('button', { name: 'Alle 3 Mitglieder auswählen' }).click()
    await expect(page.getByRole('status')).toContainText('3 Mitglieder ausgewählt')
    await expect(page.getByRole('button', { name: 'Austritt erfassen' })).toBeDisabled()
    await expect(page.getByRole('button', { name: 'Mitglieder löschen' })).toBeDisabled()
    await expect(page.getByLabel('Ada Lovelace auswählen')).toBeChecked()
    await expect(page.getByLabel('Grace Hopper auswählen')).toBeChecked()
    await page.getByLabel('Grace Hopper auswählen').uncheck()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder ausgewählt')
    await page.getByRole('button', { name: 'Exportieren', exact: true }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByLabel('XML (vollständiger Datensatz)', { exact: true })).toBeChecked()
    await dialog.getByLabel('Ich bestätige den Hinweis auf sensible Daten und möchte die XML-Datei herunterladen.', { exact: true }).check()
    const downloadPromise = page.waitForEvent('download')
    await dialog.getByRole('button', { name: 'Export starten' }).click()
    const download = await downloadPromise
    const stream = await download.createReadStream()
    const chunks: Buffer[] = []
    for await (const chunk of stream) chunks.push(Buffer.from(chunk))
    const xml = Buffer.concat(chunks).toString('utf8')
    expect(xml).toContain('<FirstName>Ada</FirstName>')
    expect(xml).toContain('<CompanyName>Analytical Engines GmbH</CompanyName>')
    expect(xml).not.toContain('Grace Hopper')
  })

  /** Prüft die Blockierung des XML-Exports bei fehlenden Leserechten in der Oberfläche. */
  test('XML-Export ohne vollständige Leserechte blockieren', async ({ page }) => {
    await new MembersListPage(page).signIn('reader@example.invalid')
    await page.getByLabel('Ada Lovelace auswählen').check()
    await page.getByRole('button', { name: 'Exportieren', exact: true }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('XML (vollständiger Datensatz)', { exact: true }).check()
    await expect(dialog.getByRole('alert')).toContainText('contacts.read')
    await expect(dialog.getByRole('alert')).toContainText('finance.read')
    await expect(dialog.getByRole('button', { name: 'Export starten' })).toBeDisabled()
  })
})
