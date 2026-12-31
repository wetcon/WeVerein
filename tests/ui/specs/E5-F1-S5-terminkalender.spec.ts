// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S5 Termine im Kalender überblicken.md
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { MeetingsAdminPage } from '../pages/MeetingsPage'

test.describe('S5 Termine im Kalender überblicken', () => {
  /** Prüft Überschneidungen, Ansichtswechsel, Details und Anlage mit ausgewähltem Tag. */
  test('Kalender navigieren und Termin für einen Tag vorbereiten', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-05-10T10:00:00Z'))
    await new MembersListPage(page).signIn()
    const response = await page.request.post('/api/events', { data: {
      title: 'Mehrtagestreffen', startsAt: '2027-05-09T20:00:00Z', endsAt: '2027-05-11T10:00:00Z', locationName: 'Vereinsheim', visibility: 'Internal',
    } })
    expect(response.ok()).toBeTruthy()
    await new MeetingsAdminPage(page).openEvents()
    const calendar = page.getByRole('region', { name: 'Terminkalender' })
    await expect(calendar.getByRole('button', { name: 'Liste', exact: true })).toHaveAttribute('aria-pressed', 'true')
    await expect(calendar.getByText('1 Termin im angezeigten Zeitraum')).toBeVisible()
    await expect(page.getByRole('region', { name: 'Terminliste' }).getByRole('button', { name: 'Mehrtagestreffen' })).toBeVisible()
    await calendar.getByRole('button', { name: 'Monat', exact: true }).click()
    await expect(calendar.getByRole('button', { name: 'Monat', exact: true })).toHaveAttribute('aria-pressed', 'true')
    const day = calendar.getByRole('region', { name: 'Termine am ausgewählten Tag' })
    await expect(day.getByText('Mehrtagestreffen')).toBeVisible()
    await day.getByRole('button', { name: /Mehrtagestreffen/ }).click()
    const details = page.getByRole('dialog', { name: /Mehrtagestreffen/ })
    await expect(details).toContainText('Vereinsheim')
    await details.getByRole('button', { name: 'Schließen', exact: true }).click()
    await expect(day.getByRole('button', { name: /Mehrtagestreffen/ })).toBeFocused()
    await calendar.getByRole('button', { name: 'Jahr', exact: true }).click()
    await expect(calendar.getByRole('heading', { name: '2027', exact: true })).toBeVisible()
    await calendar.getByRole('button', { name: /Montag, 10\. Mai 2027/ }).click()
    await expect(calendar.getByRole('button', { name: 'Monat', exact: true })).toHaveAttribute('aria-pressed', 'true')
    await calendar.getByRole('button', { name: 'Termin an diesem Tag anlegen' }).click()
    const form = page.getByRole('dialog', { name: /Termin anlegen/ })
    await expect(form.getByLabel('Datum des Termins')).toHaveValue('2027-05-10')
    await expect(form.getByLabel('Beginn')).toHaveValue('')
    await expect(form.getByLabel('Ende')).toHaveValue('')
    await form.getByLabel('Beginn').fill('14:30')
    await expect(form.getByLabel('Ende')).toHaveValue('2027-05-10T15:30')
  })

  /** Verhindert, dass ein fehlerhafter Zeitraum als leerer Kalender erscheint. */
  test('Abfragefehler zeigt keinen leeren Kalender', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.route('**/api/events?*', async route => {
      if (new URL(route.request().url()).searchParams.has('overlapsFrom')) await route.fulfill({ status: 503 })
      else await route.continue()
    })
    await new MeetingsAdminPage(page).openEvents()
    await expect(page.getByRole('alert')).toBeVisible()
    await expect(page.getByText('Keine Termine an diesem Tag.')).toHaveCount(0)
    await expect(page.getByText(/Termine? im angezeigten Zeitraum/)).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Nächster Zeitraum' })).toBeEnabled()
  })

  /** Prüft, dass die Kalenderansicht auch die zweite Ergebnisseite lädt. */
  test('Mehr als hundert Termine werden vollständig angezeigt', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-05-10T10:00:00Z'))
    await new MembersListPage(page).signIn()
    const items = Array.from({ length: 101 }, (_, index) => ({
      eventId: `event-${index}`, title: `Termin ${index + 1}`, startsAt: '2027-05-10T10:00:00Z', endsAt: '2027-05-10T11:00:00Z',
      locationName: null, visibility: 'Internal', capacity: null, confirmedCount: 0, declinedCount: 0,
    }))
    await page.route('**/api/events?*', async route => {
      const query = new URL(route.request().url()).searchParams
      if (!query.has('overlapsFrom')) { await route.continue(); return }
      const offset = (Number(query.get('page')) - 1) * 100
      await route.fulfill({ json: { items: items.slice(offset, offset + 100), totalCount: 101, timeZone: 'UTC' } })
    })
    await new MeetingsAdminPage(page).openEvents()
    await expect(page.getByText('101 Termine im angezeigten Zeitraum')).toBeVisible()
    await expect(page.getByRole('region', { name: 'Terminkalender' }).getByRole('button', { name: 'Liste', exact: true })).toHaveAttribute('aria-pressed', 'true')
    await expect(page.getByRole('row', { name: /^Termin 101 / })).toBeVisible()
  })

  /** Verlangt für Sommerzeitlücken und doppelte Winterzeit eine eindeutige Eingabe. */
  test('Sommerzeitlücke und doppelte Uhrzeit werden erkannt', async ({ page }) => {
    await new MembersListPage(page).signIn()
    await page.route('**/api/events?*', async route => {
      const response = await route.fetch()
      const body = await response.json() as Record<string, unknown>
      await route.fulfill({ response, json: { ...body, timeZone: 'Europe/Berlin' } })
    })
    await new MeetingsAdminPage(page).openEvents()
    await page.getByRole('button', { name: 'Termin anlegen', exact: true }).click()
    const dialog = page.getByRole('dialog', { name: /Termin anlegen/ })
    await dialog.getByLabel('Titel').fill('Zeitumstellung')
    await dialog.getByLabel('Beginn').fill('2027-03-28T02:30')
    await dialog.getByLabel('Ende').fill('2027-03-28T04:00')
    await dialog.getByRole('button', { name: 'Termin speichern' }).click()
    await expect(dialog.getByRole('alert')).toContainText('Organisationszeitzone ungültig')
    await dialog.getByLabel('Beginn').fill('2027-10-31T02:30')
    await expect(dialog.getByLabel('UTC-Versatz Beginn')).toBeVisible()
    await expect(dialog.getByLabel('UTC-Versatz Beginn').locator('option')).toHaveCount(3)
  })

  /** Prüft die mobile Tagesauswahl und die beschriftete Anlage ohne Seitenüberlauf. */
  test('Mobile Tagesansicht und Terminanlage', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 700 })
    await page.clock.setFixedTime(new Date('2027-05-10T10:00:00Z'))
    await new MembersListPage(page).signIn()
    await page.goto('/?bereich=termine')
    const calendar = page.getByRole('region', { name: 'Terminkalender' })
    await calendar.getByRole('button', { name: 'Woche', exact: true }).click()
    await expect(calendar.getByRole('button', { name: /Dienstag, 11\. Mai 2027/ })).toBeVisible()
    await calendar.getByRole('button', { name: /Dienstag, 11\. Mai 2027/ }).click()
    await calendar.getByRole('button', { name: 'Termin an diesem Tag anlegen' }).click()
    const form = page.getByRole('dialog', { name: /Termin anlegen/ })
    await expect(form.getByLabel('Datum des Termins')).toHaveValue('2027-05-11')
    await expect(form.getByLabel('Beginn')).toHaveValue('')
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
  })

  /** Prüft die Datum- und Uhrzeitvorbelegung beim Anlegen aus dem Wochenraster. */
  test('Freier Wochenbereich übernimmt den gewählten Zeitpunkt', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-05-10T10:00:00Z'))
    await new MembersListPage(page).signIn()
    await new MeetingsAdminPage(page).openEvents()
    const calendar = page.getByRole('region', { name: 'Terminkalender' })
    await calendar.getByRole('button', { name: 'Woche', exact: true }).click()
    await calendar.getByRole('button', { name: 'Termin am 10. Mai 2027 um 17:00 anlegen' }).click()
    const form = page.getByRole('dialog', { name: /Termin anlegen/ })
    await expect(form.getByLabel('Beginn')).toHaveValue('2027-05-10T17:00')
    await expect(form.getByLabel('Ende')).toHaveValue('2027-05-10T18:00')
  })

  /** Prüft eine Ortsnamensuche mit Umlaut und kombiniertem Sichtbarkeitsfilter. */
  test('Suche findet Ortsnamen unabhängig von der Großschreibung', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-05-10T10:00:00Z'))
    await new MembersListPage(page).signIn()
    const response = await page.request.post('/api/events', { data: {
      title: 'Training', startsAt: '2027-05-10T10:00:00Z', endsAt: '2027-05-10T11:00:00Z', locationName: 'Übungsraum', visibility: 'Internal',
    } })
    expect(response.ok()).toBeTruthy()
    await new MeetingsAdminPage(page).openEvents()
    await expect(page.getByLabel('Termine durchsuchen')).toBeHidden()
    const searchToggle = page.getByRole('button', { name: /Termine suchen/ })
    await searchToggle.click()
    await expect(page.getByLabel('Termine durchsuchen')).toBeVisible()
    await page.getByRole('combobox', { name: 'Sichtbarkeit', exact: true }).selectOption('Internal')
    const filtered = page.waitForResponse(response => new URL(response.url()).searchParams.get('search') === 'übungsraum')
    await page.getByLabel('Termine durchsuchen').fill('übungsraum')
    expect((await filtered).ok()).toBeTruthy()
    await expect(page.getByText('1 Termin im angezeigten Zeitraum')).toBeVisible()
    await expect(page.getByRole('region', { name: 'Terminliste' }).getByText('Training')).toBeVisible()
    await searchToggle.click()
    await expect(page.getByLabel('Termine durchsuchen')).toBeHidden()
  })

  /** Prüft, dass Leserechte Termindetails, aber keine Terminanlage erlauben. */
  test('Lesekonto kann Termine öffnen, aber nicht anlegen', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-05-10T10:00:00Z'))
    const members = new MembersListPage(page)
    await members.signIn()
    const response = await page.request.post('/api/events', { data: {
      title: 'Lesetermin', startsAt: '2027-05-10T10:00:00Z', endsAt: '2027-05-10T11:00:00Z', visibility: 'Internal',
    } })
    expect(response.ok()).toBeTruthy()
    await page.request.post('/api/auth/logout')
    await members.signIn('reader@example.invalid')
    await new MeetingsAdminPage(page).openEvents()
    const calendar = page.getByRole('region', { name: 'Terminkalender' })
    await calendar.getByRole('button', { name: 'Monat', exact: true }).click()
    await calendar.getByRole('region', { name: 'Termine am ausgewählten Tag' }).getByRole('button', { name: /Lesetermin/ }).click()
    const details = page.getByRole('dialog', { name: /Lesetermin/ })
    await expect(details.getByRole('button', { name: 'Teilnahmen' })).toBeVisible()
    await expect(details.getByRole('button', { name: 'Bearbeiten' })).toHaveCount(0)
    await details.getByRole('button', { name: 'Schließen', exact: true }).click()
    await expect(page.getByRole('button', { name: /Termin anlegen|Termin an diesem Tag anlegen/ })).toHaveCount(0)
    await calendar.getByRole('button', { name: 'Woche', exact: true }).click()
    await expect(calendar.getByRole('button', { name: 'Termin am 10. Mai 2027 um 17:00 anlegen' })).toHaveCount(0)
  })
})
