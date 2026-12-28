import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

/** Öffnet den Kommunikationsbereich über das Adressbuch. */
async function openCommunication(page: import('@playwright/test').Page, section: string) {
  const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
  const communication = nav.getByRole('button', { name: 'Adressen und Kommunikation', exact: true })
  if (await communication.getAttribute('aria-expanded') !== 'true') await communication.click()
  await nav.getByRole('button', { name: 'Adressen', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Adressen.' })).toBeVisible()
  await nav.getByRole('button', { name: section, exact: true }).click()
}

test.describe('Vorlagen für Benachrichtigungen verwenden', () => {
  /** Prüft Zuordnung, Vorschau und Rückkehr zum Standardtext. */
  test('Vorlage zuordnen, Vorschau anzeigen und Zuordnung entfernen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await openCommunication(page, 'Vorlagen')
    await page.getByRole('button', { name: 'Vorlage anlegen' }).click()
    const templateDialog = page.getByRole('dialog')
    await templateDialog.getByLabel('Vorlagenname').fill('Passwortvorlage')
    await templateDialog.getByLabel('Betreff').fill('Hallo {{Vorname}}')
    await templateDialog.getByLabel('Nachrichtentext').fill('Link: {{Link}} für {{Organisation}}')
    await templateDialog.getByRole('button', { name: 'Vorlage speichern' }).click()
    await expect(page.getByRole('status')).toContainText('Die Vorlage wurde gespeichert.')

    const notifications = page.getByRole('region', { name: 'Vorlagen für Benachrichtigungen' })
    const row = notifications.getByRole('row', { name: /Passwort zurücksetzen \(Administrationskonto\)/ })
    await expect(row).toContainText('Administration')
    await expect(row).toContainText('Standardtext')
    const select = row.getByLabel('Vorlage für Passwort zurücksetzen (Administrationskonto)')
    await select.selectOption({ label: 'Passwortvorlage' })
    await expect(page.getByRole('status')).toContainText('Die Vorlage wurde zugeordnet.')
    await row.getByRole('button', { name: 'Vorschau' }).click()
    let previewDialog = page.getByRole('dialog')
    await expect(previewDialog).toContainText('Zugeordnete Vorlage mit Beispieldaten.')
    await expect(previewDialog).toContainText('Hallo Max')
    await expect(previewDialog).toContainText('Link: https://example.invalid/beispiel für UI Testverein')
    await previewDialog.getByRole('button', { name: 'Schließen' }).click()

    await select.selectOption({ label: 'Standardtext' })
    await expect(page.getByRole('status')).toContainText('Die Zuordnung wurde entfernt.')
    await expect(row).toContainText('Standardtext')
    await row.getByRole('button', { name: 'Vorschau' }).click()
    previewDialog = page.getByRole('dialog')
    await expect(previewDialog).toContainText('Eingebauter Standardtext mit Beispieldaten.')
    await expect(previewDialog).toContainText('Passwort für Ihr Administrationskonto zurücksetzen')
    await previewDialog.getByRole('button', { name: 'Schließen' }).click()
  })
})
