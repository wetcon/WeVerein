import { expect, test } from '../fixtures/test'
import { openMemberPortal } from '../pages/MemberPortalPage'
import { MembersListPage } from '../pages/MembersListPage'

/** Prüft Bereichswechsel und Abmeldung im Profil sowie getrennte Sitzungen beider Bereiche. */
test('Profil- und Kopfaktionen wechseln den Bereich und melden nur das Mitglied ab', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const member = await openMemberPortal(browser, page, 'ada@example.invalid')
  try {
    const portal = member.page
    await portal.setViewportSize({ width: 320, height: 640 })
    const profileTab = portal.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Profil' })
    const memberHeader = portal.getByRole('banner', { name: 'Kopf der Mitglieder-App' })
    const adminHeader = portal.getByRole('banner', { name: 'Kopf der Vereinsverwaltung' })
    const logout = portal.getByRole('button', { name: 'Abmelden' })
    const administration = portal.getByRole('link', { name: 'Zur Administration' })
    const membership = adminHeader.getByRole('link', { name: 'Zum Mitgliederbereich' })
    const helpUrl = 'https://weverein.de/help/'
    const memberHelpUrl = 'https://weverein.de/help/index.html#einstieg-2-mitglieder-app'

    await expect(logout).toHaveCount(0)
    await expect(memberHeader.getByRole('link', { name: 'Hilfe' })).toHaveAttribute('href', memberHelpUrl)
    await expect(memberHeader.getByRole('link', { name: 'Hilfe' })).toHaveAttribute('target', '_blank')
    await profileTab.click()
    await expect(memberHeader.getByRole('heading', { name: 'Profil' })).toBeFocused()
    await expect(portal.getByRole('main').getByRole('link', { name: 'Hilfe' })).toHaveAttribute('href', memberHelpUrl)
    await expect(portal.getByRole('button', { name: 'Als App installieren' })).toBeVisible()
    await expect(administration.locator('svg').first()).toBeVisible()
    await expect(logout.locator('svg').first()).toBeVisible()
    await portal.getByRole('button', { name: /^Kontaktdaten/ }).click()
    await expect(memberHeader.getByRole('heading', { name: 'Kontaktdaten' })).toBeVisible()
    const nav = portal.getByRole('navigation', { name: 'Mitgliederbereich' })
    const navRect = await nav.boundingBox()
    const memberMain = portal.locator('.member-app__layout')
    await expect.poll(async () => {
      await memberMain.evaluate((element) => element.scrollTo(0, 600))
      return memberMain.evaluate((element) => element.scrollTop)
    }).toBeGreaterThan(0)
    expect((await nav.boundingBox())?.y).toBeCloseTo(navRect!.y, 0)
    await expect(memberHeader.getByRole('button', { name: 'Zurück', exact: true })).toBeInViewport()
    await portal.goBack()
    await expect(memberHeader.getByRole('heading', { name: 'Profil' })).toBeFocused()
    expect(await portal.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)

    await administration.click()
    await expect(portal.getByRole('heading', { name: 'Anmelden.' })).toBeVisible()
    await expect(membership.locator('svg')).toBeVisible()
    await expect(adminHeader.getByRole('link', { name: 'Hilfe' })).toHaveAttribute('href', helpUrl)
    await expect(adminHeader.getByRole('button', { name: 'Als App installieren' })).toBeVisible()
    await portal.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await portal.getByLabel('Passwort', { exact: true }).fill('TestPassword123!')
    await portal.getByRole('button', { name: 'Anmelden', exact: true }).click()
    await expect(portal.getByRole('heading', { name: /^Willkommen beim / })).toBeVisible()
    await expect(adminHeader.getByRole('link', { name: 'Hilfe' })).toHaveAttribute('href', helpUrl)
    await expect(adminHeader.getByRole('button', { name: 'Als App installieren' })).toBeVisible()

    await membership.click()
    await profileTab.click()
    await logout.click()
    await expect(portal.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
    await expect(logout).toHaveCount(0)
    await administration.click()
    await expect(portal.getByRole('heading', { name: /^Willkommen beim / })).toBeVisible()
    await membership.click()
    await expect(portal.getByRole('heading', { name: 'Mitgliederanmeldung.' })).toBeVisible()
  } finally {
    await member.context.close()
  }
})
