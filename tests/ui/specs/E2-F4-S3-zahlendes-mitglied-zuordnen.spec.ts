// Story: E2 Mitglieder und Mitgliedschaften/F4 Beiträge und Datenübernahme/S3 Zahlendes Mitglied zuordnen.md
// Gruppe „Mitglied als Zahler zuordnen“: AK 1.
// Gruppe „Externen Zahler zuordnen“: AK 9, 11.
// Serverseitige Regeln, Persistenz und Mitgliederbereich werden gesondert geprüft.
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { ContributionsPage } from '../pages/ContributionsPage'

test.describe('S3 Zahlendes Mitglied zuordnen', () => {
  /**
   * Deckt ab:
   * - AK 1: Berechtigte Administrierende können einem Mitglied ein anderes zahlendes Mitglied zuordnen.
   */
  test('Mitglied als Zahler zuordnen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const contributions = new ContributionsPage(page)
    await contributions.open()
    await contributions.selectMember('Ada Lovelace')
    await page.getByLabel('Mitglied suchen').fill('Grace')
    await page.getByRole('button', { name: 'Mitglieder suchen' }).click()
    await page.getByLabel('Zahlungszuordnung').selectOption('member')
    await page.getByLabel('Zahler auswählen').selectOption({ label: 'Grace Hopper' })
    await page.getByRole('button', { name: 'Zahler speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Zahlendenzuordnung wurde gespeichert' })).toBeVisible()
    await expect(page.getByLabel('Zahler auswählen')).toHaveValue('10000000-0000-0000-0000-000000000009')
  })

  /** Prüft die direkte Zuordnung und die Rückkehr zur Selbstzahlung im Mitgliederprofil (AK 18). */
  test('Zahler direkt im Mitgliederprofil ändern', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await members.search('Ada Lovelace')
    await members.openProfile('Ada Lovelace')

    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    const payerLink = profile.getByRole('link', { name: 'Grace Hopper' })
    const changePayer = profile.getByRole('button', { name: 'Zahlendes Mitglied ändern' })
    const savePayer = profile.getByRole('button', { name: 'Zahler speichern' })
    await changePayer.click()
    await expect(savePayer).toBeDisabled()
    await profile.getByLabel('Zahlendes Mitglied suchen').fill('Grace')
    await profile.getByRole('button', { name: 'Mitglieder suchen' }).click()
    await profile.getByLabel('Zahler auswählen').selectOption('10000000-0000-0000-0000-000000000009')
    await savePayer.click()
    await expect(payerLink).toBeVisible()
    await page.reload()
    await expect(payerLink).toBeVisible()

    await changePayer.click()
    await profile.getByLabel('Zahler auswählen').selectOption({ label: 'Selbstzahlung' })
    await savePayer.click()
    await expect(profile.getByText('Selbstzahlung', { exact: true })).toBeVisible()
    await page.reload()
    await expect(profile.getByText('Selbstzahlung', { exact: true })).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 12: Das Mitgliederprofil zeigt das zahlende Mitglied oder die Selbstzahlung.
   * - AK 13: Das Mitgliederprofil zeigt die Mitglieder, für die das Mitglied zahlt.
   * - AK 14: Die Mitgliederliste kennzeichnet Mitglieder, die als Zahler für andere auftreten.
   * - AK 15: Das Löschen eines Mitglieds, das für andere zahlt, wird verhindert.
   * - AK 16: Das Mitgliederprofil zeigt ein zugeordnetes zahlendes Mitglied als Link auf dessen Mitgliederprofil.
   * - AK 17: Das Mitgliederprofil zeigt jedes Mitglied, für das das Mitglied zahlt, als Link auf dessen Mitgliederprofil.
   */
  test('Zahler für andere im Profil und in der Liste sichtbar', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const contributions = new ContributionsPage(page)
    await contributions.open()
    await contributions.selectMember('Ada Lovelace')
    await page.getByLabel('Mitglied suchen').fill('Grace')
    await page.getByRole('button', { name: 'Mitglieder suchen' }).click()
    await page.getByLabel('Zahlungszuordnung').selectOption('member')
    await page.getByLabel('Zahler auswählen').selectOption({ label: 'Grace Hopper' })
    await page.getByRole('button', { name: 'Zahler speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Zahlendenzuordnung wurde gespeichert' })).toBeVisible()
    await page.getByRole('button', { name: 'Mitglieder', exact: true }).click()
    await members.search('Grace')
    await expect(members.memberRow('Grace Hopper')).toContainText('Zahlt für andere')
    await members.openProfile('Grace Hopper')
    const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
    await expect(profile.locator('dl div').filter({ hasText: /^Zahlt für andere Mitglieder/ })).toContainText('Ada Lovelace')
    const paidForLink = profile.getByRole('link', { name: 'Ada Lovelace' })
    await expect(paidForLink).toBeVisible()
    await paidForLink.click()
    await expect(page.getByRole('heading', { name: 'Ada Lovelace.' })).toBeVisible()
    const payerLink = page.getByRole('region', { name: 'Mitgliederprofil' }).getByRole('link', { name: 'Grace Hopper' })
    await expect(payerLink).toBeVisible()
    await payerLink.click()
    await expect(page.getByRole('heading', { name: 'Grace Hopper.' })).toBeVisible()
    await page.getByRole('region', { name: 'Mitgliederprofil' }).getByRole('button', { name: 'Mitglied löschen' }).click()
    const deleteDialog = page.getByRole('dialog')
    const failedDeletePromise = page.waitForResponse((response) =>
      response.url().includes('/api/recycle-bin/Member/') && response.request().method() === 'DELETE')
    await deleteDialog.getByRole('button', { name: 'Mitglied löschen' }).click()
    const failedDelete = await failedDeletePromise
    expect(failedDelete.status()).toBe(409)
    await expect(deleteDialog.getByRole('alert')).toContainText('Zahler für andere Mitglieder')
  })

  /**
   * Deckt ab:
   * - AK 9: Berechtigte Administrierende können einem Mitglied einen externen Zahler derselben Organisation zuordnen.
   */
  test('Externen Zahler zuordnen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const contributions = new ContributionsPage(page)
    await contributions.open()
    await contributions.selectMember('Ada Lovelace')
    await page.getByLabel('Name des externen Zahlers').fill('Externer Zahler')
    await page.getByRole('button', { name: 'Externen Zahler anlegen' }).click()
    await expect(page.getByLabel('Zahler auswählen').getByRole('option', { name: 'Externer Zahler', exact: true })).toHaveCount(1)
    await page.getByRole('button', { name: 'Zahler speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Zahlendenzuordnung wurde gespeichert' })).toBeVisible()
    await expect(page.getByLabel('Zahlungszuordnung')).toHaveValue('external')
  })
})
