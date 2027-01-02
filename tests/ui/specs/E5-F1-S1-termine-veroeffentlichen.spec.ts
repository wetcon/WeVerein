// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S1 Termine veröffentlichen.md
// Gruppe „Termin mit Ort und Kapazität anlegen und protokollieren“: AK 4, 5
// Gruppe „Ungültigen Zeitraum abweisen“: AK 2
// Gruppe „Sichtbarkeit begrenzt die Mitgliederansicht“: AK 3
// Nicht über die UI prüfbar: AK 1 (serverseitige Pflichtfeldprüfung) → Backend-Test
import { expect, test } from '../fixtures/test'
import { MeetingsAdminPage } from '../pages/MeetingsPage'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal, selectMemberCalendarDay } from '../pages/MemberPortalPage'

test.describe('S1 Termine veröffentlichen', () => {
  /**
   * Deckt ab:
   * - AK 14: Zeilenumbrüche in der Terminbeschreibung bleiben in Verwaltung und Mitgliederbereich erhalten.
   */
  test('Terminbeschreibung erhält Zeilenumbrüche', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const created = await page.request.post('/api/events', { data: {
      title: 'Zeilenumbruch-Termin', description: 'Erste Zeile\nZweite Zeile',
      startsAt: '2027-06-01T18:00:00Z', endsAt: '2027-06-01T20:00:00Z', visibility: 'Internal',
    } })
    expect(created.ok()).toBeTruthy()
    const event = await created.json() as { eventId: string }
    await page.clock.setFixedTime(new Date('2027-06-01T12:00:00Z'))
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    await page.getByRole('row', { name: /Zeilenumbruch-Termin/ }).getByRole('button', { name: 'Zeilenumbruch-Termin' }).click()
    const dialog = page.getByRole('dialog').filter({ hasText: 'Zeilenumbruch-Termin' })
    const adminDescription = dialog.locator('.dt-pre-line')
    await expect(adminDescription).toHaveCSS('white-space', 'pre-line')
    expect(await adminDescription.innerText()).toBe('Erste Zeile\nZweite Zeile')
    await dialog.getByRole('button', { name: 'Details schließen' }).click()

    const member = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    try {
      await member.page.goto(`/?mitgliederbereich=1#termin=${event.eventId}`)
      const details = member.page.getByRole('region', { name: 'Ausgewählter Termin' })
      const memberDescription = details.locator('.dt-pre-line')
      await expect(memberDescription).toHaveCSS('white-space', 'pre-line')
      expect(await memberDescription.innerText()).toBe('Erste Zeile\nZweite Zeile')
    } finally { await member.context.close() }
  })

  /**
   * Deckt ab:
   * - AK 4: Ein Termin kann mit einem Ort und einer Kapazität verknüpft werden.
   * - AK 5: Eine Änderung veröffentlichter Termindaten ist im Änderungsprotokoll nachvollziehbar.
   */
  test('Termin mit Ort und Kapazität anlegen und Änderung protokollieren', async ({ page }) => {
    await page.goto('/?bereich=mitglieder')
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const administration = nav.getByRole('button', { name: 'Administration', exact: true })
    if (await administration.getAttribute('aria-expanded') !== 'true') await administration.click()
    await nav.getByRole('button', { name: 'Vereinsdaten', exact: true }).click()
    const locationCard = page.getByRole('region', { name: 'Orte' })
    await locationCard.getByLabel('Name des Ortes').fill('Vereinsheim')
    await locationCard.getByLabel('Adresse').fill('Hauptstraße 1')
    await locationCard.getByLabel('Kapazität').fill('80')
    await locationCard.getByRole('button', { name: 'Ort speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Ort wurde angelegt.' })).toBeVisible()
    const meetings = new MeetingsAdminPage(page)
    await meetings.openEvents()
    await page.getByRole('button', { name: 'Termin anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Titel').fill('Jahresempfang')
    await dialog.getByLabel('Beginn').fill('2027-06-01T18:00')
    await dialog.getByLabel('Ende').fill('2027-06-01T20:00')
    await dialog.getByLabel('Ort').fill('Vereinsheim')
    await dialog.getByLabel('Kapazität').fill('50')
    await dialog.getByRole('button', { name: 'Termin speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Termin wurde gespeichert.' })).toBeVisible()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    const row = page.getByRole('row', { name: /Jahresempfang/ })
    await expect(row).toContainText('Vereinsheim')
    await expect(row.getByRole('cell', { name: '50', exact: true })).toBeVisible()

    await row.getByRole('button', { name: 'Bearbeiten' }).click()
    await dialog.getByLabel('Titel').fill('Jahresempfang 2027')
    await dialog.getByLabel('Ort').fill('Vereinsheim Außenplatz')
    await dialog.getByLabel('Kapazität').fill('60')
    await dialog.getByRole('button', { name: 'Termin speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Der Termin wurde gespeichert.' })).toBeVisible()
    const updatedRow = page.getByRole('row', { name: /Jahresempfang 2027/ })
    await expect(updatedRow).toContainText('Vereinsheim Außenplatz')

    if (await administration.getAttribute('aria-expanded') !== 'true') await administration.click()
    await nav.getByRole('button', { name: 'Änderungsprotokoll', exact: true }).click()
    await page.getByLabel('Objektart').fill('Event')
    await page.getByLabel('Aktion').fill('EventUpdated')
    await page.getByRole('button', { name: 'Filter anwenden' }).click()
    await expect(page.getByRole('row', { name: /EventUpdated/ })).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 7: Administrierende mit `meetings.write` können einen Termin nach ausdrücklicher Bestätigung endgültig löschen.
   * - AK 8: Das Löschen ohne `confirmed = true` wird abgewiesen.
   * - AK 9: Der Termin erscheint danach weder in der Verwaltung noch im Mitgliederbereich.
   * - AK 12: Die Oberfläche fragt vor dem Löschen mit Titel und Zeitpunkt nach; Abbrechen lässt den Termin unverändert.
   */
  test('Termin nach Bestätigung löschen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const start = new Date('2027-08-01T18:00:00Z')
    const end = new Date('2027-08-01T20:00:00Z')
    const created = await page.request.post('/api/events', { data: {
      title: 'Sommerfest', startsAt: start.toISOString(), endsAt: end.toISOString(), visibility: 'Internal',
    } })
    expect(created.ok()).toBeTruthy()
    const event = await created.json() as { eventId: string }
    await page.clock.setFixedTime(new Date('2027-08-01T12:00:00Z'))
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    const row = page.getByRole('row', { name: /Sommerfest/ })
    await expect(row).toBeVisible()
    await row.getByRole('button', { name: 'Löschen' }).click()
    const dialog = page.getByRole('dialog', { name: /^Termin löschen/ })
    await expect(dialog).toContainText('Sommerfest')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(dialog).toBeHidden()
    expect((await page.request.delete(`/api/events/${event.eventId}`)).status()).toBe(400)
    await expect(row).toBeVisible()

    await row.getByRole('button', { name: 'Löschen' }).click()
    await dialog.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('status').filter({ hasText: 'Der Termin wurde gelöscht.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /Sommerfest/ })).toHaveCount(0)
    expect((await page.request.get(`/api/events/${event.eventId}`)).status()).toBe(404)

    await page.request.post('/api/auth/logout')
    await new MembersListPage(page).signIn('reader@example.invalid')
    await new MeetingsAdminPage(page).openEvents()
    await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    expect((await page.request.delete(`/api/events/${event.eventId}?confirmed=true`)).status()).toBe(403)
  })

  /**
   * Deckt ab:
   * - AK 2: Das Backend lehnt einen Termin ab, wenn `Event.EndsAt` vor `Event.StartsAt` liegt.
   */
  test('Ungültigen Zeitraum abweisen', async ({ page }) => {
    await page.goto('/?bereich=mitglieder')
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Termin anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Titel').fill('Ungültiger Termin')
    await dialog.getByLabel('Beginn').fill('2027-06-01T20:00')
    await dialog.getByLabel('Ende').fill('2027-06-01T19:00')
    await dialog.getByRole('button', { name: 'Termin speichern' }).click()
    await expect(dialog.getByRole('alert')).toContainText('EndsAt')
    await expect(page.getByRole('row', { name: /Ungültiger Termin/ })).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AK 13: Bei Eingabe der Beginnzeit wird eine leere Endezeit auf Beginnzeit plus eine Stunde gesetzt;
   *   eine vorhandene Endezeit bleibt erhalten.
   */
  test('Endezeit wird aus Beginnzeit vorbelegt', async ({ page }) => {
    await page.goto('/?bereich=mitglieder')
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Termin anlegen' }).click()
    const dialog = page.getByRole('dialog')
    const start = dialog.getByLabel('Beginn')
    const end = dialog.getByLabel('Ende')
    await expect(end).toHaveValue('')
    await start.fill('2027-06-01T18:00')
    await expect(end).toHaveValue('2027-06-01T19:00')
    await start.fill('2027-06-01T20:00')
    await expect(end).toHaveValue('2027-06-01T21:00')
    await end.fill('2027-06-02T02:00')
    await start.fill('2027-06-01T18:00')
    await expect(end).toHaveValue('2027-06-02T02:00')
    await end.fill('')
    await new MeetingsAdminPage(page).expectDefaultEndTime(start, end, '2027-06-01T23:30', '2027-06-02T00:30')
  })

  /**
   * Deckt ab:
   * - AK 3: Die Sichtbarkeit eines Termins begrenzt seine Anzeige auf berechtigte Zielgruppen.
   */
  test('Sichtbarkeit begrenzt die Mitgliederansicht', async ({ page, browser }) => {
    await page.goto('/?bereich=mitglieder')
    await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    const groupResponse = await page.request.post('/api/groups', { data: { name: 'Exklusiv' } })
    expect(groupResponse.ok()).toBeTruthy()
    const group = await groupResponse.json() as { groupId: string }
    const graceId = '10000000-0000-0000-0000-000000000009'
    const assign = await page.request.post(`/api/member-groups/${group.groupId}/members`, {
      data: { memberId: graceId, validFrom: '2022-01-01' },
    })
    expect(assign.ok()).toBeTruthy()
    const start = new Date('2027-07-01T18:00:00Z')
    const end = new Date('2027-07-01T20:00:00Z')
    expect((await page.request.post('/api/events', { data: {
      title: 'Interner Termin', startsAt: start.toISOString(), endsAt: end.toISOString(), visibility: 'Internal',
    } })).ok()).toBeTruthy()
    expect((await page.request.post('/api/events', { data: {
      title: 'Exklusiver Termin', startsAt: start.toISOString(), endsAt: end.toISOString(),
      visibility: 'Group', targetGroupIds: [group.groupId],
    } })).ok()).toBeTruthy()

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    await selectMemberCalendarDay(ada.page, new Date('2027-07-01T12:00:00Z'))
    const adaEvents = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' })
    await expect(adaEvents).toContainText('Interner Termin')
    await expect(adaEvents).not.toContainText('Exklusiver Termin')
    await ada.context.close()

    const grace = await openMemberPortal(browser, page, 'grace@example.invalid', 'Termine')
    await selectMemberCalendarDay(grace.page, new Date('2027-07-01T12:00:00Z'))
    const graceEvents = grace.page.getByRole('region', { name: 'Termine im Mitgliederbereich' })
    await expect(graceEvents).toContainText('Exklusiver Termin')
    await grace.context.close()
  })
})
