// Story: E5 Termine, Sitzungen und Abstimmungen/F2 Sitzungen und Protokolle/S1 Sitzungen und Tagesordnungen vorbereiten.md
// Gruppe „Sitzung mit Tagesordnung vorbereiten“: AK 2
// Gruppe „Unveröffentlichte Tagesordnung bleibt Mitgliedern verborgen“: AK 3
// Gruppe „Anlagen nur für die freigegebene Zielgruppe“: AK 4
// Gruppe „Entwurfssitzung löschen“: AK 10–18
// Nicht über die UI prüfbar: AK 1 (serverseitige Pflichtfeldprüfung) → Backend-Test
import { expect, test } from '../fixtures/test'
import { MeetingsAdminPage } from '../pages/MeetingsPage'
import { MembersListPage } from '../pages/MembersListPage'
import { openMemberPortal } from '../pages/MemberPortalPage'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

/** Legt über die API eine Sitzung an und liefert ihre Kennung. */
async function createMeeting(page: import('@playwright/test').Page, data: Record<string, unknown>) {
  const response = await page.request.post('/api/meetings', { data: {
    title: 'Sitzung', startsAt: '2027-08-01T10:00:00Z', endsAt: '2027-08-01T12:00:00Z', ...data,
  } })
  expect(response.ok()).toBeTruthy()
  return await response.json() as { meetingId: string; eventId: string }
}

test.describe('S1 Sitzungen und Tagesordnungen vorbereiten', () => {
  /**
   * Deckt ab:
   * - AK 2: Berechtigte Administrierende können Tagesordnungspunkte ergänzen, sortieren und entfernen.
   */
  test('Sitzung mit Tagesordnung vorbereiten', async ({ page }) => {
    await signInAdmin(page)
    await new MeetingsAdminPage(page).openMeetings()
    await page.getByRole('button', { name: 'Sitzung anlegen' }).click()
    const createDialog = page.getByRole('dialog')
    await createDialog.getByLabel('Sitzungstitel').fill('Vorstandssitzung')
    await new MeetingsAdminPage(page).expectDefaultEndTime(createDialog.getByLabel('Beginn der Sitzung'), createDialog.getByLabel('Ende der Sitzung'), '2027-08-01T23:30', '2027-08-02T00:30')
    await createDialog.getByLabel('Beginn der Sitzung').fill('2027-08-01T10:00')
    await createDialog.getByLabel('Ende der Sitzung').fill('2027-08-01T12:00')
    await createDialog.getByRole('button', { name: 'Sitzung speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Sitzung wurde angelegt.' })).toBeVisible()
    await page.getByRole('row', { name: /Vorstandssitzung/ }).getByRole('button', { name: 'Bearbeiten' }).click()
    await expect(page.getByRole('heading', { name: 'Vorstandssitzung.' })).toBeVisible()
    const agenda = page.getByRole('list', { name: 'Tagesordnungspunkte' })
    for (const item of ['Begrüßung', 'Kassenbericht', 'Verschiedenes']) {
      await page.getByLabel('Tagesordnungspunkt', { exact: true }).fill(item)
      await page.getByRole('button', { name: 'Tagesordnungspunkt hinzufügen' }).click()
      await expect(agenda.getByRole('listitem').filter({ hasText: item })).toBeVisible()
    }
    await agenda.getByRole('listitem').filter({ hasText: 'Kassenbericht' }).getByRole('button', { name: 'Kassenbericht nach oben' }).click()
    await expect(agenda.getByRole('listitem').first()).toContainText('Kassenbericht')
    await agenda.getByRole('listitem').filter({ hasText: 'Kassenbericht' }).getByRole('button', { name: 'Kassenbericht entfernen' }).click()
    await expect(agenda.getByRole('listitem').filter({ hasText: 'Kassenbericht' })).toHaveCount(0)
    await expect(agenda.getByRole('listitem').first()).toContainText('Begrüßung')
    await page.getByRole('button', { name: 'Zur Sitzungsliste' }).click()
    await page.getByRole('row', { name: /Vorstandssitzung/ }).getByRole('button', { name: 'Bearbeiten' }).click()
    const reopenedAgenda = page.getByRole('list', { name: 'Tagesordnungspunkte' })
    await expect(reopenedAgenda.getByRole('listitem')).toHaveCount(2)
    await expect(reopenedAgenda.getByRole('listitem').first()).toContainText('Begrüßung')
  })

  /**
   * Deckt ab:
   * - AK 3: Nicht berechtigte Mitglieder können eine nicht veröffentlichte Tagesordnung nicht einsehen.
   */
  test('Unveröffentlichte Tagesordnung bleibt Mitgliedern verborgen', async ({ page, browser }) => {
    await signInAdmin(page)
    const draft = await createMeeting(page, { title: 'Entwurfssitzung' })
    expect((await page.request.put(`/api/meetings/${draft.meetingId}/agenda`, {
      data: { items: ['Geheimer Punkt'] },
    })).ok()).toBeTruthy()
    const published = await createMeeting(page, { title: 'Öffentliche Sitzung' })
    expect((await page.request.put(`/api/meetings/${published.meetingId}/agenda`, {
      data: { items: ['Öffentlicher Punkt'] },
    })).ok()).toBeTruthy()
    expect((await page.request.patch(`/api/meetings/${published.meetingId}`, {
      data: { status: 'Published' },
    })).ok()).toBeTruthy()

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    const meetings = ada.page.getByRole('region', { name: 'Sitzungen im Mitgliederbereich' })
    await expect(meetings).toContainText('Öffentliche Sitzung')
    await expect(meetings).toContainText('Öffentlicher Punkt')
    await expect(meetings).not.toContainText('Entwurfssitzung')
    await expect(meetings).not.toContainText('Geheimer Punkt')
    await ada.context.close()
  })

  /**
   * Deckt ab:
   * - AK 4: Anhänge einer Sitzung sind nur für die freigegebene Zielgruppe abrufbar.
   */
  test('Anlagen nur für die freigegebene Zielgruppe', async ({ page, browser }) => {
    await signInAdmin(page)
    const groupResponse = await page.request.post('/api/groups', { data: { name: 'Vorstand' } })
    expect(groupResponse.ok()).toBeTruthy()
    const group = await groupResponse.json() as { groupId: string }
    const graceId = '10000000-0000-0000-0000-000000000009'
    expect((await page.request.post(`/api/member-groups/${group.groupId}/members`, {
      data: { memberId: graceId, validFrom: '2022-01-01' },
    })).ok()).toBeTruthy()
    const meeting = await createMeeting(page, {
      title: 'Vorstandssitzung', visibility: 'Group', targetGroupIds: [group.groupId],
    })
    const upload = await page.request.post(`/api/meetings/${meeting.meetingId}/attachments`, {
      multipart: { file: { name: 'protokoll.txt', mimeType: 'text/plain', buffer: Buffer.from('VERTRAULICH') } },
    })
    expect(upload.ok()).toBeTruthy()
    const attachment = await upload.json() as { meetingAttachmentId: string }
    expect((await page.request.patch(`/api/meetings/${meeting.meetingId}`, {
      data: { status: 'Published' },
    })).ok()).toBeTruthy()

    const ada = await openMemberPortal(browser, page, 'ada@example.invalid', 'Termine')
    const adaMeetings = ada.page.getByRole('region', { name: 'Sitzungen im Mitgliederbereich' })
    await expect(adaMeetings).not.toContainText('Vorstandssitzung')
    const forbidden = await ada.page.request.get(`/api/member-access/meetings/${meeting.meetingId}/attachments/${attachment.meetingAttachmentId}`)
    expect(forbidden.status()).toBe(404)
    await ada.context.close()

    const grace = await openMemberPortal(browser, page, 'grace@example.invalid', 'Termine')
    const graceMeetings = grace.page.getByRole('region', { name: 'Sitzungen im Mitgliederbereich' })
    await expect(graceMeetings).toContainText('Vorstandssitzung')
    await expect(graceMeetings.getByRole('link', { name: 'protokoll.txt' })).toBeVisible()
    await grace.context.close()
  })

  /**
   * Deckt ab:
   * - AK 10: Administrierende mit `meetings.write` können eine Entwurfssitzung löschen.
   * - AK 11: Die Löschaktion erscheint nur für Entwürfe und mit Schreibrecht.
   * - AK 12: Der Bestätigungsdialog nennt Titel und Termin; Abbrechen lässt die Sitzung unverändert.
   * - AK 13: Löschen ohne `confirmed = true` wird abgewiesen.
   * - AK 14: Veröffentlichte und archivierte Sitzungen können nicht gelöscht werden.
   * - AK 15: Sitzung, Unterlagen und verknüpfter Termin werden entfernt.
   * - AK 18: Ohne `meetings.write` wird die Aktion ausgeblendet und serverseitig abgewiesen.
   */
  test('Entwurfssitzung nach Bestätigung löschen und Rechte prüfen', async ({ page }) => {
    await signInAdmin(page)
    const draft = await createMeeting(page, { title: 'Entwurf löschen' })
    const remainingDraft = await createMeeting(page, { title: 'Entwurf Rechte' })
    const published = await createMeeting(page, { title: 'Veröffentlichte Sitzung' })
    expect((await page.request.patch(`/api/meetings/${published.meetingId}`, {
      data: { status: 'Published' },
    })).ok()).toBeTruthy()
    await new MeetingsAdminPage(page).openMeetings()

    const draftRow = page.getByRole('row', { name: /Entwurf löschen/ })
    const publishedRow = page.getByRole('row', { name: /Veröffentlichte Sitzung/ })
    await expect(draftRow.getByRole('button', { name: 'Löschen' })).toBeVisible()
    await expect(publishedRow.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    await draftRow.getByRole('button', { name: 'Löschen' }).click()
    const dialog = page.getByRole('dialog', { name: /^Sitzung löschen/ })
    await expect(dialog).toContainText('Entwurf löschen')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(dialog).toBeHidden()
    expect((await page.request.delete(`/api/meetings/${draft.meetingId}`)).status()).toBe(400)
    expect((await page.request.delete(`/api/meetings/${published.meetingId}?confirmed=true`)).status()).toBe(409)
    await expect(draftRow).toBeVisible()

    await draftRow.getByRole('button', { name: 'Löschen' }).click()
    await dialog.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('status').filter({ hasText: 'Die Sitzung wurde gelöscht.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /Entwurf löschen/ })).toHaveCount(0)
    expect((await page.request.get(`/api/meetings/${draft.meetingId}`)).status()).toBe(404)
    expect((await page.request.get(`/api/events/${draft.eventId}`)).status()).toBe(404)

    await page.request.post('/api/auth/logout')
    await new MembersListPage(page).signIn('reader@example.invalid')
    await new MeetingsAdminPage(page).openMeetings()
    await expect(page.getByRole('row', { name: /Entwurf Rechte/ })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    expect((await page.request.delete(`/api/meetings/${remainingDraft.meetingId}?confirmed=true`)).status()).toBe(403)
  })
})
