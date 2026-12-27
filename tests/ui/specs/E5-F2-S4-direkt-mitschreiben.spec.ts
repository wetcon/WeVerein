// Story: E5 Termine, Sitzungen und Abstimmungen/F2 Sitzungen und Protokolle/S4 Während der Sitzung direkt mitschreiben.md
// Gruppe „Direkt mitschreiben und gemeinsam speichern“: AK 3, 5, 6, 7, 8, 9, 10, 13, 14, 15, 17, 20, 21
import { expect, test } from '../fixtures/test'

/** Meldet die Administration an und öffnet die Mitgliederliste als Startpunkt. */
async function signInAdmin(page: import('@playwright/test').Page) {
  await page.goto('/?bereich=mitglieder')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
}

test.describe('S4 Während der Sitzung direkt mitschreiben', () => {
  /**
   * Deckt ab:
   * - AK 3 bis 10: Schreibfeld, Abschnittswechsel, Nächster TOP, Fertig, mehrere Beschlüsse.
   * - AK 13, 14, 15, 17: Feldfehler, Änderungshinweis, Speicheraktion und Bestätigung.
   * - AK 20, 21: Status bleibt erhalten und veröffentlichte Sitzung warnt.
   */
  test('Direkt mitschreiben und gemeinsam speichern', async ({ page }) => {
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
    const [firstId, secondId] = agendaBody.agendaItems.map((item) => item.agendaItemId)

    await page.goto(`/?bereich=sitzungen&sitzung=${meeting.meetingId}`)
    await expect(page.getByRole('heading', { name: 'Vorstandssitzung.' })).toBeVisible()
    const first = page.locator(`#meeting-section-${firstId}`)
    const second = page.locator(`#meeting-section-${secondId}`)
    const save = page.getByRole('button', { name: 'Protokoll speichern' })
    await expect(save).toBeDisabled()
    await expect(first.getByLabel('Protokolltext')).toBeFocused()
    await first.getByLabel('Protokolltext').fill('Das Dorffest findet im Juni statt.')
    await expect(page.getByText('Ungespeicherte Änderungen', { exact: true })).toBeVisible()
    await expect(save).toBeEnabled()

    await page.getByRole('navigation', { name: 'Tagesordnung im Protokoll' })
      .getByRole('button', { name: /Beachvolleyball/ }).click()
    await expect(second.getByLabel('Protokolltext')).toBeFocused()
    await second.getByLabel('Protokolltext').fill('Zwei Angebote einholen.')
    await expect(first.getByLabel('Protokolltext')).toHaveCount(0)
    await expect(second.getByText('Nächster TOP', { exact: true })).toHaveCount(0)
    await page.getByRole('list', { name: 'Tagesordnungspunkte' })
      .getByRole('button', { name: 'Beachvolleyball entfernen' }).click()
    await expect(page.getByRole('alert').filter({ hasText: 'ungespeicherte Eingaben' })).toBeVisible()
    await expect(second).toContainText('Beachvolleyball')

    await page.getByRole('navigation', { name: 'Tagesordnung im Protokoll' })
      .getByRole('button', { name: /Dorffest 2027/ }).click()
    await expect(first.getByLabel('Protokolltext')).toHaveValue('Das Dorffest findet im Juni statt.')
    await first.getByRole('button', { name: 'Beschluss erfassen' }).click()
    await first.getByLabel('Beschluss 1', { exact: true }).fill('Zuschuss von 500 Euro')
    await save.click()
    await expect(first.getByRole('alert')).toContainText('Bitte geben Sie ein Ergebnis ein.')
    await first.getByLabel('Ergebnis 1', { exact: true }).fill('Angenommen')
    await first.getByRole('button', { name: 'Beschluss erfassen' }).click()
    await first.getByLabel('Beschluss 2', { exact: true }).fill('Getränkestand übernehmen')
    await first.getByLabel('Ergebnis 2', { exact: true }).fill('Einstimmig')

    await page.getByRole('navigation', { name: 'Tagesordnung im Protokoll' })
      .getByRole('button', { name: /Beachvolleyball/ }).click()
    await second.getByRole('button', { name: 'Fertig', exact: true }).click()
    await expect(second.getByText('Zwei Angebote einholen.', { exact: true })).toBeVisible()
    await expect(page.getByText('Ungespeicherte Änderungen', { exact: true })).toBeVisible()
    await expect(second.getByLabel('Protokolltext')).toHaveCount(0)
    await save.click()
    await expect(page.getByRole('status').filter({ hasText: 'Das Protokoll wurde gespeichert.' })).toBeVisible()
    await expect(save).toBeDisabled()
    await expect(first).toContainText('Zuschuss von 500 Euro')
    await expect(first).toContainText('Getränkestand übernehmen')

    const persisted = await (await page.request.get(`/api/meetings/${meeting.meetingId}`)).json() as {
      status: string; minutes: string | null; agendaItems: { agendaItemId: string; minutes: string | null }[]; resolutions: { text: string; agendaItemId: string }[]
    }
    expect(persisted.status).toBe('Draft')
    expect(persisted.minutes).toBeNull()
    expect(persisted.agendaItems.find((item) => item.agendaItemId === firstId)?.minutes).toBe('Das Dorffest findet im Juni statt.')
    expect(persisted.agendaItems.find((item) => item.agendaItemId === secondId)?.minutes).toBe('Zwei Angebote einholen.')
    expect(persisted.resolutions).toHaveLength(2)
    expect(persisted.resolutions.every((resolution) => resolution.agendaItemId === firstId)).toBeTruthy()

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Vorstandssitzung.' })).toBeVisible()
    await expect(page.locator(`#meeting-section-${secondId}`)).toContainText('Zwei Angebote einholen.')

    const removeFirst = page.getByRole('list', { name: 'Tagesordnungspunkte' })
      .getByRole('button', { name: 'Dorffest 2027 entfernen' })
    await removeFirst.click()
    await expect(page.getByRole('alert').filter({ hasText: 'bereits dokumentiert' })).toBeVisible()

    await page.getByText('Status und Videomeeting', { exact: true }).click()
    await page.getByRole('combobox', { name: 'Status', exact: true }).selectOption('Published')
    await page.getByRole('button', { name: 'Sitzung speichern', exact: true }).click()
    await expect(page.getByText(/Änderungen sind nach dem Speichern für die freigegebene Zielgruppe sichtbar/)).toBeVisible()
  })
})
