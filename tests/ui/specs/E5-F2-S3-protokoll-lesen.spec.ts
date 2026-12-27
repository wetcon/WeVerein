// Story: E5 Termine, Sitzungen und Abstimmungen/F2 Sitzungen und Protokolle/S3 Sitzungsprotokoll auf einer eingebetteten Seite lesen.md
// Gruppe „Protokoll lesen und Schreibzugriff verweigern“: AK 1, 2, 3, 5, 6, 7, 8, 10, 12, 14, 15, 17, 18
import { expect, test } from '../fixtures/test'
import { openMemberPortal } from '../pages/MemberPortalPage'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

test.describe('S3 Sitzungsprotokoll auf einer eingebetteten Seite lesen', () => {
  /**
   * Deckt ab:
   * - AK 1, 2: Detailseite öffnet über Liste und direkte Adresse.
   * - AK 3, 5: Leserecht ohne Bearbeitungsfelder, Backend verweigert Schreibzugriffe.
   * - AK 6 bis 8, 10: Kopf, Tagesordnung, TOP-Texte und allgemeiner Abschnitt sind lesbar.
   * - AK 12, 14, 15, 17, 18: Navigation, schmale Ansicht, Anlage und Rückweg.
   */
  test('Protokoll lesen und Schreibzugriff verweigern', async ({ page, browser, baseURL }) => {
    await signInAdmin(page)
    const created = await page.request.post('/api/meetings', {
      data: {
        title: 'Vorstandssitzung', startsAt: '2027-01-11T17:30:00Z', endsAt: '2027-01-11T19:30:00Z',
        visibility: 'Public',
      },
    })
    expect(created.ok()).toBeTruthy()
    const meeting = await created.json() as { meetingId: string }
    const agenda = await page.request.put(`/api/meetings/${meeting.meetingId}/agenda`, {
      data: { entries: [{ title: 'Dorffest 2027' }, { title: 'Beachvolleyball' }] },
    })
    expect(agenda.ok()).toBeTruthy()
    const agendaBody = await agenda.json() as { agendaItems: { agendaItemId: string }[] }
    const firstId = agendaBody.agendaItems[0].agendaItemId
    const saved = await page.request.put(`/api/meetings/${meeting.meetingId}/minutes`, {
      data: {
        minutes: 'Die Einladung wurde fristgerecht versandt.',
        items: [
          { agendaItemId: firstId, minutes: 'Das Fest findet am Sportplatz statt.' },
          { agendaItemId: agendaBody.agendaItems[1].agendaItemId, minutes: '' },
        ],
        resolutions: [{ agendaItemId: firstId, text: 'Zuschuss in Höhe von 500 Euro', result: 'Angenommen' }],
      },
    })
    expect(saved.ok()).toBeTruthy()
    const upload = await page.request.post(`/api/meetings/${meeting.meetingId}/attachments`, {
      multipart: { file: { name: 'kostenplan.txt', mimeType: 'text/plain', buffer: Buffer.from('Kostenplan') } },
    })
    expect(upload.ok()).toBeTruthy()
    expect((await page.request.patch(`/api/meetings/${meeting.meetingId}`, { data: { status: 'Published' } })).ok()).toBeTruthy()

    const role = await (await page.request.post('/api/roles', {
      data: { name: 'Protokoll Leser', permissions: ['meetings.read'] },
    })).json() as { roleId: string }
    const invitation = await (await page.request.post('/api/administrators/invitations', {
      data: { email: 'protokoll-leser@example.invalid', roleIds: [role.roleId] },
    })).json() as { invitationToken: string }
    expect((await page.request.post('/api/administrators/invitations/accept', {
      data: { token: invitation.invitationToken, password: 'Strong!Password123' },
    })).status()).toBe(204)

    const context = await browser.newContext({ baseURL })
    try {
      const reader = await context.newPage()
      await reader.goto(`/?bereich=sitzungen&sitzung=${meeting.meetingId}`)
      await reader.getByLabel('E-Mail-Adresse').fill('protokoll-leser@example.invalid')
      await reader.getByLabel('Passwort').fill('Strong!Password123')
      await reader.getByRole('button', { name: 'Anmelden' }).click()
      await expect(reader.getByRole('heading', { name: 'Vorstandssitzung.' })).toBeVisible()
      await expect(reader.getByText('Veröffentlicht', { exact: true }).first()).toBeVisible()
      await expect(reader.getByText('Öffentlich', { exact: true }).first()).toBeVisible()
      const document = reader.getByRole('article', { name: 'Sitzungsprotokoll' })
      await expect(document).toContainText('Die Einladung wurde fristgerecht versandt.')
      await expect(document).toContainText('Dorffest 2027')
      await expect(document).toContainText('Das Fest findet am Sportplatz statt.')
      await expect(document).toContainText('Zuschuss in Höhe von 500 Euro')
      await expect(document).toContainText('Angenommen')
      await expect(document.getByText('Noch kein Eintrag.', { exact: true })).toHaveCount(1)
      await expect(reader.getByRole('textbox')).toHaveCount(0)
      await expect(reader.getByRole('button', { name: /Mitschreiben|Bearbeiten|Protokoll speichern|Sitzung speichern|entfernen/ })).toHaveCount(0)
      const pdfLink = reader.getByRole('link', { name: 'PDF herunterladen' })
      await expect(pdfLink).toBeVisible()
      const pdfResponse = await context.request.get(await pdfLink.getAttribute('href') ?? '')
      expect(pdfResponse.status()).toBe(200)
      expect(pdfResponse.headers()['content-type']).toContain('application/pdf')
      expect(pdfResponse.headers()['content-disposition']).toContain('attachment')

      await reader.getByRole('navigation', { name: 'Tagesordnung im Protokoll' })
        .getByRole('button', { name: /Beachvolleyball/ }).click()
      await expect(reader.locator('#meeting-section-' + agendaBody.agendaItems[1].agendaItemId)).toBeFocused()

      const forbiddenSave = await context.request.put(`/api/meetings/${meeting.meetingId}/minutes`, {
        data: {
          minutes: 'Unzulässige Änderung',
          items: agendaBody.agendaItems.map((item) => ({ agendaItemId: item.agendaItemId, minutes: 'Geändert' })),
          resolutions: [],
        },
      })
      expect(forbiddenSave.status()).toBe(403)
      const forbiddenUpdate = await context.request.patch(`/api/meetings/${meeting.meetingId}`, { data: { status: 'Archived' } })
      expect(forbiddenUpdate.status()).toBe(403)
      const unchanged = await (await page.request.get(`/api/meetings/${meeting.meetingId}`)).json() as { minutes: string; status: string }
      expect(unchanged.minutes).toBe('Die Einladung wurde fristgerecht versandt.')
      expect(unchanged.status).toBe('Published')

      await reader.getByText('Anlagen (1)', { exact: true }).click()
      const attachment = reader.getByRole('link', { name: 'kostenplan.txt' })
      await expect(attachment).toBeVisible()
      expect((await context.request.get(await attachment.getAttribute('href') ?? '')).status()).toBe(200)

      await reader.setViewportSize({ width: 320, height: 800 })
      await expect(reader.getByLabel('Tagesordnung', { exact: true })).toBeVisible()
      const overflow = await reader.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)
      expect(overflow).toBeLessThanOrEqual(0)

      await reader.getByRole('button', { name: 'Zur Sitzungsliste' }).click()
      await expect(reader.getByRole('heading', { name: 'Sitzungen & Protokolle.' })).toBeVisible()
      await expect(reader.getByRole('row', { name: /Vorstandssitzung/ }).getByRole('button', { name: 'Protokoll ansehen' })).toBeVisible()
    } finally {
      await context.close()
    }

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    const portalMeetings = ada.page.getByRole('region', { name: 'Sitzungen im Mitgliederbereich' })
    await expect(portalMeetings).toContainText('Vorstandssitzung')
    await expect(portalMeetings).toContainText('Das Fest findet am Sportplatz statt.')
    await expect(portalMeetings).toContainText('Die Einladung wurde fristgerecht versandt.')
    await ada.context.close()
  })
})
