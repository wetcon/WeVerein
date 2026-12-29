import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

/** Prüft den mobilen Einstieg mit echter Mitgliedersitzung, Vereinslogo und unabhängigen Beitragsfehlern. */
test('Mobile Startseite zeigt Vereinslogo, Termin und Beiträge mit Wiederholung', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const organization = await page.request.get('/api/organization')
  expect(organization.ok()).toBeTruthy()
  const { name } = await organization.json() as { name: string }
  const logo = await page.request.put('/api/organization/logo', { multipart: {
    logo: {
      name: 'verein.png', mimeType: 'image/png',
      buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAADklEQVR4nGP4z8DwH4QBEfcD/ePF9e8AAAAASUVORK5CYII=', 'base64'),
    },
  } })
  expect(logo.ok()).toBeTruthy()
  expect((await page.request.get('/api/member-access/organization-logo')).status()).toBe(401)

  const event = await page.request.post('/api/events', { data: {
    title: 'Vereinsabend', locationName: 'Vereinsheim',
    startsAt: new Date(Date.now() + 3_600_000).toISOString(),
    endsAt: new Date(Date.now() + 7_200_000).toISOString(),
  } })
  expect(event.ok()).toBeTruthy()

  const member = await openMemberPortal(browser, page, 'ada@example.invalid')
  try {
    const portal = member.page
    await portal.setViewportSize({ width: 320, height: 640 })
    let paymentAvailable = false
    await portal.route('**/api/member-access/payment-history', async (route) => {
      if (!paymentAvailable) { await route.fulfill({ status: 503 }); return }
      await route.fulfill({ json: { claims: [{ contributionClaimId: 'claim', contributionYear: 2026,
        contributionGroupName: 'Jahresbeitrag', amount: 48, currency: 'EUR', status: 'Open' }], payments: [] } })
    })
    await portal.reload()
    const nav = portal.getByRole('navigation', { name: 'Mitgliederbereich' })
    await expect(nav.getByRole('button')).toHaveText(['Start', 'Termine', 'Beiträge', 'Austausch', 'Profil'])
    await expect(nav.getByRole('button', { name: 'Start' })).toHaveAttribute('aria-current', 'page')
    // Die Tab-Leiste steht außerhalb der Scrollspalte als letztes Flex-Element am unteren Rand und bleibt beim Scrollen unten (iOS).
    await expect(nav).toHaveCSS('position', 'static')
    const navBox = await nav.boundingBox()
    const layout = portal.locator('.member-app__layout')
    await layout.evaluate((element) => { element.scrollTop = element.scrollHeight })
    expect(await nav.boundingBox()).toEqual(navBox)
    expect(Math.round(navBox!.y + navBox!.height)).toBe(640)
    await layout.evaluate((element) => { element.scrollTop = 0 })
    await expect(portal.getByText('Guten Tag, Ada Lovelace')).toBeVisible()
    const clubLogo = portal.getByRole('img', { name, exact: true })
    await expect(clubLogo).toBeVisible()
    await expect.poll(() => clubLogo.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBe(2)
    await expect(portal.getByRole('heading', { name, level: 1 })).toBeVisible()
    await expect(portal.getByRole('banner').getByRole('img', { name: 'WeVerein-App-Icon' })).toBeInViewport()
    const term = portal.getByRole('region', { name: 'Nächster Termin' })
    await expect(term).toContainText('Vereinsabend')
    await expect(term).toContainText('Ihre Rückmeldung fehlt')
    await expect(portal.getByRole('alert')).toContainText('Beiträge konnten nicht geladen werden.')
    await term.getByRole('button', { name: 'Zusagen' }).click()
    await expect(term).toContainText('Bestätigt')
    await expect(term.getByRole('button', { name: 'Zusagen' })).toHaveAttribute('aria-pressed', 'true')
    await term.getByRole('button', { name: /^Termin öffnen/ }).click()
    await expect(portal.getByRole('region', { name: 'Ausgewählter Termin' })).toContainText('Vereinsabend')
    await portal.goBack()
    await expect(term).toBeVisible()
    await nav.getByRole('button', { name: 'Termine' }).click()
    await nav.getByRole('button', { name: 'Start' }).click()
    paymentAvailable = true
    await portal.getByRole('button', { name: 'Erneut laden' }).click()
    const contributions = portal.getByRole('region', { name: 'Für Sie' }).getByRole('button', { name: /^Meine Beiträge/ })
    await expect(contributions).toContainText(/48,00\s*€/)
    await expect(contributions).toContainText('Offen')
    await expect(contributions).toContainText('Jahresbeitrag · 2026')
    expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
    await contributions.click()
    const claim = portal.getByText('Jahresbeitrag · 2026', { exact: true })
    await claim.click()
    await expect(portal.locator('details').filter({ has: claim })).toHaveAttribute('open', '')
    expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
    await nav.getByRole('button', { name: 'Austausch' }).click()
    await expect(portal.getByRole('navigation', { name: 'Austausch' }).getByRole('button')).toHaveText(['Chat', 'Forum', 'Abstimmungen', 'Dateien'])
    await nav.getByRole('button', { name: 'Profil' }).click()
    await expect(portal.getByRole('region', { name: 'Meine Daten' })).toBeVisible()
    await expect(portal.getByRole('main').getByRole('img', { name: 'WeVerein-App-Icon' })).toBeVisible()
    await expect(portal.getByRole('banner').getByRole('img', { name: 'WeVerein-App-Icon' })).toBeVisible()
    expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)

    await nav.getByRole('button', { name: 'Start' }).click()
    await portal.route('**/api/member-access/organization-logo', (route) => route.fulfill({ status: 503 }))
    await portal.reload()
    await expect(portal.getByText(name, { exact: true })).toBeVisible()
    await expect(portal.getByText('Das Vereinslogo konnte nicht geladen werden.')).toBeVisible()
    await expect(clubLogo).toHaveCount(0)

    expect((await page.request.delete('/api/organization/logo')).ok()).toBeTruthy()
    await portal.unroute('**/api/member-access/organization-logo')
    const logoResponse = portal.waitForResponse('**/api/member-access/organization-logo')
    await portal.reload()
    expect((await logoResponse).status()).toBe(204)
    await expect(portal.getByText(name, { exact: true })).toBeVisible()
    await expect(clubLogo).toHaveCount(0)
  } finally {
    await member.context.close()
  }
})
