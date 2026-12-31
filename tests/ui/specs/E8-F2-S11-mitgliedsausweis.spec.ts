// Stories: E8 Dateien, Mitgliederbereich und App/F2 S11 Mitgliedsausweis anzeigen, S12 Mitgliedsausweis prüfen
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

test.describe('E8 Mitgliedsausweis', () => {
  /** Öffnet den Ausweis, zeigt die Prüfansicht und prüft den QR-Pfad öffentlich. */
  test('Mitgliedsausweis anzeigen und prüfen', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Profil')
    try {
      const portal = ada.page
      const back = portal.getByRole('button', { name: 'Zurück', exact: true })
      await portal.getByRole('button', { name: /^Mitgliedsausweis/ }).click()
      const card = portal.getByRole('region', { name: 'Mitgliedsausweis und QR-Code' })
      await expect(portal.getByRole('heading', { level: 1, name: 'Mitgliedsausweis' })).toBeVisible()
      await expect(card.getByRole('heading', { level: 3, name: 'MITGLIEDSAUSWEIS' })).toBeVisible()
      await expect(card.getByRole('heading', { level: 2, name: /Ada Lovelace/ })).toBeVisible()
      await expect(back).toBeVisible()
      await expect(card.getByText('GÜLTIG BIS')).toBeVisible()
      const qr = card.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })
      await expect(qr).toBeVisible()

      const cardResponse = await portal.request.get('/api/member-access/membership-card')
      expect(cardResponse.ok()).toBeTruthy()
      const cardData = await cardResponse.json() as { active: boolean; verificationUrl: string | null; organizationName: string; displayName: string; memberNumber: number | null }
      expect(cardData.active).toBeTruthy()
      expect(cardData.verificationUrl).toMatch(/^ausweis\//)
      expect(cardData.organizationName).toBeTruthy()
      expect(cardData.displayName).toBeTruthy()
      expect(cardData.memberNumber).not.toBeNull()
      expect(cardResponse.headers()['cache-control']).toContain('no-store')

      const publicToken = cardData.verificationUrl!.split('/')[1]
      const publicResponse = await page.request.get(`/api/public/membership-cards/${publicToken}`)
      expect(publicResponse.ok()).toBeTruthy()
      expect(publicResponse.headers()['x-robots-tag']).toBe('noindex')
      expect(publicResponse.headers()['cache-control']).toContain('no-store')
      const publicData = await publicResponse.json() as Record<string, unknown>
      expect(publicData.active).toBe(true)
      expect(Object.keys(publicData).sort()).toEqual(['active', 'displayName', 'memberNumber', 'organizationName', 'validUntil'])
      const missing = await page.request.get('/api/public/membership-cards/ungueltig')
      expect(missing.status()).toBe(404)

      await card.getByRole('button', { name: 'Zur Prüfung anzeigen' }).click()
      const check = portal.getByRole('region', { name: 'Prüfansicht' })
      await expect(portal.getByRole('heading', { name: 'Prüfansicht' })).toBeVisible()
      const large = check.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })
      await expect(large).toBeVisible()
      const box = await large.boundingBox()
      expect(box?.width ?? 0).toBeGreaterThanOrEqual(240)
      expect(box?.height ?? 0).toBeGreaterThanOrEqual(240)
      await check.getByRole('button', { name: 'Schließen' }).click()
      await expect(portal.getByRole('heading', { level: 1, name: 'Mitgliedsausweis' })).toBeVisible()
      await expect(card.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })).toBeVisible()
      await back.click()
      await expect(portal.getByRole('button', { name: /^Mitgliedsausweis/ })).toBeVisible()

      const unknown = await browser.newPage()
      try {
        await unknown.goto(`/ausweis/${publicToken}`)
        await expect(unknown.getByRole('heading', { name: 'Ausweisprüfung' })).toBeVisible()
        await expect(unknown.getByText('Gültig', { exact: true })).toBeVisible()
        await expect(unknown.getByText(/^MITGLIEDSNUMMER/)).toBeVisible()
      } finally {
        await unknown.close()
      }
    } finally {
      await ada.context.close()
    }
  })
})
