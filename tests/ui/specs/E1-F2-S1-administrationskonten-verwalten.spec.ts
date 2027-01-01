import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test('Einladung annehmen aktiviert das Administrationskonto', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Administrierende', exact: true }).click()

  await page.getByLabel('E-Mail-Adresse', { exact: true }).fill('new.admin@example.invalid')
  await page.getByRole('button', { name: 'Einladung erstellen' }).click()
  await expect(page.getByRole('status')).toContainText('Die Einladung an new.admin@example.invalid wurde per E-Mail versendet.')
  const invitationUrl = await page.getByLabel('Einladungslink').inputValue()
  await page.goto(invitationUrl)

  await page.getByLabel('Passwort', { exact: true }).fill('Strong!Password123')
  await page.getByLabel('Passwort bestätigen').fill('Strong!Password123')
  await page.getByRole('button', { name: 'Einladung annehmen' }).click()

  await expect(page.getByRole('heading', { name: 'Konto aktiviert.' })).toBeVisible()
})

test('Administrationskonto nach Bestätigung löschen', async ({ page, playwright, baseURL }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  const api = page.request
  const invitationResponse = await api.post('/api/administrators/invitations', {
    data: { email: 'delete@example.invalid' },
  })
  expect(invitationResponse.status()).toBe(202)
  const invitation = await invitationResponse.json() as { invitationToken: string }
  expect((await api.post('/api/administrators/invitations/accept', {
    data: { token: invitation.invitationToken, password: 'Strong!Password123' },
  })).status()).toBe(204)

  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Administrierende', exact: true }).click()
  await expect(page.getByRole('row', { name: /admin@example\.invalid/ }).getByRole('button', { name: 'Löschen' })).toHaveCount(0)
  const row = page.getByRole('row', { name: /delete@example\.invalid/ })
  await expect(row).toBeVisible()
  await row.getByRole('button', { name: 'Löschen' }).click()
  const dialog = page.getByRole('dialog', { name: 'Administrationskonto löschen' })
  await expect(dialog).toContainText('delete@example.invalid')
  await dialog.getByRole('button', { name: 'Abbrechen' }).click()
  await expect(dialog).toBeHidden()
  await expect(row).toBeVisible()

  await row.getByRole('button', { name: 'Löschen' }).click()
  await dialog.getByRole('button', { name: 'Konto löschen' }).click()
  await expect(page.getByRole('status')).toContainText('Das Administrationskonto wurde gelöscht.')
  await expect(page.getByRole('row', { name: /delete@example\.invalid/ })).toHaveCount(0)

  const anonymous = await playwright.request.newContext({ baseURL })
  try {
    expect((await anonymous.post('/api/auth/login', {
      data: { email: 'delete@example.invalid', password: 'Strong!Password123', rememberMe: false },
    })).status()).toBe(401)
  } finally {
    await anonymous.dispose()
  }
})

test('Gelöschte Administrationsadresse kann erneut eingeladen werden und Einladung wird per E-Mail versendet', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  const api = page.request
  const invitationResponse = await api.post('/api/administrators/invitations', {
    data: { email: 'reuse@example.invalid' },
  })
  expect(invitationResponse.status()).toBe(202)
  const firstInvitation = await invitationResponse.json() as { invitationToken: string; emailSent: boolean }
  expect(firstInvitation.emailSent).toBe(true)
  const sentMail = await api.get('/api/testdata/administrator-invitation?email=reuse%40example.invalid')
  expect(sentMail.ok()).toBeTruthy()
  const invitationMail = await sentMail.json() as { link: string }
  expect(invitationMail.link).toContain('/?invitation=')
  expect((await api.post('/api/administrators/invitations/accept', {
    data: { token: firstInvitation.invitationToken, password: 'Strong!Password123' },
  })).status()).toBe(204)

  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Administrierende', exact: true }).click()
  const row = page.getByRole('row', { name: /reuse@example\.invalid/ })
  await row.getByRole('button', { name: 'Löschen' }).click()
  await page.getByRole('dialog', { name: 'Administrationskonto löschen' }).getByRole('button', { name: 'Konto löschen' }).click()
  await expect(page.getByRole('status')).toContainText('Das Administrationskonto wurde gelöscht.')

  // Die Adresse ist nach dem Löschen wieder frei und kann erneut eingeladen werden.
  await page.getByLabel('E-Mail-Adresse', { exact: true }).fill('reuse@example.invalid')
  await page.getByRole('button', { name: 'Einladung erstellen' }).click()
  await expect(page.getByRole('status')).toContainText('Die Einladung an reuse@example.invalid wurde per E-Mail versendet.')
})

test('Letztes direktes Rollenverwaltungsrecht kann nicht entzogen werden', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Administrierende', exact: true }).click()
  await page.getByRole('row', { name: /admin@example.invalid/ }).getByRole('button', { name: 'Verwalten' }).click()
  const dialog = page.getByRole('dialog', { name: 'Administrationskonto verwalten' })
  await dialog.getByLabel('Rollenverwaltung direkt vergeben').uncheck()
  await dialog.getByRole('button', { name: 'Änderungen speichern' }).click()
  await expect(dialog.getByRole('alert')).toContainText('Mindestens ein aktives Konto')
})
