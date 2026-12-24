import { expect, test } from '../fixtures/test'

test.describe('S3 Anmeldung und Sitzung', () => {
  /** Prüft die Anzeige der manuell gepflegten Anwendungsversion auf der Anmeldeseite und in der Seitenleiste. */
  test('Anwendungsversion anzeigen', async ({ page }) => {
    await page.goto('/')
    await expect(page.getByText(/^Version \d+\.\d+\.\d+$/)).toBeVisible()
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: /Willkommen beim/ }).waitFor()
    await expect(page.getByText(/^Version \d+\.\d+\.\d+$/)).toBeVisible()
  })
})
