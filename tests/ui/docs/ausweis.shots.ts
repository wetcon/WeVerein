import { expect, test, type Page } from '@playwright/test'
import path from 'node:path'

/**
 * Erzeugt die Screenshots des Mitgliedsausweises für die Anwenderdokumentation.
 * Verwendet eine Kopie der Beispieldatenbank fc-musterstadt.db; die Originaldatei bleibt unverändert.
 */
const docsRoot = path.resolve(process.cwd(), '../../docs')
const memberEmail = 'anna.becker@fc-musterstadt.example'
const memberPassword = 'Musterstadt2026!'

/** Speichert einen Screenshot der aktuellen Ansicht in die Anwenderdokumentation. */
async function shot(page: Page, relativePath: string) {
  await page.waitForTimeout(800)
  await page.waitForLoadState('networkidle').catch(() => {})
  await page.screenshot({ path: path.join(docsRoot, relativePath), animations: 'disabled' })
}

/** Meldet die Mitglieder-App mit dem Beispielzugang an und wartet auf die Startseite. */
async function loginMember(page: Page) {
  await page.goto('/?mitgliederbereich=1', { waitUntil: 'networkidle' })
  await page.locator('input[type=email]').fill(memberEmail)
  await page.locator('input[type=password]').fill(memberPassword)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByRole('region', { name: 'Nächster Termin' })).toBeVisible()
  await page.waitForTimeout(1500)
}

test.describe('E8 Mitglieder-App: Mitgliedsausweis', () => {
  test('Profil, Ausweis, Prüfansicht und Prüfseite', async ({ page, browser }) => {
    await loginMember(page)
    await page.locator('nav.member-app__nav').getByRole('button', { name: /^Profil/ }).click()
    await expect(page.getByRole('button', { name: /^Mitgliedsausweis/ })).toBeVisible()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-09-profil.png')

    await page.getByRole('button', { name: /^Mitgliedsausweis/ }).click()
    await expect(page.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })).toBeVisible()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-15-mitgliedsausweis.png')

    const cardResponse = await page.request.get('/api/member-access/membership-card')
    expect(cardResponse.ok()).toBeTruthy()
    const card = await cardResponse.json() as { verificationUrl: string | null }
    expect(card.verificationUrl).toMatch(/^ausweis\//)

    await page.getByRole('button', { name: 'Zur Prüfung anzeigen' }).click()
    const check = page.getByRole('region', { name: 'Prüfansicht' })
    await expect(check.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })).toBeVisible()
    await shot(page, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/mitglieder-app-16-pruefansicht.png')

    const publicPage = await browser.newPage({ viewport: { width: 390, height: 560 }, deviceScaleFactor: 2, locale: 'de-DE', colorScheme: 'light', animations: 'disabled' })
    try {
      await publicPage.goto(`/${card.verificationUrl}`, { waitUntil: 'networkidle' })
      await expect(publicPage.getByText('Gültig', { exact: true })).toBeVisible()
      await shot(publicPage, 'user-docs/E8-dateien-mitgliederbereich-und-app/bilder/ausweis-17-pruefseite.png')
    } finally {
      await publicPage.close()
    }
  })
})
