import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test('Einladung annehmen aktiviert das Administrationskonto', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await page.getByRole('button', { name: 'Administration', exact: true }).click()
  await page.getByRole('button', { name: 'Administrierende', exact: true }).click()

  await page.getByLabel('E-Mail-Adresse', { exact: true }).fill('new.admin@example.invalid')
  await page.getByRole('button', { name: 'Einladung erstellen' }).click()
  await expect(page.getByRole('status')).toContainText('Die Einladung an new.admin@example.invalid wurde erstellt.')
  const invitationUrl = await page.getByLabel('Einladungslink').inputValue()
  await page.goto(invitationUrl)

  await page.getByLabel('Passwort', { exact: true }).fill('Strong!Password123')
  await page.getByLabel('Passwort bestätigen').fill('Strong!Password123')
  await page.getByRole('button', { name: 'Einladung annehmen' }).click()

  await expect(page.getByRole('heading', { name: 'Konto aktiviert.' })).toBeVisible()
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
