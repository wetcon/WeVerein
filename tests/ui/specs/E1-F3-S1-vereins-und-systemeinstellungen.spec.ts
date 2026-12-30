import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 Vereins- und Systemeinstellungen', () => {
  test('Stammdaten können gespeichert werden', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()

    await page.getByLabel('Vereinsname').fill('UI Testverein Aktualisiert')
    await page.getByLabel('Abkürzung').fill('UIT')
    await page.getByLabel('Zeitzone').fill('Europe/Berlin')
    await page.getByRole('button', { name: 'Änderungen speichern' }).click()

    await expect(page.getByRole('status')).toContainText('Vereinsdaten wurden gespeichert.')
    await expect(page.getByLabel('Vereinsname')).toHaveValue('UI Testverein Aktualisiert')
  })

  test('SEPA-Gläubigerangaben können als Eingabefelder gespeichert werden', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()

    await expect(page.getByLabel('Systemeinstellungen (JSON)')).toHaveCount(0)
    await page.getByLabel('Gläubiger-ID').fill('DE98ZZZ09999999999')
    await page.getByLabel('Gläubiger-IBAN').fill('DE89 3704 0044 0532 0130 00')
    await page.getByLabel('Gläubigername').fill('UI Testverein SEPA')
    await page.getByLabel('Gläubiger-BIC').fill('GENODEF1XXX')
    await page.getByLabel('Vorabfrist in Kalendertagen').fill('21')
    await page.getByRole('button', { name: 'Änderungen speichern' }).click()

    await expect(page.getByRole('status')).toContainText('Vereinsdaten wurden gespeichert.')
    await page.reload()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    await expect(page.getByLabel('Gläubiger-ID')).toHaveValue('DE98ZZZ09999999999')
    await expect(page.getByLabel('Gläubiger-IBAN')).toHaveValue('DE89370400440532013000')
    await expect(page.getByLabel('Gläubigername')).toHaveValue('UI Testverein SEPA')
    await expect(page.getByLabel('Gläubiger-BIC')).toHaveValue('GENODEF1XXX')
    await expect(page.getByLabel('Vorabfrist in Kalendertagen')).toHaveValue('21')
  })

  test('Organisationen als Mitglieder nur ohne bestehende Organisationsmitglieder abschaltbar', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()

    const toggle = page.getByRole('checkbox', { name: 'Organisationen als Mitglieder zulassen' })
    await expect(toggle).toBeChecked()
    await toggle.uncheck()
    await page.getByRole('button', { name: 'Änderungen speichern' }).click()

    await expect(page.getByRole('alert')).toContainText('nicht deaktiviert werden')
    await expect(toggle).toBeChecked()
    const response = await page.request.get('/api/organization')
    const organization = await response.json() as { settings: { allowOrganizationMembers?: boolean } }
    expect(organization.settings.allowOrganizationMembers).toBe(true)
  })

  test('Konto ohne Administrationsschreibrecht sieht keine Änderungsaktion', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()

    await expect(page.getByRole('heading', { name: 'Vereinsdaten.' })).toBeVisible()
    await expect(page.getByLabel('Vereinsname')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'Änderungen speichern' })).toHaveCount(0)
  })
})
