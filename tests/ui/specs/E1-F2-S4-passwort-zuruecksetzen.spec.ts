import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

const neutralMessage = 'Wenn zu dieser Adresse ein Konto besteht, wurde eine E-Mail mit einem Link zum Zurücksetzen versendet.'

/** Wandelt den Reset-Link aus der Testmail in eine Adresse auf dem laufenden Testserver um. */
function localLink(link: string, base: string) {
  const parsed = new URL(link)
  return new URL(`${parsed.pathname}${parsed.search}`, base).toString()
}

test.describe('S4 Passwort zurücksetzen', () => {
  /** Prüft neutrale Anforderung, 320-px-Darstellung, Passwortregeln, neuen Login, Sitzungsende und maskiertes Protokoll. */
  test('Passwort der Vereinsverwaltung zurücksetzen', async ({ page, browser }) => {
    await page.goto('/')
    const existingContext = await browser.newContext()
    const existingPage = await existingContext.newPage()
    await existingPage.goto(new URL('/', page.url()).toString())
    await existingPage.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await existingPage.getByLabel('Passwort').fill('TestPassword123!')
    await existingPage.getByRole('button', { name: 'Anmelden' }).click()
    await existingPage.getByRole('heading', { name: /Willkommen beim/ }).waitFor()
    await expect(page.getByRole('link', { name: 'Passwort vergessen?' })).toBeVisible()
    await page.getByRole('link', { name: 'Passwort vergessen?' }).click()
    await expect(page.getByRole('heading', { name: 'Passwort zurücksetzen.' })).toBeVisible()
    await page.getByLabel('E-Mail-Adresse').fill('unbekannt@example.invalid')
    await page.getByRole('button', { name: 'Link zum Zurücksetzen senden' }).click()
    await expect(page.getByRole('status').filter({ hasText: neutralMessage })).toBeVisible()
    expect((await page.request.get('/api/testdata/password-reset?email=unbekannt%40example.invalid')).status()).toBe(404)

    await page.getByRole('button', { name: 'Zur Anmeldung' }).click()
    await expect(page.getByRole('heading', { name: 'Anmelden.' })).toBeVisible()
    await page.getByRole('link', { name: 'Passwort vergessen?' }).click()
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByRole('button', { name: 'Link zum Zurücksetzen senden' }).click()
    await expect(page.getByRole('status').filter({ hasText: neutralMessage })).toBeVisible()
    const tokenResponse = await page.request.get('/api/testdata/password-reset?email=admin%40example.invalid')
    expect(tokenResponse.ok()).toBeTruthy()
    const { token, link } = await tokenResponse.json() as { token: string; link: string }
    expect(token).toMatch(/^[A-Fa-f0-9]{64}$/)
    const resetUrl = localLink(link, page.url())

    await page.setViewportSize({ width: 320, height: 800 })
    await page.goto(resetUrl)
    await expect(page.getByRole('heading', { name: 'Passwort zurücksetzen.' })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
    await page.getByLabel('Neues Passwort').fill('NeuesAdminPasswort1!')
    await page.getByLabel('Passwort bestätigen').fill('AnderesPasswort1!')
    await page.getByRole('button', { name: 'Passwort speichern' }).click()
    await expect(page.getByRole('alert')).toContainText('Die Passwörter stimmen nicht überein.')
    await page.getByLabel('Passwort bestätigen').fill('NeuesAdminPasswort1!')
    await page.getByRole('button', { name: 'Passwort speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Ihr Passwort wurde geändert.' })).toBeVisible()
    await existingPage.reload()
    await expect(existingPage.getByRole('heading', { name: 'Anmelden.' })).toBeVisible()
    await existingContext.close()

    await page.getByRole('button', { name: 'Zur Anmeldung' }).click()
    await expect(page.getByRole('heading', { name: 'Anmelden.' })).toBeVisible()
    await page.setViewportSize({ width: 1280, height: 800 })
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await expect(page.getByRole('alert')).toContainText('Anmeldung fehlgeschlagen')
    await page.getByLabel('Passwort').fill('NeuesAdminPasswort1!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: /Willkommen beim/ }).waitFor()

    const logsResponse = await page.request.get('/api/email-logs?module=administration&page=1&pageSize=25')
    expect(logsResponse.ok()).toBeTruthy()
    const logs = await logsResponse.json() as { items: { recipient: string; subject: string; body: string | null }[] }
    const log = logs.items.find((item) => item.recipient === 'admin@example.invalid' && item.subject.includes('Passwort'))
    expect(log).toBeTruthy()
    expect(log!.body).not.toContain(token)
    expect(log!.body).toContain('[Link geschwärzt]')

    await page.goto(resetUrl)
    await page.getByLabel('Neues Passwort').fill('NochEinPasswort1!')
    await page.getByLabel('Passwort bestätigen').fill('NochEinPasswort1!')
    await page.getByRole('button', { name: 'Passwort speichern' }).click()
    await expect(page.getByRole('alert')).toContainText('Der Link ist ungültig oder abgelaufen.')
    await page.getByRole('button', { name: 'Neuen Link anfordern' }).click()
    await expect(page.getByRole('heading', { name: 'Passwort zurücksetzen.' })).toBeVisible()
    await expect(page.getByLabel('E-Mail-Adresse')).toBeVisible()
  })

  /** Prüft den getrennten Mitglieder-Reset, die neutrale Meldung, das Sitzungsende und die schmale Ansicht. */
  test('Passwort im Mitgliederbereich zurücksetzen und Sitzung beenden', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    const anonymous = await browser.newContext()
    const portal = await anonymous.newPage()
    try {
      await portal.setViewportSize({ width: 320, height: 800 })
      await portal.goto(new URL('/?mitgliederbereich=1', page.url()).toString())
      await expect(portal.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
      expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
      await portal.getByRole('link', { name: 'Passwort vergessen?' }).click()
      await expect(portal.getByRole('heading', { name: 'Passwort zurücksetzen.' })).toBeVisible()
      expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
      await portal.getByLabel('E-Mail-Adresse').fill('ada@example.invalid')
      await portal.getByRole('button', { name: 'Link zum Zurücksetzen senden' }).click()
      await expect(portal.getByRole('status').filter({ hasText: neutralMessage })).toBeVisible()
      const tokenResponse = await page.request.get('/api/testdata/password-reset?email=ada%40example.invalid')
      expect(tokenResponse.ok()).toBeTruthy()
      const { link } = await tokenResponse.json() as { token: string; link: string }
      expect(link).toContain('mitgliederbereich=1')
      const resetUrl = localLink(link, portal.url())

      await portal.goto(resetUrl)
      await expect(portal.getByRole('heading', { name: 'Passwort zurücksetzen.' })).toBeVisible()
      expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)
      await portal.getByLabel('Neues Passwort').fill('NeuesMitgliedPasswort1!')
      await portal.getByLabel('Passwort bestätigen').fill('NeuesMitgliedPasswort1!')
      await portal.getByRole('button', { name: 'Passwort speichern' }).click()
      await expect(portal.getByRole('status').filter({ hasText: 'Ihr Passwort wurde geändert.' })).toBeVisible()

      await member.page.reload()
      await expect(member.page.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
      await portal.getByRole('button', { name: 'Zur Anmeldung' }).click()
      await expect(portal.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
      await portal.getByLabel('E-Mail').fill('ada@example.invalid')
      await portal.getByLabel('Passwort').fill('TestPassword123!')
      await portal.getByRole('button', { name: 'Anmelden' }).click()
      await expect(portal.getByRole('alert')).toContainText('Anmeldung fehlgeschlagen')
      await portal.getByLabel('Passwort').fill('NeuesMitgliedPasswort1!')
      await portal.getByRole('button', { name: 'Anmelden' }).click()
      await expect(portal.getByRole('region', { name: 'Nächster Termin' })).toBeVisible()
    } finally {
      await anonymous.close()
      await member.context.close()
    }
  })
})
