import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

/** Prüft die Protokollierung einer Mitgliedereinladung mit maskiertem Link in den E8-Email-Logs. */
test('Mitgliedereinladung in Email Logs anzeigen und Zugangslink maskieren', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  await members.openProfile('Grace Hopper')
  const profile = page.getByRole('region', { name: 'Mitgliederprofil' })
  await profile.getByRole('tab', { name: 'Zugang' }).click()
  await profile.getByRole('button', { name: 'Einladung versenden' }).click()
  await expect(profile.getByRole('status')).toContainText('Einladung wurde versendet')
  const invitationResponse = await page.request.get('/api/testdata/member-invitation?email=grace%40example.invalid')
  expect(invitationResponse.ok()).toBeTruthy()
  const invitation = await invitationResponse.json() as { token: string }
  await page.getByRole('button', { name: 'Zur Mitgliederliste' }).click()
  await page.getByRole('button', { name: 'Email Logs', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Email Logs.' })).toBeVisible()
  const row = page.getByRole('row', { name: /grace@example\.invalid.*Einladung zum Mitgliederzugang.*Gesendet/ })
  await expect(row).toBeVisible()
  await row.getByRole('button', { name: 'Details' }).click()
  const detail = page.getByRole('dialog')
  await expect(detail).toContainText('Einladung zum Mitgliederzugang')
  await detail.getByText('Nachrichtentext anzeigen').click()
  await expect(detail).toContainText('[Link geschwärzt]')
  await expect(detail).not.toContainText(invitation.token)
})
