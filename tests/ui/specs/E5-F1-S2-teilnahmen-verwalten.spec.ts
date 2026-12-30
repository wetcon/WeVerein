// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S2 Teilnahmen verwalten.md
// Gruppe „Mitglied antwortet und die Teilnehmerübersicht aktualisiert sich“: AK 1, 5
// Gruppe „Kapazitätsgrenze abweisen“: AK 3
// Gruppe „Teilnahmen nach Status filtern“: AK 4
// Nicht über die UI prüfbar: AK 2 (Eindeutigkeit je Mitglied und Termin) → Backend-Test
import { expect, test } from '../fixtures/test'
import { MeetingsAdminPage } from '../pages/MeetingsPage'
import { openMemberPortal, selectMemberCalendarDay } from '../pages/MemberPortalPage'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

/** Legt über die API einen Termin mit dem angegebenen Titel und der Kapazität an. */
async function createEvent(page: import('@playwright/test').Page, title: string, capacity: number) {
  const response = await page.request.post('/api/events', { data: {
    title,
    startsAt: new Date('2027-09-01T18:00:00Z').toISOString(),
    endsAt: new Date('2027-09-01T20:00:00Z').toISOString(),
    capacity,
  } })
  expect(response.ok()).toBeTruthy()
  return await response.json() as { eventId: string }
}

test.describe('S2 Teilnahmen verwalten', () => {
  /**
   * Deckt ab:
   * - AK 1: Ein Mitglied kann für einen sichtbaren Termin eine Teilnahmeantwort abgeben.
   * - AK 5: Eine Änderung der Teilnahmeantwort aktualisiert die Teilnehmerübersicht.
   */
  test('Mitglied antwortet und die Teilnehmerübersicht aktualisiert sich', async ({ page, browser }) => {
    await signInAdmin(page)
    await createEvent(page, 'Sommerfest', 10)
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    await selectMemberCalendarDay(ada.page, new Date('2027-09-01T12:00:00Z'))
    const term = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Sommerfest' })
    await expect(term).toBeVisible()
    await term.getByRole('button', { name: 'Zusagen' }).click()
    await expect(ada.page.getByRole('status')).toContainText('Die Teilnahme wurde bestätigt.')
    await expect(term).toContainText('Ihr Status: Bestätigt')

    await page.clock.setFixedTime(new Date('2027-09-01T12:00:00Z'))
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    const row = page.getByRole('row', { name: /Sommerfest/ })
    await row.getByRole('button', { name: 'Teilnahmen' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByRole('status')).toContainText('1 bestätigt')
    await expect(dialog.getByRole('row', { name: /Ada Lovelace/ })).toContainText('Bestätigt')

    await term.getByRole('button', { name: 'Absagen' }).click()
    await expect(ada.page.getByRole('status')).toContainText('Die Absage wurde gespeichert.')
    await expect(term).toContainText('Ihr Status: Abgesagt')
    await dialog.getByRole('button', { name: 'Schließen', exact: true }).click()
    await row.getByRole('button', { name: 'Teilnahmen' }).click()
    await expect(dialog.getByRole('status')).toContainText('0 bestätigt · 1 abgesagt')
    await expect(dialog.getByRole('row', { name: /Ada Lovelace/ })).toContainText('Abgesagt')
    await ada.context.close()
  })

  /**
   * Deckt ab:
   * - AK 3: Das Backend verhindert eine bestätigte Teilnahme oberhalb `Event.Capacity`.
   */
  test('Kapazitätsgrenze abweisen', async ({ page, browser }) => {
    await signInAdmin(page)
    await createEvent(page, 'Kleiner Kurs', 1)
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    await selectMemberCalendarDay(ada.page, new Date('2027-09-01T12:00:00Z'))
    const adaTerm = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Kleiner Kurs' })
    await adaTerm.getByRole('button', { name: 'Zusagen' }).click()
    await expect(ada.page.getByRole('status')).toContainText('Die Teilnahme wurde bestätigt.')

    const grace = await openMemberPortal(browser, page, 'grace@example.invalid', 'Termine')
    await selectMemberCalendarDay(grace.page, new Date('2027-09-01T12:00:00Z'))
    const graceTerm = grace.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Kleiner Kurs' })
    await graceTerm.getByRole('button', { name: 'Zusagen' }).click()
    await expect(grace.page.getByRole('alert')).toContainText('Kapazität')
    await expect(graceTerm).toContainText('Ihr Status: Noch nicht geantwortet')
    await ada.context.close()
    await grace.context.close()
  })

  /**
   * Deckt ab:
   * - AK 4: Administrierende können Teilnahmen nach Status filtern.
   */
  test('Teilnahmen nach Status filtern', async ({ page }) => {
    await signInAdmin(page)
    const created = await createEvent(page, 'Filtertermin', 5)
    const adaId = '10000000-0000-0000-0000-000000000003'
    const graceId = '10000000-0000-0000-0000-000000000009'
    expect((await page.request.post(`/api/events/${created.eventId}/participations`, {
      data: { memberId: adaId, status: 'Confirmed' },
    })).ok()).toBeTruthy()
    expect((await page.request.post(`/api/events/${created.eventId}/participations`, {
      data: { memberId: graceId, status: 'Declined' },
    })).ok()).toBeTruthy()
    await page.clock.setFixedTime(new Date('2027-09-01T12:00:00Z'))
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    await page.getByRole('row', { name: /Filtertermin/ }).getByRole('button', { name: 'Teilnahmen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('combobox', { name: 'Status', exact: true }).selectOption('Declined')
    await expect(dialog.getByRole('row', { name: /Grace Hopper/ })).toContainText('Abgesagt')
    await expect(dialog.getByRole('row', { name: /Ada Lovelace/ })).toHaveCount(0)
    await dialog.getByRole('combobox', { name: 'Status', exact: true }).selectOption('Confirmed')
    await expect(dialog.getByRole('row', { name: /Ada Lovelace/ })).toContainText('Bestätigt')
    await expect(dialog.getByRole('row', { name: /Grace Hopper/ })).toHaveCount(0)
  })
})
