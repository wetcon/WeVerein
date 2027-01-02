import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

/** Prüft die Chatlöschung mit Mitglieder-Schreibrecht, Abbruch und einem wiederholbaren Serverfehler. */
test('Mitglieder-Schreibrecht erlaubt bestätigtes Löschen eines Chats ohne Nachrichten-Leserecht', async ({ page }) => {
  const members = new MembersListPage(page)
  await members.signIn()
  const roomName = 'Chat für den Löschtest'
  const created = await page.request.post('/api/chat-rooms', {
    data: { name: roomName, roomType: 'Group', postingPolicy: 'AllMembers', isPublic: false },
  })
  expect(created.ok()).toBeTruthy()
  const { chatRoomId } = await created.json() as { chatRoomId: string }

  const roleResponse = await page.request.post('/api/roles', {
    data: { name: 'Mitgliederpflege', permissions: ['members.write'] },
  })
  expect(roleResponse.ok()).toBeTruthy()
  const { roleId } = await roleResponse.json() as { roleId: string }
  const accounts = await page.request.get('/api/administrators')
  expect(accounts.ok()).toBeTruthy()
  const administrators = await accounts.json() as { administratorId: string; email: string }[]
  const reader = administrators.find(account => account.email === 'reader@example.invalid')!
  expect((await page.request.patch(`/api/administrators/${reader.administratorId}`, {
    data: { roleIds: [roleId] },
  })).ok()).toBeTruthy()

  await page.request.post('/api/auth/logout')
  await members.signIn(reader.email)
  const navigation = page.getByRole('navigation', { name: 'Hauptnavigation' })
  const memberApp = navigation.getByRole('button', { name: 'Mitglieder App', exact: true })
  if (await memberApp.getAttribute('aria-expanded') !== 'true') await memberApp.click()
  await navigation.getByRole('button', { name: 'Chat', exact: true }).click()

  const roomLabel = page.getByText(`${roomName} (Gruppe)`, { exact: true })
  await expect(roomLabel).toBeVisible()
  await expect(page.getByRole('button', { name: `${roomName} (Gruppe)` })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Gruppenchat anlegen' })).toHaveCount(0)
  const remove = page.getByRole('button', { name: `Chat löschen: ${roomName}`, exact: true })
  const dialog = page.getByRole('dialog', { name: /^Chat löschen/ })
  await remove.click()
  await expect(dialog).toContainText(roomName)
  await expect(dialog).toContainText('samt Nachrichtenverlauf dauerhaft gelöscht')
  await dialog.getByRole('button', { name: 'Abbrechen' }).click()
  await expect(dialog).toBeHidden()
  await expect(remove).toBeFocused()
  await page.reload()
  await expect(roomLabel).toBeVisible()

  const deletePath = `/api/chat-rooms/${chatRoomId}?confirmed=true`
  await page.route(`**${deletePath}`, route => route.fulfill({
    status: 503,
    json: { title: 'Der Chat kann gerade nicht gelöscht werden.' },
  }), { times: 1 })
  await remove.click()
  const confirm = dialog.getByRole('button', { name: 'Endgültig löschen' })
  await confirm.click()
  await expect(dialog.getByRole('alert')).toHaveText('Der Chat kann gerade nicht gelöscht werden.')
  await expect(roomLabel).toBeVisible()
  const [deleted] = await Promise.all([
    page.waitForResponse(response => response.url().endsWith(deletePath) && response.request().method() === 'DELETE'),
    confirm.click(),
  ])
  expect(deleted.status()).toBe(204)
  await expect(dialog).toBeHidden()
  await expect(page.getByRole('status').filter({ hasText: 'Der Chat wurde gelöscht.' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Chaträume' })).toBeFocused()
  await expect(roomLabel).toHaveCount(0)
})
