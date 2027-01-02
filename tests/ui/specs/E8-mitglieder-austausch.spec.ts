import { expect, test } from '../fixtures/test'
import { openMemberPortal } from '../pages/MemberPortalPage'
import { MembersListPage } from '../pages/MembersListPage'

/** Prüft Kontaktsuche, mobile Gesprächsnavigation und den Austausch von Nachrichten. */
test('Chat wechselt zwischen Gesprächsliste und laufendem Verlauf', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const ada = await openMemberPortal(browser, page, 'ada@example.invalid', undefined, undefined, { hasTouch: true })
  const grace = await openMemberPortal(browser, page, 'grace@example.invalid')
  try {
    const mobile = ada.page
    await mobile.setViewportSize({ width: 320, height: 640 })
    await mobile.getByRole('button', { name: 'Austausch', exact: true }).click()
    const chat = mobile.getByRole('region', { name: 'Chat', exact: true })
    await mobile.route('**/api/member-access/chat-options', async (route) => {
      const response = await route.fetch()
      const options = await response.json() as { members: { memberId: string; name: string }[] }
      options.members.push(...Array.from({ length: 300 }, (_, index) => ({
        memberId: `test-contact-${index}`,
        name: `Alex Beispiel ${index + 1}`,
      })))
      await route.fulfill({ response, json: options })
    })
    const newChat = chat.getByRole('button', { name: 'Neuer Chat' })
    await newChat.click()
    const search = chat.getByRole('searchbox', { name: 'Mitglied für Direktchat suchen' })
    const matches = chat.getByRole('list', { name: 'Passende Mitglieder' })
    await expect(search).toBeFocused()
    await expect(matches).toHaveCount(0)
    await search.fill('beispiel')
    await expect(matches.getByRole('button')).toHaveCount(300)
    await search.press('Enter')
    await expect(matches.getByRole('button')).toHaveCount(300)
    await search.fill('kein treffer')
    await expect(chat.getByText('Keine passenden Mitglieder gefunden.')).toBeVisible()
    await chat.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(newChat).toBeFocused()
    await newChat.click()
    await expect(search).toBeEmpty()
    await search.fill('  HOP  gra ')
    await expect(matches.getByRole('button')).toHaveCount(1)
    await search.press('Tab')
    const contact = matches.getByRole('button', { name: 'Grace Hopper' })
    await expect(contact).toBeFocused()
    const directPath = '**/api/member-access/chat-rooms/direct'
    await mobile.route(directPath, (route) => route.fulfill({ status: 503 }), { times: 1 })
    await search.press('Enter')
    await expect(chat.getByRole('alert')).toContainText('Der Direktchat konnte nicht geöffnet werden.')
    await expect(search).toBeFocused()
    await expect(search).toHaveValue('  HOP  gra ')
    const [opened] = await Promise.all([
      mobile.waitForResponse((response) => response.url().endsWith('/chat-rooms/direct') && response.request().method() === 'POST'),
      contact.tap(),
    ])
    expect(opened.ok()).toBeTruthy()
    const openedRoom = await opened.json() as { chatRoomId: string }
    const history = chat.getByRole('region', { name: 'Nachrichtenverlauf' })
    await expect(chat.getByRole('heading', { name: 'Grace Hopper' })).toBeVisible()
    await expect(history.getByText('Es sind keine Nachrichten vorhanden.')).toBeVisible()
    await expect(chat.getByRole('heading', { name: 'Chats', exact: true })).toBeHidden()
    const nav = mobile.getByRole('navigation', { name: 'Mitgliederbereich' })
    await expect(nav).toBeHidden()
    expect(await chat.locator('.member-chat__conversation').boundingBox()).toEqual({ x: 0, y: 0, width: 320, height: 640 })
    const draft = chat.getByRole('textbox', { name: 'Nachricht', exact: true })
    await draft.fill('Hallo Grace')
    const send = chat.getByRole('button', { name: 'Senden', exact: true })
    await expect(send.locator('svg')).toBeVisible()
    await mobile.route('**/api/member-access/chat-rooms/*/messages', async (route) => {
      if (route.request().method() === 'POST') await route.fulfill({ status: 503, body: 'Temporärer Fehler' })
      else await route.fallback()
    })
    await send.click()
    await expect(chat.getByRole('alert')).toContainText('Die Nachricht konnte nicht gesendet werden.')
    await expect(draft).toHaveValue('Hallo Grace')
    await mobile.unroute('**/api/member-access/chat-rooms/*/messages')
    await send.click()
    await expect(history.getByText('Hallo Grace', { exact: true })).toHaveCount(1)

    const response = await grace.page.request.post('/api/member-access/chat-rooms/direct', { data: { memberId: '10000000-0000-0000-0000-000000000003' } })
    expect(response.ok()).toBeTruthy()
    const room = await response.json() as { chatRoomId: string }
    expect(room.chatRoomId).toBe(openedRoom.chatRoomId)
    expect((await grace.page.request.post(`/api/member-access/chat-rooms/${room.chatRoomId}/messages`, { data: { body: 'Hallo Ada' } })).ok()).toBeTruthy()
    await expect(history.getByText('Hallo Ada', { exact: true })).toBeVisible({ timeout: 8000 })
    expect(await mobile.evaluate(() => document.documentElement.scrollWidth)).toBe(320)

    await chat.getByRole('button', { name: 'Zurück zu Chats' }).click()
    const conversation = chat.getByRole('button', { name: /Grace Hopper/ })
    await expect(conversation).toContainText('Hallo Ada', { timeout: 8000 })
    await expect(conversation).not.toContainText('ungelesen', { timeout: 8000 })
    await expect(nav).toBeVisible()
    await nav.getByRole('button', { name: 'Start' }).click()
    expect((await grace.page.request.post(`/api/member-access/chat-rooms/${room.chatRoomId}/messages`, { data: { body: 'Bis morgen' } })).ok()).toBeTruthy()
    await mobile.reload()
    await expect(nav.getByRole('button', { name: /^Austausch/ })).toContainText('1 ungelesene Nachrichten')
    await mobile.getByRole('region', { name: 'Für Sie' }).getByRole('button', { name: /^Grace Hopper/ }).click()
    await expect(history.getByText('Bis morgen', { exact: true })).toBeVisible()
    await mobile.goBack()
    await expect(nav.getByRole('button', { name: 'Austausch', exact: true })).toBeVisible()
    await expect(mobile.getByRole('region', { name: 'Für Sie' })).toBeVisible()
    await nav.getByRole('button', { name: 'Austausch' }).click()
    await mobile.setViewportSize({ width: 1000, height: 760 })
    await conversation.click()
    await expect(conversation).toBeVisible()
    await expect(history.getByText('Hallo Grace')).toBeVisible()
    await newChat.click()
    await search.fill('Grace Hopper')
    await contact.click()
    await expect(search).toBeHidden()
    await newChat.click()
    await search.fill('Grace Hopper')
    await expect(contact).toBeVisible()
    await search.press('Enter')
    await expect(search).toBeHidden()
    await expect(history.getByText('Hallo Grace')).toBeVisible()
  } finally {
    await Promise.all([ada.context.close(), grace.context.close()])
  }
})

/** Prüft gruppenbezogene Forentabs, gemeinsames Thema, Antworten und Schließen. */
test('Forum öffnet getrennte Themenlisten und denselben Beitrag in mehreren Gruppen', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  for (const name of ['Vorstand', 'Organisationsteam']) {
    const created = await page.request.post('/api/groups', { data: { name } })
    expect(created.ok()).toBeTruthy()
    const group = await created.json() as { groupId: string }
    expect((await page.request.post(`/api/member-groups/${group.groupId}/members`, {
      data: { memberId: '10000000-0000-0000-0000-000000000003', validFrom: '2022-01-01' },
    })).ok()).toBeTruthy()
  }
  const ada = await openMemberPortal(browser, page, 'ada@example.invalid')
  try {
    const mobile = ada.page
    await mobile.setViewportSize({ width: 320, height: 640 })
    await mobile.getByRole('button', { name: 'Austausch', exact: true }).click()
    await mobile.getByRole('button', { name: 'Forum', exact: true }).click()
    const exchange = mobile.getByRole('navigation', { name: 'Austausch', exact: true })
    const newTopic = mobile.getByRole('button', { name: 'Neues Thema' })
    const tabs = mobile.getByRole('navigation', { name: 'Foren' })
    await expect(tabs.getByRole('button', { name: 'Allgemein' })).toHaveAttribute('aria-current', 'page')
    await expect(tabs.getByRole('button', { name: 'Organisationsteam' })).toBeAttached()
    await expect(exchange.getByRole('button', { name: 'Dateien' })).toBeInViewport({ ratio: 1 })
    await expect(newTopic).toBeInViewport({ ratio: 1 })
    const layout = mobile.locator('.member-app__layout')
    expect(await layout.evaluate((element) => ({ width: element.clientWidth, scrollWidth: element.scrollWidth })))
      .toEqual({ width: 320, scrollWidth: 320 })
    await tabs.getByRole('button', { name: 'Vorstand' }).click()
    await expect(tabs.getByRole('button', { name: 'Vorstand' }).locator('svg')).toBeVisible()
    await newTopic.click()
    await expect(mobile.getByRole('checkbox', { name: 'Vorstand' })).toBeChecked()
    await mobile.getByRole('checkbox', { name: 'Organisationsteam' }).check()
    await mobile.getByLabel('Titel', { exact: true }).fill('Sommerfest planen')
    await mobile.getByLabel('Eröffnungsbeitrag').fill('Welche Termine passen?')
    await mobile.getByRole('button', { name: 'Thema eröffnen' }).click()
    await expect(mobile.getByText('Welche Termine passen?', { exact: true })).toBeVisible()
    await mobile.getByRole('button', { name: 'Antwort schreiben' }).click()
    await mobile.getByLabel('Antwort', { exact: true }).fill('Der Samstag passt.')
    await mobile.getByRole('button', { name: 'Antwort senden' }).click()
    await expect(mobile.getByText('Der Samstag passt.', { exact: true })).toBeVisible()
    await mobile.getByRole('button', { name: 'Zurück zur Themenliste' }).click()
    const topic = mobile.getByRole('button', { name: /Sommerfest planen/ })
    await expect(topic).toContainText('1 Antwort')
    await expect(mobile.getByText('Welche Termine passen?', { exact: true })).toBeHidden()
    await tabs.getByRole('button', { name: 'Allgemein' }).click()
    await expect(topic).toHaveCount(0)
    await tabs.getByRole('button', { name: 'Organisationsteam' }).click()
    await topic.click()
    await expect(mobile.getByText('Der Samstag passt.', { exact: true })).toBeVisible()
    await mobile.goBack()
    await expect(mobile.getByRole('list', { name: 'Themenliste' })).toBeVisible()
    await topic.click()
    await mobile.getByRole('button', { name: 'Thema schließen' }).click()
    await expect(mobile.getByText('Dieses Thema ist geschlossen.', { exact: true })).toBeVisible()
    expect(await mobile.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
  } finally { await ada.context.close() }
})
