// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S6 Termine im Mitgliederkalender überblicken.md
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'
import type { Page } from '@playwright/test'

/** Stellt den Mitgliedskalender unabhängig vom aktuellen Testdatum auf einen festen Tag. */
async function openCalendarAt(page: Page, instant: string) {
  await page.clock.setFixedTime(new Date(instant))
  await page.reload()
  await page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
}

test.describe('S6 Termine im Mitgliederkalender überblicken', () => {
  /** Prüft Sichtbarkeit, Ansichten, Filter, Details, Teilnahme und einen Terminlink trotz aktivem Filter. */
  test('Mitglied navigiert durch sichtbare Termine und verwaltet seine Teilnahme', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const groupResponse = await page.request.post('/api/groups', { data: { name: 'Andere Gruppe' } })
    expect(groupResponse.ok()).toBeTruthy()
    const group = await groupResponse.json() as { groupId: string }
    const create = async (data: object) => {
      const response = await page.request.post('/api/events', { data })
      expect(response.ok()).toBeTruthy()
      return await response.json() as { eventId: string }
    }
    const visible = await create({ title: 'Vereinsabend', description: 'Einladung zum Abend', locationName: 'Übungsraum', startsAt: '2027-05-09T23:00:00Z', endsAt: '2027-05-10T12:00:00Z', visibility: 'Internal' })
    const hidden = await create({ title: 'Geheimer Termin', startsAt: '2027-05-10T10:00:00Z', endsAt: '2027-05-10T11:00:00Z', visibility: 'Group', targetGroupIds: [group.groupId] })
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      const visibleResponse = await member.page.request.get('/api/member-access/events')
      const visibleItems = await visibleResponse.json() as { title: string }[]
      expect(visibleItems.map(item => item.title)).toContain('Vereinsabend')
      expect(visibleItems.map(item => item.title)).not.toContain('Geheimer Termin')
      await openCalendarAt(member.page, '2027-05-10T10:00:00Z')
      const calendar = member.page.getByRole('region', { name: 'Terminkalender' })
      await expect(calendar.getByRole('button', { name: 'Liste', exact: true })).toHaveAttribute('aria-pressed', 'true')
      await calendar.getByRole('button', { name: 'Monat', exact: true }).click()
      const day = calendar.getByRole('region', { name: 'Termine am ausgewählten Tag' })
      const term = day.getByRole('listitem').filter({ hasText: 'Vereinsabend' })
      await expect(term).toContainText('Übungsraum')
      await expect(calendar).not.toContainText('Geheimer Termin')
      await term.getByRole('button', { name: 'Zusagen' }).click()
      await expect(term).toContainText('Ihr Status: Bestätigt')
      await expect(term.getByRole('button', { name: 'In Kalender übertragen' })).toBeVisible()
      await calendar.getByRole('button', { name: 'Jahr', exact: true }).click()
      await expect(calendar.getByRole('heading', { name: '2027', exact: true })).toBeVisible()
      await calendar.getByRole('button', { name: /Montag, 10\. Mai 2027/ }).click()
      await expect(calendar.getByRole('button', { name: 'Monat', exact: true })).toHaveAttribute('aria-pressed', 'true')
      await expect(member.page.getByLabel('Termine durchsuchen')).toBeHidden()
      await member.page.getByRole('button', { name: /Termine suchen/ }).click()
      await member.page.getByLabel('Termine durchsuchen').fill('übungsraum')
      await expect(calendar.getByText('1 Termin im angezeigten Zeitraum')).toBeVisible()
      await calendar.getByRole('button', { name: 'Liste', exact: true }).click()
      await member.page.getByRole('listitem').filter({ hasText: 'Vereinsabend' }).getByRole('button', { name: 'Vereinsabend' }).click()
      const details = member.page.getByRole('region', { name: 'Ausgewählter Termin' })
      await expect(details).toContainText('Einladung zum Abend')
      await member.page.goBack()
      await expect(calendar.getByRole('button', { name: 'Liste', exact: true })).toHaveAttribute('aria-pressed', 'true')
      await member.page.getByLabel('Termine durchsuchen').fill('kein Treffer')
      await expect(member.page.getByText('Keine Termine im angezeigten Zeitraum gefunden.')).toBeVisible()
      await member.page.goto(`/?mitgliederbereich=1#termin=${visible.eventId}`)
      await expect(member.page.getByRole('region', { name: 'Ausgewählter Termin' })).toContainText('Vereinsabend')
      await expect(member.page.getByRole('button', { name: /Termin anlegen|Bearbeiten|Einladen|Löschen/ })).toHaveCount(0)
      await member.page.goto(`/?mitgliederbereich=1#termin=${hidden.eventId}`)
      await expect(member.page.getByRole('alert')).toContainText('nicht verfügbar oder für Sie nicht freigegeben')
      await expect(member.page.getByText('Geheimer Termin')).toHaveCount(0)
    } finally { await member.context.close() }
  })

  /** Prüft mobile Tagesauswahl und Erreichbarkeit der Mitgliedsaktionen ohne Seitenüberlauf. */
  test('Kalender ist mobil mit Tagesaktionen bedienbar', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    expect((await page.request.post('/api/events', { data: {
      title: 'Training', startsAt: '2027-05-11T10:00:00Z', endsAt: '2027-05-11T11:00:00Z', visibility: 'Internal',
    } })).ok()).toBeTruthy()
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      await member.page.setViewportSize({ width: 320, height: 700 })
      await openCalendarAt(member.page, '2027-05-10T10:00:00Z')
      const calendar = member.page.getByRole('region', { name: 'Terminkalender' })
      await calendar.getByRole('button', { name: 'Woche', exact: true }).click()
      await calendar.getByRole('button', { name: /Dienstag, 11\. Mai 2027/ }).click()
      const day = calendar.getByRole('region', { name: 'Termine am ausgewählten Tag' })
      await expect(day).toContainText('Training')
      await expect(day.getByRole('button', { name: 'Zusagen' })).toBeVisible()
      await expect.poll(() => member.page.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
      await calendar.getByRole('button', { name: 'Jahr', exact: true }).click()
      await expect(calendar.getByRole('heading', { name: '2027', exact: true })).toBeVisible()
      await expect.poll(() => member.page.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
    } finally { await member.context.close() }
  })

  /** Unterscheidet einen Abruffehler von einem leeren Kalender und erlaubt die Wiederholung. */
  test('Fehler beim Laden kann erneut versucht werden', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      let failing = true
      await member.page.route('**/api/member-access/events', async route => {
        if (failing) await route.fulfill({ status: 503 })
        else await route.continue()
      })
      await member.page.reload()
      await member.page.getByRole('navigation', { name: 'Mitgliederbereich' }).getByRole('button', { name: 'Termine', exact: true }).click()
      const region = member.page.getByRole('region', { name: 'Termine im Mitgliederbereich' })
      await expect(region.getByRole('alert')).toContainText('Termine konnten nicht geladen werden')
      await expect(region.getByText('Keine Termine an diesem Tag.')).toHaveCount(0)
      failing = false
      await region.getByRole('button', { name: 'Erneut laden' }).click()
      await expect(region.getByRole('region', { name: 'Terminkalender' })).toBeVisible()
    } finally { await member.context.close() }
  })

  /** Prüft vollständige Daten, Absagestatus und exklusive Tagesgrenzen am Sommerzeitwechsel. */
  test('Viele Termine und Sommerzeitgrenze bleiben vollständig sichtbar', async ({ page, browser }) => {
    await new MembersListPage(page).signIn()
    const member = await openMemberPortal(browser, page, 'ada@example.invalid')
    try {
      const items = Array.from({ length: 101 }, (_, index) => ({
        eventId: `event-${index}`, title: `Termin ${index + 1}`, description: null,
        startsAt: '2027-03-28T00:30:00Z', endsAt: '2027-03-28T01:30:00Z',
        locationName: null, locationAddress: null, visibility: 'Internal', source: 'Event', myStatus: null,
        capacity: null, confirmedCount: 0, declinedCount: 0, cancelledAt: index === 0 ? '2027-03-01T12:00:00Z' : null,
      }))
      items.push({ ...items[1], eventId: 'spanning', title: 'Bis Mitternacht', startsAt: '2027-03-27T23:30:00Z', endsAt: '2027-03-28T22:00:00Z' })
      await member.page.route('**/api/member-access/contribution-overview', async route => {
        const response = await route.fetch()
        const body = await response.json() as Record<string, unknown>
        await route.fulfill({ response, json: { ...body, timeZone: 'Europe/Berlin' } })
      })
      await member.page.route('**/api/member-access/events', route => route.fulfill({ json: items }))
      await openCalendarAt(member.page, '2027-03-28T10:00:00Z')
      const calendar = member.page.getByRole('region', { name: 'Terminkalender' })
      await expect(calendar.getByText('102 Termine im angezeigten Zeitraum')).toBeVisible()
      await expect(calendar.getByRole('button', { name: 'Liste', exact: true })).toHaveAttribute('aria-pressed', 'true')
      await calendar.getByRole('button', { name: 'Monat', exact: true }).click()
      const day = calendar.getByRole('region', { name: 'Termine am ausgewählten Tag' })
      await expect(day.getByRole('listitem').filter({ hasText: 'Termin 1' }).first()).toContainText('Abgesagt')
      await calendar.getByRole('button', { name: /Montag, 29\. März 2027/ }).click()
      await expect(calendar.getByText('Keine Termine an diesem Tag.')).toBeVisible()
      await calendar.getByRole('button', { name: 'Liste', exact: true }).click()
      await expect(member.page.getByRole('listitem').filter({ hasText: 'Termin 101' })).toBeVisible()
    } finally { await member.context.close() }
  })
})
