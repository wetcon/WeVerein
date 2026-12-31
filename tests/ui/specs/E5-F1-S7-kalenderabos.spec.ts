// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S7 Kalender abonnieren.md
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

test.describe('Kalenderabonnements', () => {
  /** Prüft die Linkverwaltung und den sitzungsunabhängigen lesenden Abruf. */
  test('Mitglied zeigt Links an und widerruft den persönlichen Kalender', async ({ page, browser, playwright, baseURL }) => {
    await new MembersListPage(page).signIn()
    for (const [title, visibility] of [['Öffentliches Fest', 'Public'], ['Interner Abend', 'Internal']]) {
      expect((await page.request.post('/api/events', { data: { title, visibility, startsAt: '2027-06-01T10:00:00Z', endsAt: '2027-06-01T11:00:00Z' } })).ok()).toBeTruthy()
    }
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    const anonymous = await playwright.request.newContext({ baseURL })
    try {
      await member.page.setViewportSize({ width: 320, height: 700 })
      await member.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      const section = member.page.getByRole('region', { name: 'Kalender abonnieren' })
      await expect(section).toContainText('Vom Web abonnieren')
      await expect(section).toContainText('Aus dem Internet')
      await section.getByRole('button', { name: 'Kalenderlinks anzeigen' }).click()
      const publicUrl = await section.getByLabel('Öffentlicher Kalenderlink').inputValue()
      await member.page.evaluate(() => {
        Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: (value: string) => { (window as unknown as { copiedLink: string }).copiedLink = value; return Promise.resolve() } } })
      })
      await section.getByRole('button', { name: 'Öffentlichen Link kopieren' }).click()
      await expect(section.getByRole('status')).toHaveText('Link kopiert.')
      expect(await member.page.evaluate(() => (window as unknown as { copiedLink: string }).copiedLink)).toBe(publicUrl)
      expect((await anonymous.get('/api/calendar-subscriptions')).status()).toBe(401)
      const publicFeed = await anonymous.get(publicUrl)
      expect(publicFeed.status()).toBe(200)
      expect(await publicFeed.text()).toContain('Öffentliches Fest')
      expect(await publicFeed.text()).not.toContain('Interner Abend')
      await section.getByRole('button', { name: 'Persönlichen Link erstellen' }).click()
      const personalUrl = await section.getByLabel('Persönlicher Kalenderlink').inputValue()
      await section.getByRole('button', { name: 'Persönlichen Link kopieren' }).click()
      await expect(section.getByRole('status')).toHaveText('Link kopiert.')
      expect(await member.page.evaluate(() => (window as unknown as { copiedLink: string }).copiedLink)).toBe(personalUrl)
      await member.page.evaluate(() => {
        Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: () => Promise.reject(new Error('unavailable')) } })
      })
      await section.getByRole('button', { name: 'Persönlichen Link kopieren' }).click()
      await expect(section.getByRole('alert')).toContainText('Kopieren nicht möglich')
      const personalFeed = await anonymous.get(personalUrl)
      expect(personalFeed.status()).toBe(200)
      expect(await personalFeed.text()).toContain('Interner Abend')
      await expect.poll(() => member.page.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
      member.page.once('dialog', dialog => dialog.accept())
      await section.getByRole('button', { name: 'Persönlichen Link widerrufen' }).click()
      await expect(section.getByRole('status')).toContainText('widerrufen')
      expect((await anonymous.get(personalUrl)).status()).toBe(404)
    } finally { await anonymous.dispose(); await member.context.close() }
  })
})
