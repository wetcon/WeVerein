// Story: E5 Termine, Sitzungen und Abstimmungen/F2 Sitzungen und Protokolle/S5 Sitzungsprotokoll als PDF herunterladen.md
// Gruppe „Gespeichertes Protokoll als PDF herunterladen“: AK 3, 4, 6, 9, 11, 16
import { readFileSync } from 'node:fs'
import { expect, test } from '../fixtures/test'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

test.describe('S5 Sitzungsprotokoll als PDF herunterladen', () => {
  /**
   * Deckt ab:
   * - AK 3, 4, 6: Aktion auf der Sitzungsseite, PDF-Medientyp und Download-Dateiname.
   * - AK 9, 11: Gespeicherter Protokolltext und Beschluss erscheinen im PDF.
   * - AK 16: Ungespeicherte Eingaben sind nicht Bestandteil des Downloads.
   */
  test('Sitzungsprotokoll als PDF herunterladen', async ({ page }) => {
    await signInAdmin(page)
    const created = await page.request.post('/api/meetings', {
      data: { title: 'Vorstandssitzung', startsAt: '2027-01-11T17:30:00Z', endsAt: '2027-01-11T19:30:00Z', visibility: 'Public' },
    })
    expect(created.ok()).toBeTruthy()
    const meeting = await created.json() as { meetingId: string }
    const agenda = await page.request.put(`/api/meetings/${meeting.meetingId}/agenda`, {
      data: { entries: [{ title: 'Dorffest 2027' }, { title: 'Beachvolleyball' }] },
    })
    expect(agenda.ok()).toBeTruthy()
    const agendaBody = await agenda.json() as { agendaItems: { agendaItemId: string }[] }
    const saved = await page.request.put(`/api/meetings/${meeting.meetingId}/minutes`, {
      data: {
        minutes: 'Die Einladung wurde fristgerecht versandt.',
        items: [
          { agendaItemId: agendaBody.agendaItems[0].agendaItemId, minutes: 'Das Dorffest findet im Juni statt.' },
          { agendaItemId: agendaBody.agendaItems[1].agendaItemId, minutes: '' },
        ],
        resolutions: [{ agendaItemId: agendaBody.agendaItems[0].agendaItemId, text: 'Zuschuss von 500 Euro', result: 'Angenommen' }],
      },
    })
    expect(saved.ok()).toBeTruthy()

    await page.goto(`/?bereich=sitzungen&sitzung=${meeting.meetingId}`)
    await expect(page.getByRole('heading', { name: 'Vorstandssitzung.' })).toBeVisible()
    const downloadLink = page.getByRole('link', { name: 'PDF herunterladen' })
    await expect(downloadLink).toHaveAttribute('href', `/api/meetings/${meeting.meetingId}/pdf`)
    await page.locator(`#meeting-section-${agendaBody.agendaItems[0].agendaItemId}`).getByLabel('Protokolltext')
      .fill('Nur ungespeicherter Entwurf')

    const [download] = await Promise.all([page.waitForEvent('download'), downloadLink.click()])
    expect(download.suggestedFilename()).toBe('protokoll-vorstandssitzung.pdf')
    const path = await download.path()
    expect(path).not.toBeNull()
    const bytes = readFileSync(path!)
    expect(bytes.subarray(0, 8).toString('ascii')).toBe('%PDF-1.4')
    const content = bytes.toString('latin1')
    expect(content).toContain('Vorstandssitzung')
    expect(content).toContain('TOP 1')
    expect(content).toContain('TOP 2')
    expect(content).toContain('Beschluss')
    expect(content).toContain('Ergebnis: Angenommen')
    expect(content).toContain('Seite 1 von 1')
    expect(content).not.toContain('ungespeicherter Entwurf')
  })
})
