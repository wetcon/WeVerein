import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

/** Erzeugt ein minimales gültiges PNG-Testbild. */
function logoPng(): Buffer {
  return Buffer.from(
    'iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAADklEQVR4nGP4z8DwH4QBEfcD/ePF9e8AAAAASUVORK5CYII=',
    'base64',
  )
}

test.describe('S3 Vereinslogo pflegen und anzeigen', () => {
  test('Vereinslogo wird unabhängig vom WeVerein-App-Icon gespeichert und entfernt', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()

    await page.getByLabel('Vereinsname').fill('UI Testverein Logo')
    await page.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(page.getByText('UI Testverein Logo', { exact: true }).first()).toBeVisible()
    await expect(page.getByRole('img', { name: 'WeVerein-App-Icon' })).toBeVisible()
    await expect(page.locator('link[rel="icon"]')).toHaveAttribute('href', '/favicon.png')

    await page.getByLabel('Logo-Datei').setInputFiles({
      name: 'vereinslogo.png',
      mimeType: 'image/png',
      buffer: logoPng(),
    })
    await page.getByRole('button', { name: 'Logo hinzufügen' }).click()
    const organizationLogo = page.getByRole('img', { name: 'UI Testverein Logo' }).first()
    await expect(organizationLogo).toBeVisible()
    await expect.poll(() => organizationLogo.evaluate((image) => (image as HTMLImageElement).naturalWidth)).toBe(2)
    expect(await organizationLogo.evaluate((image) => (image as HTMLImageElement).naturalHeight)).toBe(1)
    const renderedDimensions = await organizationLogo.evaluate((image) => {
      const bounds = image.getBoundingClientRect()
      const style = getComputedStyle(image)
      return {
        width: bounds.width - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - parseFloat(style.borderLeftWidth) - parseFloat(style.borderRightWidth),
        height: bounds.height - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) - parseFloat(style.borderTopWidth) - parseFloat(style.borderBottomWidth),
      }
    })
    expect(renderedDimensions.width / renderedDimensions.height).toBeCloseTo(2, 1)
    await expect(page.getByRole('img', { name: 'WeVerein-App-Icon' })).toBeVisible()

    await page.getByRole('button', { name: 'Logo entfernen' }).click()
    await expect(page.getByRole('img', { name: 'UI Testverein Logo' })).toHaveCount(0)
    await expect(page.getByText('UI Testverein Logo', { exact: true })).toBeVisible()
  })

  test('Backend-Validierungsfehler beim Upload werden angezeigt', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()

    await page.getByLabel('Logo-Datei').setInputFiles({
      name: 'kein-bild.txt',
      mimeType: 'text/plain',
      buffer: Buffer.from('kein Bild'),
    })
    await page.getByRole('button', { name: 'Logo hinzufügen' }).click()
    await expect(page.getByRole('alert')).toContainText('Die Datei enthält kein gültiges Bild.')
  })

  test('Administrierende ohne Schreibrecht sehen das Logo, aber keine Pflegeaktionen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()

    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    await page.getByLabel('Logo-Datei').setInputFiles({
      name: 'vereinslogo.png',
      mimeType: 'image/png',
      buffer: logoPng(),
    })
    await page.getByRole('button', { name: 'Logo hinzufügen' }).click()
    await expect(page.getByRole('img', { name: 'UI Testverein' }).first()).toBeVisible()

    await page.getByRole('button', { name: 'Abmelden' }).click()
    await members.signIn('reader@example.invalid')

    await expect(page.getByRole('img', { name: 'UI Testverein' })).toBeVisible()
    await expect(page.getByRole('img', { name: 'WeVerein-App-Icon' })).toBeVisible()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Vereinslogo' })).toBeVisible()
    await expect(page.getByLabel('Logo-Datei')).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Logo entfernen' })).toHaveCount(0)
  })

  /** Prüft Logo und Vereinsname auf beiden Anmeldeseiten sowie die Anmeldung bei nicht ladbarem Logo. */
  test('Anmeldeseiten zeigen Vereinsname und Vereinslogo', async ({ page }) => {
    await page.goto('/')
    await expect(page.getByText('UI Testverein', { exact: true })).toBeVisible()
    await expect(page.getByRole('img', { name: 'UI Testverein' })).toHaveCount(0)
    const members = new MembersListPage(page)
    await members.signIn()
    expect((await page.request.put('/api/organization/logo', { multipart: {
      logo: { name: 'vereinslogo.png', mimeType: 'image/png', buffer: logoPng() },
    } })).ok()).toBeTruthy()
    expect((await page.request.post('/api/auth/logout')).ok()).toBeTruthy()

    await page.setViewportSize({ width: 320, height: 640 })
    for (const [address, heading] of [['/', 'Anmelden.'], ['/?mitgliederbereich=1', 'Mitgliederanmeldung.']]) {
      await page.goto(address)
      await expect(page.getByRole('heading', { name: heading })).toBeVisible()
      await expect(page.getByText('UI Testverein', { exact: true })).toBeVisible()
      await expect(page.getByRole('img', { name: 'WeVerein-App-Icon' })).toBeVisible()
      const logo = page.getByRole('img', { name: 'UI Testverein' })
      await expect.poll(() => logo.evaluate((image) => (image as HTMLImageElement).naturalWidth)).toBe(2)
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
    }

    await page.route('**/api/public/organization/logo', (route) => route.abort())
    await page.goto('/')
    await expect(page.getByText('Das Vereinslogo konnte nicht geladen werden.')).toBeVisible()
    await expect(page.getByText('UI Testverein', { exact: true })).toBeVisible()
    await members.signIn()
  })
})
