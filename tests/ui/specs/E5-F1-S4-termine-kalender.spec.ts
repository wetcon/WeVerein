// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S4 Termine in Kalender übertragen.md
import { readFile } from 'node:fs/promises'
import { expect, test } from '../fixtures/test'
import { openMemberPortal, selectMemberCalendarDay } from '../pages/MemberPortalPage'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

/** Legt über die API einen Termin mit Beschreibung und Ort an. */
async function createEvent(page: import('@playwright/test').Page, title: string) {
  const response = await page.request.post('/api/events', { data: {
    title,
    description: 'Mitglieder; willkommen',
    locationName: 'Vereinsheim, Saal',
    startsAt: new Date('2027-09-01T18:00:00Z').toISOString(),
    endsAt: new Date('2027-09-01T20:00:00Z').toISOString(),
    capacity: 10,
  } })
  expect(response.ok()).toBeTruthy()
  return await response.json() as { eventId: string }
}

test.describe('S4 Termine in Kalender übertragen', () => {
  /**
   * Deckt ab:
   * - AK 1, 2, 3: Jeder Termin der Terminübersicht bietet die Kalenderübertragung als iCalendar-Download an.
   * - AK 4, 5: Der Download ist an die Mitgliedersitzung und die sichtbare Terminübersicht gebunden.
   * - AK 6–14, 18–20: Die Datei enthält den Termin im iCalendar-Format und wird ohne Drittanbieter erzeugt.
   */
  test('Mitglied lädt die Kalenderdatei eines Termins herunter', async ({ page, browser }) => {
    await signInAdmin(page)
    const created = await createEvent(page, 'Kalendertermin')
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine', async (context) => {
      await context.addInitScript(() => {
        Object.defineProperty(navigator, 'canShare', { value: undefined, configurable: true })
        Object.defineProperty(navigator, 'share', { value: undefined, configurable: true })
      })
    })
    try {
      await selectMemberCalendarDay(ada.page, new Date('2027-09-01T12:00:00Z'))
      const term = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Kalendertermin' })
      await expect(term.getByRole('button', { name: 'In Kalender übertragen' })).toBeVisible()
      await expect(term.getByRole('button', { name: 'Teilen' })).toHaveCount(0)
      const downloadPromise = ada.page.waitForEvent('download')
      await term.getByRole('button', { name: 'In Kalender übertragen' }).click()
      const download = await downloadPromise
      expect(download.suggestedFilename()).toBe('Kalendertermin.ics')
      const downloadPath = await download.path()
      const calendar = await readFile(downloadPath!, 'utf8')
      expect(calendar).toContain('BEGIN:VCALENDAR')
      expect(calendar).toContain('METHOD:PUBLISH')
      expect(calendar).toContain(`UID:${created.eventId}@weverein`)
      expect(calendar).toContain('DTSTART:20270901T180000Z')
      expect(calendar).toContain('DTEND:20270901T200000Z')
      expect(calendar).toContain('SUMMARY:Kalendertermin')
      expect(calendar).toContain('DESCRIPTION:Mitglieder\\; willkommen')
      expect(calendar).toContain('LOCATION:Vereinsheim\\, Saal')
    } finally {
      await ada.context.close()
    }
  })

  /**
   * Deckt ab:
   * - AK 15–17: Bei unterstütztem Datei-Teilen erscheint `Teilen` und übergibt die `.ics`-Datei an das System-Teilen-Menü.
   */
  test('Mitglied teilt die Kalenderdatei über das System-Teilen-Menü', async ({ page, browser }) => {
    await signInAdmin(page)
    await createEvent(page, 'Teiltermin')
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine', async (context) => {
      await context.addInitScript(() => {
        Object.defineProperty(navigator, 'canShare', { value: () => true, configurable: true })
        Object.defineProperty(navigator, 'share', { value: async (data: ShareData) => {
          const file = data.files?.[0]
          ;(window as unknown as { __sharedCalendar?: { name?: string; type?: string; content?: string } }).__sharedCalendar = {
            name: file?.name,
            type: file?.type,
            content: file ? await file.text() : undefined,
          }
        }, configurable: true })
      })
    })
    try {
      await selectMemberCalendarDay(ada.page, new Date('2027-09-01T12:00:00Z'))
      const term = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Teiltermin' })
      await term.getByRole('button', { name: 'Teilen' }).click()
      await expect.poll(async () => await ada.page.evaluate(() =>
        (window as unknown as { __sharedCalendar?: { name?: string } }).__sharedCalendar?.name ?? null
      )).toBe('Teiltermin.ics')
      const shared = await ada.page.evaluate(() =>
        (window as unknown as { __sharedCalendar?: { name?: string; type?: string; content?: string } }).__sharedCalendar
      )
      expect(shared?.type).toBe('text/calendar')
      expect(shared?.content).toContain('BEGIN:VCALENDAR')
      expect(shared?.content).toContain('SUMMARY:Teiltermin')
    } finally {
      await ada.context.close()
    }
  })

  /**
   * Deckt ab:
   * - AK 17: Bricht die nutzende Person das System-Teilen-Menü ab, erscheint keine Fehlermeldung.
   */
  test('Mitglied bricht das System-Teilen-Menü ohne Fehlermeldung ab', async ({ page, browser }) => {
    await signInAdmin(page)
    await createEvent(page, 'Abbruchtermin')
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine', async (context) => {
      await context.addInitScript(() => {
        Object.defineProperty(navigator, 'canShare', { value: () => true, configurable: true })
        Object.defineProperty(navigator, 'share', { value: async () => {
          ;(window as unknown as { __shareCalled?: boolean }).__shareCalled = true
          throw new DOMException('Abgebrochen', 'AbortError')
        }, configurable: true })
      })
    })
    try {
      await selectMemberCalendarDay(ada.page, new Date('2027-09-01T12:00:00Z'))
      await ada.page.route('**/api/member-access/events/*/calendar.ics', async (route) => {
        const response = await route.fetch()
        await route.fulfill({ response })
      })
      const term = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Abbruchtermin' })
      await term.getByRole('button', { name: 'Teilen' }).click()
      await expect.poll(async () => await ada.page.evaluate(() =>
        Boolean((window as unknown as { __shareCalled?: boolean }).__shareCalled)
      )).toBe(true)
      await expect(ada.page.getByRole('alert')).toHaveCount(0)
    } finally {
      await ada.context.close()
    }
  })

  /**
   * Deckt ab:
   * - AK 19: Ein Fehler beim Laden der Kalenderdatei wird als Fehlermeldung angezeigt und nicht als Erfolg dargestellt.
   */
  test('Mitglied sieht bei fehlgeschlagenem Kalenderdownload eine Fehlermeldung', async ({ page, browser }) => {
    await signInAdmin(page)
    await createEvent(page, 'Fehlertermin')
    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    try {
      await selectMemberCalendarDay(ada.page, new Date('2027-09-01T12:00:00Z'))
      let downloaded = false
      ada.page.on('download', () => { downloaded = true })
      await ada.page.route('**/api/member-access/events/*/calendar.ics', (route) => route.fulfill({
        status: 500, contentType: 'application/json', body: JSON.stringify({ title: 'Die Kalenderdatei konnte nicht geladen werden.' }),
      }))
      const term = ada.page.getByRole('region', { name: 'Termine im Mitgliederbereich' }).getByRole('listitem').filter({ hasText: 'Fehlertermin' })
      await term.getByRole('button', { name: 'In Kalender übertragen' }).click()
      await expect(ada.page.getByRole('alert')).toContainText('Kalenderdatei konnte nicht geladen werden')
      expect(downloaded).toBe(false)
    } finally {
      await ada.context.close()
    }
  })
})
