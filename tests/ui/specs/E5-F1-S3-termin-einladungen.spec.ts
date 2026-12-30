// Story: E5 Termine, Sitzungen und Abstimmungen/F1 Kalender und Veranstaltungen/S3 Termineinladungen versenden
import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'
import { MeetingsAdminPage } from '../pages/MeetingsPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

test.describe('S3 Termineinladungen versenden', () => {
  /** Deckt Vorschau, Bestätigung, iCalendar-Versand, Email-Logs und Deep-Link in den Mitgliederbereich ab. */
  test('Termineinladung prüfen und versenden sowie Termin im Mitgliederbereich öffnen', async ({ page, browser }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const revokeResponse = await page.request.patch('/api/members/10000000-0000-0000-0000-000000000003', {
      data: { emailConsentStatus: 'Revoked' },
    })
    expect(revokeResponse.ok()).toBeTruthy()
    const locationResponse = await page.request.post('/api/locations', {
      data: { name: 'Vereinsheim', address: 'Hauptstraße 1' },
    })
    expect(locationResponse.ok()).toBeTruthy()
    const location = await locationResponse.json() as { locationId: string }
    const eventResponse = await page.request.post('/api/events', {
      data: {
        title: 'Jahresempfang',
        startsAt: '2027-06-01T18:00:00Z',
        endsAt: '2027-06-01T20:00:00Z',
        locationId: location.locationId,
        visibility: 'Internal',
      },
    })
    expect(eventResponse.ok()).toBeTruthy()
    const event = await eventResponse.json() as { eventId: string }

    const meetings = new MeetingsAdminPage(page)
    await page.clock.setFixedTime(new Date('2027-06-01T12:00:00Z'))
    await meetings.openEvents()
    await page.getByRole('button', { name: 'Liste', exact: true }).click()
    const row = page.getByRole('row', { name: /Jahresempfang/ })
    await row.getByRole('button', { name: 'Einladen' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('adressierbare Empfänger')
    await expect(dialog).toContainText('E-Mail-Versand widerrufen')
    await expect(dialog).toContainText('Ada Lovelace')
    const sendButton = dialog.getByRole('button', { name: 'Einladung senden' })
    await expect(sendButton).toBeDisabled()
    await dialog.getByLabel('Ich habe die Einladung geprüft und bestätige den Versand.').check()
    await expect(sendButton).toBeEnabled()
    await sendButton.click()
    await expect(page.getByRole('status').filter({ hasText: 'Termineinladung versendet:' })).toBeVisible()

    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const modules = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await modules.getAttribute('aria-expanded') !== 'true') await modules.click()
    await page.locator('#meetings-subnav').getByRole('button', { name: 'Email Logs', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Email Logs.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /grace@example.invalid/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /office@example.invalid/ })).toBeVisible()
    await page.getByRole('row', { name: /grace@example.invalid/ }).getByRole('button', { name: 'Details' }).click()
    const detail = page.getByRole('dialog')
    await expect(detail).toContainText(`mitgliederbereich=1#termin=${event.eventId}`)
    await detail.getByRole('button', { name: 'Dialog schließen' }).click()

    const grace = await openMemberPortal(browser, page, 'grace@example.invalid')
    try {
      await grace.page.goto(new URL(`/?mitgliederbereich=1#termin=${event.eventId}`, page.url()).toString())
      const selected = grace.page.getByRole('region', { name: 'Ausgewählter Termin' })
      await expect(selected).toContainText('Jahresempfang')
      await expect(selected).toContainText('Vereinsheim')
      await selected.getByRole('button', { name: 'Zusagen' }).click()
      await expect(grace.page.getByRole('status').filter({ hasText: 'Die Teilnahme wurde bestätigt.' })).toBeVisible()
      await grace.page.goto(new URL('/?mitgliederbereich=1#termin=99999999-9999-9999-9999-999999999999', page.url()).toString())
      await expect(grace.page.getByRole('alert')).toContainText('Der verlinkte Termin ist nicht verfügbar oder für Sie nicht freigegeben.')
      await expect(grace.page.getByText('Jahresempfang')).toHaveCount(0)
    } finally {
      await grace.context.close()
    }
  })
})
