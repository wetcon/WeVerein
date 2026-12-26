import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S2 Mitgliederaktionen auslösen', () => {
  /**
   * Deckt ab:
   * - AC 1: Vor einer Sammelaktion zeigt die Oberfläche die Anzahl der betroffenen Mitglieder an.
   * - AC 5 und 6: Zulässige Mitglieder werden verarbeitet und Fehlergründe angezeigt.
   * Nicht über die UI prüfbar: AC 8 und 9 (Audit-Einträge für Start und Ergebnis) → Backend-Test.
   */
  test('Bestätigte Austrittsauswahl zeigt Anzahl und Teilergebnisse', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('checkbox', { name: 'Ada Lovelace auswählen' }).check()
    await page.getByRole('checkbox', { name: 'Analytical Engines GmbH auswählen' }).check()
    await expect(page.getByRole('status')).toContainText('2 Mitglieder ausgewählt')

    await page.getByRole('button', { name: 'Austritt erfassen' }).click()
    await expect(page.getByRole('dialog')).toContainText('2 ausgewählten Mitgliedern')
    await page.getByLabel('Austrittsdatum').fill('2025-12-01')
    await page.getByRole('button', { name: 'Austritte bestätigen (2)' }).click()

    await expect(page.getByRole('main').getByRole('status')).toContainText('1 von 2 Austritten gespeichert.')
    await expect(page.getByRole('alert')).toContainText('Keine aktive Mitgliedschaft vorhanden.')
    await expect(members.memberRow('Ada Lovelace')).toContainText('Ausgetreten')
  })

  /**
   * Deckt ab:
   * - AC 1: Vor der Aktion zeigt die Oberfläche die Anzahl der betroffenen Mitglieder an.
   * - AC 12: Die Mitgliederliste bietet eine gemeinsame Löschaktion an.
   * - AC 13 und 14: Die Rückfrage zeigt Anzahl und Endgültigkeit; Abbrechen löscht keine Mitglieder.
   */
  test('Mitglieder lassen sich nach Rückfrage gemeinsam endgültig löschen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('checkbox', { name: 'Ada Lovelace auswählen' }).check()
    await page.getByRole('checkbox', { name: 'Analytical Engines GmbH auswählen' }).check()

    await page.getByRole('button', { name: 'Mitglieder löschen' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('2 ausgewählte Mitglieder')
    await expect(dialog).toContainText('können nicht wiederhergestellt werden')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()

    await page.getByRole('button', { name: 'Mitglieder löschen' }).click()
    await page.getByRole('button', { name: 'Bestätigen und löschen (2)' }).click()

    await expect(page.getByRole('main').getByRole('status')).toContainText('2 von 2 Mitgliedern wurden endgültig gelöscht.')
    await expect(members.memberRow('Ada Lovelace')).toHaveCount(0)
    await expect(members.memberRow('Analytical Engines GmbH')).toHaveCount(0)
  })

  /**
   * Deckt ab:
   * - AC 6: Die Oberfläche zeigt den Grund für ein fehlgeschlagenes Mitglied an.
   * - AC 7: Fehlgeschlagene Mitglieder bleiben nach dem Teilergebnis ausgewählt.
   */
  test('Teilergebnisse lassen fehlgeschlagene Mitglieder ausgewählt', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByRole('checkbox', { name: 'Ada Lovelace auswählen' }).check()
    await page.getByRole('checkbox', { name: 'Analytical Engines GmbH auswählen' }).check()
    await page.route('**/api/recycle-bin/Member/bulk', async (route) => {
      const request = route.request().postDataJSON() as { memberIds: string[] }
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          batchId: '00000000-0000-0000-0000-000000000001',
          totalCount: request.memberIds.length,
          successCount: 1,
          failedCount: 1,
          items: request.memberIds.map((memberId, index) => ({
            memberId,
            succeeded: index === 0,
            error: index === 0 ? null : 'Mitglied ist nicht verfügbar.',
          })),
        }),
      })
    })

    await page.getByRole('button', { name: 'Mitglieder löschen' }).click()
    await page.getByRole('button', { name: 'Bestätigen und löschen (2)' }).click()

    await expect(page.locator('.dt-success')).toContainText('1 von 2 Mitgliedern wurden endgültig gelöscht.')
    await expect(page.getByRole('main').getByRole('alert')).toContainText('Mitglied ist nicht verfügbar.')
    await expect(page.getByRole('checkbox', { name: 'Ada Lovelace auswählen' })).not.toBeChecked()
    await expect(page.getByRole('checkbox', { name: 'Analytical Engines GmbH auswählen' })).toBeChecked()
  })

  /**
   * Deckt ab:
   * - AC 5: Administrierende ohne Änderungsrecht sehen keine Sammelaktion.
   */
  test('Sammelaktionen sind ohne Schreibrecht nicht sichtbar', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn('reader@example.invalid')
    await expect(page.getByRole('button', { name: 'Austritt erfassen' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Mitglieder löschen' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Einladen' })).toHaveCount(0)
  })
})
