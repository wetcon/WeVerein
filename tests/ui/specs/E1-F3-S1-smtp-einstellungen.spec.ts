import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S1 E-Mail-Versand (SMTP)', () => {
  /** Prüft die UI-Einstellung, den schreibgeschützten Passwortstatus und die verschlüsselte Speicherung. */
  test('SMTP-Einstellungen der Organisation speichern ohne Passwort zurückzugeben', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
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
    await page.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
    await expect(page.getByLabel('SMTP-Host')).toHaveValue('smtp.ui-test.example')
    await expect(page.getByLabel('SMTP-Passwort')).toHaveValue('')
    await expect(page.getByLabel('SMTP-Passwort')).toHaveAttribute('placeholder', /Passwort ist gesetzt/)
  })

  /** Prüft, dass VAPID-Schlüssel im Bereich Benachrichtigungen lesbar bzw. änderbar sind und der private Schlüssel geheim bleibt. */
  test('Web-Push-Einstellungen im Bereich Benachrichtigungen speichern', async ({ page }) => {
    const publicKey = 'BASv9XqGH09_GWZ3w0QT3tm8CBSWgceuinyiCLG7KrI7drZsFbX69IcZc5_qJiOTN2DP4ZYY2wuuxJwoLagXLy4G'
    const privateKey = 'xBjk6l8fxD-dAxU_GxrOo-8rqBTlyDIK-8zTL_VLvZ8'
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Web Push (VAPID)' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'E-Mail-Versand (SMTP)' })).toBeVisible()
    await page.getByLabel('Öffentlicher Schlüssel (Public Key)').fill(publicKey)
    await page.getByLabel('Privater Schlüssel (Private Key)').fill(privateKey)
    await page.getByLabel('Kontaktadresse (Subject)').fill('mailto:verein@ui-test.example')
    await page.getByRole('button', { name: 'Web-Push-Einstellungen speichern' }).click()
    await expect(page.getByRole('status')).toContainText('Web-Push-Einstellungen wurden gespeichert.')
    await expect(page.getByLabel('Öffentlicher Schlüssel (Public Key)')).toHaveValue(publicKey)
    await expect(page.getByLabel('Privater Schlüssel (Private Key)')).toHaveValue('')
    await expect(page.getByLabel('Privater Schlüssel (Private Key)')).toHaveAttribute('placeholder', /Schlüssel ist gesetzt/)

    const response = await page.request.get('/api/organization/web-push-settings')
    expect(response.ok()).toBeTruthy()
    const body = await response.json() as Record<string, unknown>
    expect(body.publicKey).toBe(publicKey)
    expect(body.hasPrivateKey).toBe(true)
    expect(body.isConfigured).toBe(true)
    expect(JSON.stringify(body)).not.toContain(privateKey)

    await page.reload()
    await page.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
    await expect(page.getByLabel('Öffentlicher Schlüssel (Public Key)')).toHaveValue(publicKey)
    await expect(page.getByLabel('Privater Schlüssel (Private Key)')).toHaveAttribute('placeholder', /Schlüssel ist gesetzt/)
    await page.getByLabel('Kontaktadresse (Subject)').fill('https://verein.ui-test.example/kontakt')
    await page.getByRole('button', { name: 'Web-Push-Einstellungen speichern' }).click()
    await expect(page.getByRole('status')).toContainText('Web-Push-Einstellungen wurden gespeichert.')
    await expect.poll(async () => (await (await page.request.get('/api/organization/web-push-settings')).json() as { subject?: string }).subject)
      .toBe('https://verein.ui-test.example/kontakt')
  })

  /** Stellt sicher, dass Konten ohne Administrationsschreibrecht keine SMTP- oder VAPID-Werte ändern können. */
  test('SMTP- und Web-Push-Felder sind ohne Administrationsschreibrecht schreibgeschützt', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await page.getByRole('button', { name: 'Administration', exact: true }).click()
    await page.getByRole('button', { name: 'Benachrichtigungen', exact: true }).click()
    await expect(page.getByLabel('SMTP-Host')).toBeDisabled()
    await expect(page.getByLabel('SMTP-Passwort')).toBeDisabled()
    await expect(page.getByLabel('Öffentlicher Schlüssel (Public Key)')).toBeDisabled()
    await expect(page.getByLabel('Privater Schlüssel (Private Key)')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'SMTP-Einstellungen speichern' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Web-Push-Einstellungen speichern' })).toHaveCount(0)
  })
})
