import { expect, test } from '../fixtures/test'
import { MeetingsAdminPage } from '../pages/MeetingsPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

/** Prüft den Weg von der bestätigten Absage über die Glocke bis zum geschützten Termin. */
test('Terminabsage erscheint einmal und öffnet den abgesagten Termin', async ({ page, browser }) => {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
  const created = await page.request.post('/api/events', { data: {
    title: 'Abendtraining', startsAt: new Date(Date.now() + 3600000), endsAt: new Date(Date.now() + 7200000),
  } })
  expect(created.ok()).toBeTruthy()
  const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
  try {
    const member = ada.page
    await member.getByRole('listitem').filter({ hasText: 'Abendtraining' }).getByRole('button', { name: 'Zusagen' }).click()
    await expect(member.getByRole('status')).toContainText('Die Teilnahme wurde bestätigt.')
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    const row = page.getByRole('row', { name: /Abendtraining/ })
    await row.getByRole('button', { name: 'Termin absagen' }).click()
    await page.getByLabel('Grund (optional)').fill('Platz gesperrt')
    await page.getByRole('button', { name: 'Absage bestätigen' }).click()
    await expect(row).toContainText('Abgesagt')
    await member.setViewportSize({ width: 320, height: 700 })
    await member.getByRole('button', { name: 'Start', exact: true }).click()
    await member.getByRole('button', { name: 'Benachrichtigungen, 1 ungelesen' }).click()
    await member.getByRole('button', { name: 'Ungelesen', exact: true }).click()
    await expect(member.locator('body')).not.toContainText('Platz gesperrt')
    await expect.poll(() => member.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
    await member.getByRole('button', { name: /Termin abgesagt: Abendtraining/ }).click()
    await expect(member.getByText('Abgesagt: Platz gesperrt')).toBeVisible()
    await member.goBack()
    await expect(member.getByText('Keine ungelesenen Benachrichtigungen')).toBeVisible()
    await member.getByRole('button', { name: 'Alle', exact: true }).click()
    await expect(member.getByRole('button', { name: /Termin abgesagt: Abendtraining/ })).toContainText('Gelesen')
    const root = new URL('/?mitgliederbereich=1', page.url())
    const notices = await member.request.get(new URL('/api/notifications', root).toString())
    const { items } = await notices.json()
    await ada.context.clearCookies()
    await member.goto(`${root}#hinweis=${items[0].id}`)
    await member.reload()
    await member.getByLabel('E-Mail').fill('ada@example.invalid')
    await member.getByLabel('Passwort').fill('TestPassword123!')
    await member.getByRole('button', { name: 'Anmelden' }).click()
    await expect(member.getByText('Abgesagt: Platz gesperrt')).toBeVisible()
  } finally { await ada.context.close() }
})

/** Prüft, dass ein neu veröffentlichter Termin im laufenden Mitgliederbereich ohne Neuanmeldung erscheint und der Zähler nachlädt. */
test('Neuer Termin erscheint im laufenden Mitgliederbereich ohne Neuanmeldung', async ({ page, browser }) => {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
  const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
  try {
    const member = ada.page
    await member.getByRole('button', { name: 'Start', exact: true }).click()
    const created = await page.request.post('/api/events', { data: {
      title: 'Neue Trainingsrunde', startsAt: new Date(Date.now() + 3_600_000), endsAt: new Date(Date.now() + 7_200_000),
    } })
    expect(created.ok()).toBeTruthy()
    const { eventId } = await created.json() as { eventId: string }
    await member.evaluate(() => window.dispatchEvent(new Event('focus')))
    await expect(member.getByRole('region', { name: 'Nächster Termin' }).getByRole('button', { name: 'Zusagen' })).toBeVisible()
    await expect(member.getByRole('region', { name: 'Nächster Termin' })).toContainText('Neue Trainingsrunde')
    await member.getByRole('region', { name: 'Nächster Termin' }).getByRole('button', { name: 'Zusagen' }).click()
    await expect(member.getByRole('status')).toContainText('Die Teilnahme wurde bestätigt.')
    const updated = await page.request.patch(`/api/events/${eventId}`, { data: {
      title: 'Neue Trainingsrunde', startsAt: new Date(Date.now() + 5_400_000), endsAt: new Date(Date.now() + 9_000_000),
    } })
    expect(updated.ok()).toBeTruthy()
    await member.evaluate(() => window.dispatchEvent(new Event('focus')))
    await expect(member.getByRole('button', { name: 'Benachrichtigungen, 1 ungelesen' })).toBeVisible()
  } finally { await ada.context.close() }
})

/** Prüft die Gerätefreigabe und den Widerruf ohne einen externen Push-Dienst. */
test('Mitglied aktiviert und entfernt ein simuliertes Gerät', async ({ page, browser }) => {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
  const ada = await openMemberPortal(browser, page, 'ada@example.invalid')
  try {
    const member = ada.page
    await member.getByRole('button', { name: 'Benachrichtigungen' }).click()
    await member.getByRole('button', { name: 'Testgerät hinzufügen' }).click()
    await expect(member.getByText(/Aktiv · Dieses Gerät/)).toBeVisible()
    await member.getByRole('button', { name: 'Testnachricht senden' }).click()
    await expect(member.getByText('Versand simuliert')).toBeVisible()
    const push = member.getByRole('group', { name: 'Terminabsage' }).getByLabel('Push')
    await push.click()
    await expect(push).toBeChecked()
    const settings = member.getByRole('region', { name: 'Einstellungen', exact: true })
    await expect(settings.getByRole('switch')).toHaveCount(4)
    await expect(settings.getByText(/nicht verfügbar/)).toHaveCount(1)
    for (const width of [680, 320]) {
      await member.setViewportSize({ width, height: 740 })
      await expect.poll(() => member.evaluate(() => document.documentElement.scrollWidth)).toBe(width)
      await expect(settings.getByRole('switch', { name: 'Push' }).first()).toBeVisible()
    }
    await member.getByRole('button', { name: 'Gerät entfernen' }).click()
    await expect(member.getByText(/mindestens ein Gerät/)).toBeVisible()
    await member.getByRole('button', { name: 'Testgerät hinzufügen' }).click()
    await expect(member.getByText(/Aktiv · Dieses Gerät/)).toBeVisible()
    const api = new URL('/api/', page.url())
    expect((await member.request.post(new URL('member-access/logout', api).toString())).ok()).toBeTruthy()
    expect((await member.request.post(new URL('member-access/login', api).toString(), { data: { email: 'ada@example.invalid', password: 'TestPassword123!' } })).ok()).toBeTruthy()
    expect(await (await member.request.get(new URL('notifications/devices', api).toString())).json()).toEqual([])
  } finally { await ada.context.close() }
})
