import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 E-Mail-Versand (SMTP)', () => {
  /** Prüft die UI-Einstellung, den schreibgeschützten Passwortstatus und die verschlüsselte Speicherung. */
  test('SMTP-Einstellungen der Organisation speichern ohne Passwort zurückzugeben', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'E-Mail-Versand (SMTP)' })).toBeVisible()
    await page.getByLabel('SMTP-Host').fill('smtp.ui-test.example')
    await page.getByLabel('Port').fill('2525')
    await page.getByLabel('Absenderadresse').fill('verein@ui-test.example')
    await page.getByLabel('Öffentliche Basis-URL').fill('https://ui-test.example')
    await page.getByLabel('Benutzername').fill('smtp-user')
    await page.getByLabel('SMTP-Passwort').fill('TestSecret123!')
    await page.getByRole('button', { name: 'SMTP-Einstellungen speichern' }).click()
    await expect(page.getByRole('status')).toContainText('SMTP-Einstellungen wurden gespeichert.')
    await expect(page.getByLabel('SMTP-Passwort')).toHaveValue('')
    await expect(page.getByLabel('SMTP-Passwort')).toHaveAttribute('placeholder', /Passwort ist gesetzt/)

    const response = await page.request.get('/api/organization/smtp-settings')
    expect(response.ok()).toBeTruthy()
    const body = await response.json() as Record<string, unknown>
    expect(body.hasPassword).toBe(true)
    expect(body.host).toBe('smtp.ui-test.example')
    expect(JSON.stringify(body)).not.toContain('TestSecret123!')

    await page.reload()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    await expect(page.getByLabel('SMTP-Host')).toHaveValue('smtp.ui-test.example')
    await expect(page.getByLabel('SMTP-Passwort')).toHaveValue('')
    await expect(page.getByLabel('SMTP-Passwort')).toHaveAttribute('placeholder', /Passwort ist gesetzt/)
  })

  /** Stellt sicher, dass Konten ohne Administrationsschreibrecht keine SMTP-Werte ändern können. */
  test('SMTP-Felder sind ohne Administrationsschreibrecht schreibgeschützt', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    await expect(page.getByLabel('SMTP-Host')).toBeDisabled()
    await expect(page.getByLabel('SMTP-Passwort')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'SMTP-Einstellungen speichern' })).toHaveCount(0)
  })
})
