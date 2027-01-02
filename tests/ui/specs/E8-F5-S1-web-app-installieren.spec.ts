import { expect, test } from '../fixtures/test'

/** Prüft die Installationshilfe im Browser und das Ausblenden der Aktion in der App-Ansicht. */
test('Installation zeigt ohne Browserangebot eine Anleitung und entfällt in der App', async ({ page }) => {
  await page.goto('/?mitgliederbereich=1')
  const install = page.getByRole('button', { name: 'Als App installieren' })
  await install.click()
  const dialog = page.getByRole('dialog', { name: 'WeVerein als App installieren' })
  await expect(dialog).toContainText('Android:')
  await expect(dialog).toContainText('Zum Home-Bildschirm')
  await dialog.getByRole('button', { name: 'Schließen' }).click()
  await expect(dialog).toBeHidden()
  await expect(install).toBeFocused()

  await page.addInitScript(() => Object.defineProperty(navigator, 'standalone', { value: true }))
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
  await expect(install).toHaveCount(0)
  await page.getByRole('link', { name: 'Zur Administration' }).click()
  await expect(page.getByRole('heading', { name: 'Anmelden.' })).toBeVisible()
  await expect(install).toHaveCount(0)
})

/** Prüft, dass der Kopf das native Installationsangebot anstelle der Anleitung verwendet. */
test('Installation öffnet ein verfügbares Browserangebot', async ({ page }) => {
  await page.goto('/')
  const install = page.getByRole('button', { name: 'Als App installieren' })
  await expect(install).toBeVisible()
  const accepted = await page.evaluate(() => {
    const event = new Event('beforeinstallprompt', { cancelable: true })
    Object.assign(event, { prompt: async () => { document.body.dataset.installPromptOpened = 'true' } })
    window.dispatchEvent(event)
    return event.defaultPrevented
  })
  expect(accepted).toBe(true)
  await install.click()
  await expect(page.locator('body')).toHaveAttribute('data-install-prompt-opened', 'true')
  await expect(page.getByRole('dialog', { name: 'WeVerein als App installieren' })).toBeHidden()
})

test('Einstiegsdateien werden ohne Langzeit-Cache und gehashte Assets unveränderlich ausgeliefert', async ({ request }) => {
  for (const path of ['/', '/index.html', '/sw.js', '/manifest.webmanifest']) {
    const response = await request.get(path)
    expect(response.ok()).toBe(true)
    expect(response.headers()['cache-control']).toContain('no-cache')
  }
  const html = await (await request.get('/')).text()
  const asset = html.match(/\/assets\/[^"']+\.js/)?.[0]
  expect(asset).toBeTruthy()
  const assetResponse = await request.get(asset!)
  expect(assetResponse.ok()).toBe(true)
  expect(assetResponse.headers()['cache-control']).toContain('immutable')
})
