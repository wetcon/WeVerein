import { expect, test } from '../fixtures/test'
import { openMemberPortal, submitMemberRequest } from '../pages/MemberPortalPage'
import { MembersListPage } from '../pages/MembersListPage'

/** Prüft App-Anträge im Widget „Handlungsbedarf“ und den direkten Sprung zur Entscheidung. */
test('Dashboard führt zum offenen Mitgliedsantrag', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const member = await openMemberPortal(browser, page, 'ada@example.invalid', 'Profil')
  try {
    await member.page.getByRole('button', { name: 'Anträge', exact: true }).click()
    const list = member.page.getByRole('region', { name: 'Eigene Anträge' })
    await submitMemberRequest(member.page, 'Datenänderung', 'Bitte meine Daten aktualisieren.')
    await expect(list.getByRole('listitem').filter({ hasText: 'Datenänderung' })).toContainText('Offen')
    await submitMemberRequest(member.page, 'Kündigung', 'Bitte meine Mitgliedschaft beenden.')
    await expect(list.getByRole('listitem').filter({ hasText: 'Kündigung' })).toContainText('Offen')
    await submitMemberRequest(member.page, 'Auslagenersatz', 'Fahrtkosten zum Turnier', undefined, { amount: '25,00' })
    await expect(list.getByRole('listitem').filter({ hasText: 'Auslagenersatz' })).toContainText('Offen')
    await member.page.getByRole('button', { name: 'Zurück', exact: true }).click()
    await expect(member.page.getByRole('button', { name: /^Anträge/ })).toContainText('3 offen')
    await page.goto('/')
    const attention = page.locator('section').filter({ has: page.getByRole('heading', { name: 'Handlungsbedarf', exact: true }) })
    const requests = attention.getByRole('region', { name: /^Offene Mitgliedsanträge/ })
    await expect(requests.getByRole('heading', { name: 'Offene Mitgliedsanträge: 3' })).toBeVisible()
    await expect(requests.getByRole('link')).toHaveText([/Auslagenersatz/, /Kündigung/, /Datenänderung/])
    const link = requests.getByRole('link', { name: /Ada Lovelace.*Auslagenersatz/ })
    await link.click()
    await expect(page.getByRole('tab', { name: 'Zugang' })).toHaveAttribute('aria-selected', 'true')
    const request = page.getByRole('listitem').filter({ hasText: 'Fahrtkosten zum Turnier' })
    await expect(request).toBeFocused()
    await request.getByRole('button', { name: 'Genehmigen' }).click()
    await expect(request).toContainText('Genehmigt')
    await page.goto('/')
    await expect(requests.getByRole('heading', { name: 'Offene Mitgliedsanträge: 2' })).toBeVisible()
    await expect(link).toHaveCount(0)
  } finally { await member.context.close() }
})

/** Prüft sichtbare Balken in beiden Bereichen und die Ergebnisfreigabe in der Mitglieder-App. */
test('Abstimmungen zeigen freigegebene Ergebnisse als Balkendiagramm', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const now = Date.now()
  for (const [title, resultVisibility] of [['Sommerfest', 'Always'], ['Trainingstag', 'AfterClose']]) {
    const created = await page.request.post('/api/polls', { data: {
      title, resultVisibility, options: ['Ja', 'Nein'], selectionMode: 'Single', visibility: 'AllMembers',
      opensAt: new Date(now - 60_000).toISOString(), closesAt: new Date(now + 3_600_000).toISOString(),
    } })
    expect(created.ok()).toBeTruthy()
  }
  const member = await openMemberPortal(browser, page, 'ada@example.invalid')
  try {
    await member.page.setViewportSize({ width: 320, height: 640 })
    await member.page.getByRole('button', { name: 'Austausch', exact: true }).click()
    await member.page.getByRole('button', { name: 'Abstimmungen', exact: true }).click()
    const visiblePoll = member.page.getByRole('listitem').filter({ hasText: 'Sommerfest' })
    await visiblePoll.getByRole('button', { name: 'Abstimmen' }).click()
    const sheet = member.page.getByRole('dialog', { name: 'Sommerfest' })
    await sheet.getByRole('button', { name: 'Stimme abgeben' }).click()
    await expect(sheet.getByRole('alert')).toContainText('Bitte wählen Sie mindestens eine Option.')
    await sheet.getByRole('radio', { name: 'Ja' }).check()
    await member.page.goBack()
    await expect(sheet).toBeHidden()
    await expect(visiblePoll).toBeVisible()
    await visiblePoll.getByRole('button', { name: 'Abstimmen' }).click()
    await sheet.getByRole('radio', { name: 'Ja' }).check()
    await sheet.getByRole('button', { name: 'Stimme abgeben' }).click()
    await expect(sheet).toBeHidden()
    await expect(visiblePoll).toContainText('Ihre Auswahl: Ja')
    const results = visiblePoll.getByRole('region', { name: 'Ergebnis' })
    await expect(results.locator('.recharts-bar-rectangle').first()).toBeVisible()
    await expect(results).toContainText('Abgegebene Stimmen: 1')
    await results.getByText('Ergebnisse als Tabelle').click()
    await expect(results.getByRole('row').filter({ has: member.page.getByRole('rowheader', { name: 'Ja', exact: true }) })).toContainText('100 %')
    await expect(member.page.getByRole('listitem').filter({ hasText: 'Trainingstag' }).getByRole('region', { name: 'Ergebnis' })).toHaveCount(0)
    expect(await member.page.evaluate(() => document.documentElement.scrollWidth)).toBe(320)

    await page.goto('/?bereich=abstimmungen')
    const administration = page.getByRole('region', { name: 'Abstimmung Sommerfest' })
    await expect(administration.getByRole('region', { name: 'Ergebnis' }).locator('.recharts-bar-rectangle').first()).toBeVisible()
    await expect(page.getByRole('region', { name: 'Abstimmung Trainingstag' }).getByRole('region', { name: 'Ergebnis' })).toBeVisible()
  } finally { await member.context.close() }
})

/** Prüft bestätigtes Löschen einer abgestimmten Wahl, Entfernen aus der App und fehlendes Recht für Nur-Leser. */
test('Abstimmungen nach Bestätigung löschen', async ({ page, browser }) => {
  await new MembersListPage(page).signIn()
  const now = Date.now()
  const created = await page.request.post('/api/polls', { data: {
    title: 'Winterfest', resultVisibility: 'Always', options: ['Ja', 'Nein'], selectionMode: 'Single', visibility: 'AllMembers',
    opensAt: new Date(now - 60_000).toISOString(), closesAt: new Date(now + 3_600_000).toISOString(),
  } })
  expect(created.ok()).toBeTruthy()
  const poll = await created.json() as { pollId: string }
  const member = await openMemberPortal(browser, page, 'ada@example.invalid')
  try {
    await member.page.getByRole('button', { name: 'Austausch', exact: true }).click()
    await member.page.getByRole('button', { name: 'Abstimmungen', exact: true }).click()
    const visiblePoll = member.page.getByRole('listitem').filter({ hasText: 'Winterfest' })
    await visiblePoll.getByRole('button', { name: 'Abstimmen' }).click()
    const sheet = member.page.getByRole('dialog', { name: 'Winterfest' })
    await sheet.getByRole('radio', { name: 'Ja' }).check()
    await sheet.getByRole('button', { name: 'Stimme abgeben' }).click()
    await expect(sheet).toBeHidden()
    await expect(visiblePoll).toContainText('Ihre Auswahl: Ja')

    await page.goto('/?bereich=abstimmungen')
    const card = page.getByRole('region', { name: 'Abstimmung Winterfest' })
    await expect(card).toBeVisible()
    await card.getByRole('button', { name: 'Löschen' }).click()
    const dialog = page.getByRole('dialog', { name: /^Abstimmung löschen/ })
    await expect(dialog).toContainText('Die abgegebene Stimme wird ebenfalls gelöscht.')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(dialog).toBeHidden()
    expect((await page.request.delete(`/api/polls/${poll.pollId}`)).status()).toBe(400)
    await expect(card).toBeVisible()

    await card.getByRole('button', { name: 'Löschen' }).click()
    await dialog.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('status').filter({ hasText: 'Die Abstimmung wurde gelöscht.' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Abstimmung Winterfest' })).toHaveCount(0)
    expect((await page.request.get(`/api/polls/${poll.pollId}`)).status()).toBe(404)

    await member.page.goto('/?mitgliederbereich=1')
    await member.page.getByRole('button', { name: 'Austausch', exact: true }).click()
    await member.page.getByRole('button', { name: 'Abstimmungen', exact: true }).click()
    await expect(member.page.getByRole('listitem').filter({ hasText: 'Winterfest' })).toHaveCount(0)
  } finally { await member.context.close() }

  await page.request.post('/api/auth/logout')
  await new MembersListPage(page).signIn('reader@example.invalid')
  await page.goto('/?bereich=abstimmungen')
  await expect(page.getByRole('heading', { name: 'Abstimmungen.' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
  expect((await page.request.delete(`/api/polls/${poll.pollId}?confirmed=true`)).status()).toBe(403)
})
