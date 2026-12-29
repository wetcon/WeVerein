//
// Gruppe 1 „Fehlende Angaben sperren den Export und führen zum Mitglied" → AK 1, 14, 15, 16, 17, 18
// Gruppe 2 „Vollständige Meldung herunterladen" → AK 19, 20
// Nicht über die UI prüfbar: AK 2–13, 21–24 (Dateiinhalt, Auswahlregeln, Rechte und Protokoll) → Backend-Tests

import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

const adaId = '10000000-0000-0000-0000-000000000003'
const graceId = '10000000-0000-0000-0000-000000000009'

test.describe('S6 BLSV-Bestandserhebung exportieren', () => {
  /**
   * Deckt ab:
   * - AK 1: Die Mitgliederliste bietet mit Mitgliederleserecht die Aktion „BLSV-Bestandserhebung“ unabhängig von einer Auswahl an.
   * - AK 14: Der Dialog zeigt vor dem Download die Anzahl der gemeldeten Mitglieder.
   * - AK 15: Der Dialog zeigt vor dem Download die Anzahl der Zeilen in der Datei.
   * - AK 16: Der Dialog nennt aktive Gruppen ohne `Group.SportDivisionCode`.
   * - AK 17: Der Dialog nennt jedes Mitglied mit fehlenden Angaben und die fehlenden Angaben.
   * - AK 18: Aus der Liste der fehlenden Angaben lässt sich das jeweilige Mitgliederprofil öffnen.
   */
  test('Fehlende Angaben sperren den Export und führen zum Mitglied', async ({ page }) => {
    await new MembersListPage(page).signIn()
    expect((await page.request.post('/api/groups', { data: { name: 'Förderverein' } })).ok()).toBeTruthy()

    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'Verbände' }).click()
    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'BLSV', exact: true }).click()
    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'BLSV-Bestandserhebung', exact: true }).click()
    const dialog = page.getByRole('dialog', { name: 'BLSV-Bestandserhebung' })
    await expect(dialog.getByText('Mitglieder', { exact: true }).locator('..')).toContainText('2')
    await expect(dialog.getByText('Zeilen in der Datei', { exact: true }).locator('..')).toContainText('0')
    await expect(dialog.getByRole('region', { name: 'Gruppen ohne Spartenkennzeichen' })).toContainText('Förderverein')
    await expect(dialog.getByRole('listitem').filter({ hasText: 'Ada Lovelace' }))
      .toContainText('Es fehlt: Geschlecht, Gruppe mit Spartenkennzeichen')
    await expect(dialog.getByRole('button', { name: 'Excel-Datei herunterladen' })).toBeDisabled()

    await dialog.getByRole('button', { name: 'Ada Lovelace' }).click()
    await expect(page.getByRole('region', { name: 'Mitgliederprofil' })).toBeVisible()
    await expect(page.getByRole('heading', { name: /Ada Lovelace/ })).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 19: Sind alle Angaben vollständig, lädt „Excel-Datei herunterladen“ die Datei im Browser herunter.
   * - AK 20: Der Dateiname entspricht dem Format `blsv-bestandserhebung-{JJJJ-MM-TT}.xlsx`.
   */
  test('Vollständige Meldung herunterladen', async ({ page }) => {
    await new MembersListPage(page).signIn()
    const response = await page.request.post('/api/groups', { data: { name: 'Fußball', sportDivisionCode: '09' } })
    expect(response.ok()).toBeTruthy()
    const group = await response.json() as { groupId: string }
    for (const memberId of [adaId, graceId]) {
      expect((await page.request.patch(`/api/members/${memberId}`, { data: { gender: 'w' } })).ok()).toBeTruthy()
      expect((await page.request.post(`/api/member-groups/${group.groupId}/members`, {
        data: { memberId, validFrom: '2022-01-01' },
      })).ok()).toBeTruthy()
    }

    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'Verbände' }).click()
    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'BLSV', exact: true }).click()
    await page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('button', { name: 'BLSV-Bestandserhebung', exact: true }).click()
    const dialog = page.getByRole('dialog', { name: 'BLSV-Bestandserhebung' })
    const downloadPromise = page.waitForEvent('download')
    await dialog.getByRole('button', { name: 'Excel-Datei herunterladen' }).click()
    const download = await downloadPromise
    expect(download.suggestedFilename()).toMatch(/^blsv-bestandserhebung-\d{4}-\d{2}-\d{2}\.xlsx$/)
    await expect(dialog).toHaveCount(0)
  })
})
