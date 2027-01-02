// Stories: E8 Dateien, Mitgliederbereich und App/F2 S2 Eigene Daten und Mitgliedsanträge bearbeiten, S4 SEPA-Mandat online erteilen, S11 Mitgliedsausweis anzeigen; F3 S2 Mitgliederliste im Portal ausschließen
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal, submitMemberRequest } from '../pages/MemberPortalPage'

test.describe('E8 Mitgliederbereich', () => {
  /** Deckt eigene Daten, Anträge, Datenschutz und Online-Mandat ab. */
  test('Eigene Daten pflegen, Antrag genehmigen und SEPA-Mandat nutzen', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const settingsResponse = await page.request.patch('/api/organization', {
      data: {
        settings: {
          allowOrganizationMembers: true,
          portalMemberDirectoryEnabled: true,
          portalMemberDirectoryFields: ['firstName', 'lastName'],
        },
      },
    })
    expect(settingsResponse.ok()).toBeTruthy()

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Profil')
    try {
      const portal = ada.page
      const back = portal.getByRole('button', { name: 'Zurück', exact: true })
      const contactRow = portal.getByRole('button', { name: /^Kontaktdaten/ })
      await portal.evaluate(() => history.replaceState({ memberRoute: { tab: 'profile', view: 'directory' }, memberDepth: 0 }, ''))
      await portal.reload()
      await expect(contactRow).toBeVisible()
      await expect(portal.getByText(/^Mitgliedsnummer/)).toBeVisible()
      const cardRow = portal.getByRole('button', { name: /^Mitgliedsausweis/ })
      await expect(cardRow).toBeVisible()
      await cardRow.click()
      const cardRegion = portal.getByRole('region', { name: 'Mitgliedsausweis und QR-Code' })
      await expect(cardRegion).toBeVisible()
      await expect(cardRegion.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })).toBeVisible()
      await cardRegion.getByRole('button', { name: 'Zur Prüfung anzeigen' }).click()
      const checkRegion = portal.getByRole('region', { name: 'Prüfansicht' })
      await expect(checkRegion.getByRole('img', { name: 'QR-Code zur Prüfung des Ausweises' })).toBeVisible()
      await checkRegion.getByRole('button', { name: 'Schließen' }).click()
      await expect(cardRegion).toBeVisible()
      await back.click()
      await contactRow.click()
      const profileRegion = portal.getByRole('region', { name: 'Kontaktdaten' })
      await expect(profileRegion.getByLabel('Vorname')).toBeDisabled()
      await profileRegion.getByLabel('Telefon', { exact: true }).fill('+49 12345')
      await profileRegion.getByRole('button', { name: 'Eigene Daten speichern' }).click()
      await expect(portal.getByRole('status').filter({ hasText: 'Die eigenen Daten wurden gespeichert.' })).toBeVisible()

      await back.click()
      await portal.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
      await portal.getByLabel('E-Mail-Benachrichtigungen').uncheck()
      await portal.getByRole('button', { name: 'Einstellungen speichern' }).click()
      await expect(portal.getByRole('status').filter({ hasText: 'Die Einstellungen wurden gespeichert.' })).toBeVisible()
      await portal.reload()
      await expect(portal.getByLabel('E-Mail-Benachrichtigungen')).not.toBeChecked()
      await back.click()
      await contactRow.click()
      await expect(profileRegion.getByLabel('Telefon', { exact: true })).toHaveValue('+49 12345')
      await back.click()

      await portal.getByRole('button', { name: 'Anträge', exact: true }).click()
      const requestList = portal.getByRole('region', { name: 'Eigene Anträge' })
      await submitMemberRequest(portal, 'Datenänderung', 'Bitte aktualisieren', '0170 555')
      await expect(portal.getByRole('status').filter({ hasText: 'Der Antrag wurde eingereicht.' })).toBeVisible()
      const request = requestList.getByRole('listitem').filter({ hasText: 'Datenänderung' })
      await expect(request).toContainText('Offen')
      await submitMemberRequest(portal, 'Auslagenersatz', 'Fahrt zum Turnier', undefined, { amount: '45,50' })
      const expense = requestList.getByRole('listitem').filter({ hasText: 'Auslagenersatz' })
      await expect(expense).toContainText('Fahrt zum Turnier')
      await expect(expense).toContainText('45,50')
      const receipt = expense.getByRole('link', { name: 'beleg.pdf' })
      await expect(receipt).toBeVisible()
      const receiptHref = (await receipt.getAttribute('href')) ?? ''
      expect(receiptHref).not.toBe('')
      expect((await portal.request.get(receiptHref)).headers()['x-content-type-options']).toBe('nosniff')
      await back.click()
      await contactRow.click()
      await expect(profileRegion.getByLabel('Mobil', { exact: true })).toHaveValue('')
      await back.click()
      await expect(portal.getByRole('button', { name: 'Mitgliederliste', exact: true })).toHaveCount(0)
      expect((await portal.request.get('/api/member-access/member-directory')).status()).toBe(404)

      await portal.getByRole('button', { name: 'Beiträge', exact: true }).click()
      const paymentRegion = portal.getByRole('region', { name: 'Bankverbindung und SEPA-Mandat' })
      await paymentRegion.getByLabel('IBAN').fill('DE00000000000000000000')
      await paymentRegion.getByLabel('Kontoinhaber').fill('Ada Lovelace')
      await paymentRegion.getByRole('button', { name: 'Bankverbindung speichern' }).click()
      await expect(portal.getByRole('alert')).toContainText('Die IBAN ist ungültig.')
      await paymentRegion.getByLabel('IBAN').fill('DE89370400440532013000')
      await paymentRegion.getByRole('button', { name: 'Bankverbindung speichern' }).click()
      await expect(portal.getByRole('status').filter({ hasText: 'Die Bankverbindung wurde gespeichert.' })).toBeVisible()
      await expect(paymentRegion).toContainText('DE89370400440532013000')
      await paymentRegion.getByRole('button', { name: 'SEPA-Mandat erteilen' }).click()
      await expect(portal.getByRole('status').filter({ hasText: 'Das SEPA-Mandat wurde erteilt.' })).toBeVisible()
      await expect(paymentRegion).toContainText('Status: Aktiv')
      await expect(paymentRegion).toContainText('Nachweis gespeichert')

      await members.openProfile('Ada Lovelace')
      const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
      await profile.getByRole('tab', { name: 'Zugang' }).click()
      await expect(profile).toContainText('Bitte aktualisieren')
      await expect(profile).toContainText('Fahrt zum Turnier')
      const adminReceipt = profile.getByRole('link', { name: 'beleg.pdf' })
      await expect(adminReceipt).toBeVisible()
      const adminHref = (await adminReceipt.getAttribute('href')) ?? ''
      expect(adminHref).not.toBe('')
      const download = await page.request.get(adminHref)
      expect(download.ok()).toBeTruthy()
      expect(download.headers()['cache-control']).toContain('no-store')
      await profile.getByRole('listitem').filter({ hasText: 'Datenänderung' }).getByRole('button', { name: 'Genehmigen' }).click()
      await expect(profile.getByRole('status').filter({ hasText: 'Der Antrag wurde genehmigt.' })).toBeVisible()

      await portal.reload()
      await portal.getByRole('button', { name: 'Profil', exact: true }).click()
      await contactRow.click()
      await expect(profileRegion.getByLabel('Mobil', { exact: true })).toHaveValue('0170 555')
      await back.click()
      const requestRow = portal.getByRole('button', { name: /^Anträge/ })
      await requestRow.scrollIntoViewIfNeeded()
      await expect(requestRow).toBeVisible()
      await requestRow.click()
      await expect(request).toContainText('Genehmigt')
    } finally {
      await ada.context.close()
    }
  })
})
