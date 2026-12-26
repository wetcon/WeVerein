import { expect, test } from '../fixtures/test'
import { MembersListPage } from '../pages/MembersListPage'

test.describe('S8 Mitglieder gesammelt zum Zugang einladen', () => {
  /**
   * Deckt ab:
   * - AC 1, 3, 4, 5, 6, 7, 8, 9, 11, 13, 19, 20, 22, 28: Auswahl, Vorschau, Versand und abrufbares Ergebnis.
   */
  test('Gefilterte Auswahl wird nach Vorschau eingeladen und bleibt abrufbar', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByText('Filter', { exact: false }).first().click()
    await page.getByLabel('Zugang', { exact: true }).selectOption('WithoutActiveAccess')
    await page.locator('.member-filter-picker > summary').click()
    await expect(members.memberRow('Ada Lovelace')).toBeVisible()
    await expect(members.memberRow('Grace Hopper')).toBeVisible()
    await expect(members.memberRow('Analytical Engines GmbH')).toBeVisible()

    await page.getByRole('checkbox', { name: 'Ada Lovelace auswählen' }).check()
    await page.getByRole('checkbox', { name: 'Grace Hopper auswählen' }).check()
    await page.getByRole('checkbox', { name: 'Analytical Engines GmbH auswählen' }).check()
    await page.getByRole('button', { name: 'Einladen' }).click()

    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('2 Empfänger · 1 übersprungen')
    await expect(dialog).toContainText('Mitglied ist nicht aktiv')
    await expect(dialog).toContainText('bisheriger Link wird dadurch ungültig')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await expect(page.locator('.member-selection-bar')).toContainText('3 Mitglieder ausgewählt')

    await page.getByRole('button', { name: 'Einladen' }).click()
    await expect(dialog).toContainText('2 Empfänger · 1 übersprungen')
    await dialog.getByRole('button', { name: 'Einladungen senden (2)' }).click()

    await expect(dialog.getByText('Abgeschlossen', { exact: true })).toBeVisible({ timeout: 30_000 })
    await expect(dialog).toContainText('2 gesendet')
    await expect(dialog.getByText('Ada Lovelace')).toBeVisible()
    await expect(dialog.getByText('Grace Hopper')).toBeVisible()

    for (const email of ['ada@example.invalid', 'grace@example.invalid']) {
      const response = await page.request.get(`/api/testdata/member-invitation?email=${encodeURIComponent(email)}`)
      expect(response.ok()).toBeTruthy()
      expect((await response.json() as { token: string }).token).toBeTruthy()
    }

    await dialog.getByRole('button', { name: 'Schließen', exact: true }).click()
    await page.getByText('Einladungsläufe anzeigen').click()
    const runs = page.locator('.member-access-overview').filter({ hasText: 'Einladungsläufe anzeigen' })
    await expect(runs).toContainText('Abgeschlossen')
    await expect(runs).toContainText('2 gesendet')
    await expect(runs.getByRole('button', { name: 'Ergebnis anzeigen' }).first()).toBeVisible()

    await page.reload()
    await expect(page.getByRole('heading', { name: 'Mitglieder.' })).toBeVisible()
    await page.getByText('Einladungsläufe anzeigen').click()
    await expect(page.locator('.member-access-overview').filter({ hasText: 'Einladungsläufe anzeigen' }))
      .toContainText('2 gesendet')
  })

  /**
   * Deckt ab:
   * - AC 29 der Story S2 der Mitgliederaktionen: Einladen ist auch für alle gefilterten Mitglieder verfügbar.
   */
  test('Alle gefilterten Mitglieder können in die Vorschau übernommen werden', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    await page.getByText('Filter', { exact: false }).first().click()
    await page.getByLabel('Zugang', { exact: true }).selectOption('WithoutActiveAccess')
    await page.locator('.member-filter-picker > summary').click()
    await page.getByRole('button', { name: 'Alle 3 Mitglieder auswählen' }).click()
    await expect(page.locator('.member-selection-bar')).toContainText('3 Mitglieder ausgewählt')
    await expect(page.getByRole('button', { name: 'Einladen' })).toBeEnabled()
    await page.getByRole('button', { name: 'Einladen' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toContainText('2 Empfänger · 1 übersprungen')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
  })

  /**
   * Deckt ab:
   * - AC 29, 30, 31, 32: Ergebnisansicht mit fehlgeschlagenen Empfängern und bestätigter erneuter Versand.
   */
  test('Fehlgeschlagene Empfänger lassen sich nach Bestätigung gezielt erneut einladen', async ({ page }) => {
    const members = new MembersListPage(page)
    await members.signIn()
    const batchId = '00000000-0000-0000-0000-0000000000a1'
    const retryId = '00000000-0000-0000-0000-0000000000a2'
    let retryConfirmed = false
    const batchBase = {
      createdBy: '10000000-0000-0000-0000-000000000002',
      createdAt: '2026-12-25T10:00:00Z',
      startedAt: '2026-12-25T10:00:01Z',
      completedAt: '2026-12-25T10:00:02Z',
      retryOfMemberInvitationBatchId: null,
    }
    await page.route('**/api/member-access/invitation-batches**', async (route) => {
      const request = route.request()
      const path = new URL(request.url()).pathname
      if (request.method() === 'POST' && path === '/api/member-access/invitation-batches') {
        await route.fulfill({
          status: 202,
          contentType: 'application/json',
          body: JSON.stringify({
            ...batchBase,
            memberInvitationBatchId: batchId,
            status: 'Queued',
            completedAt: null,
            counts: { totalCount: 2, pendingCount: 2, sentCount: 0, failedCount: 0, skippedCount: 0 },
          }),
        })
        return
      }
      if (request.method() === 'POST' && path.endsWith(`/${batchId}/retry-failed`)) {
        retryConfirmed = (request.postDataJSON() as { confirmed?: boolean }).confirmed === true
        await route.fulfill({
          status: 202,
          contentType: 'application/json',
          body: JSON.stringify({
            ...batchBase,
            memberInvitationBatchId: retryId,
            status: 'Queued',
            completedAt: null,
            retryOfMemberInvitationBatchId: batchId,
            counts: { totalCount: 1, pendingCount: 1, sentCount: 0, failedCount: 0, skippedCount: 0 },
          }),
        })
        return
      }
      if (request.method() === 'GET' && path.endsWith(`/${batchId}`)) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            batch: {
              ...batchBase,
              memberInvitationBatchId: batchId,
              status: 'PartiallyFailed',
              counts: { totalCount: 2, pendingCount: 0, sentCount: 1, failedCount: 1, skippedCount: 0 },
            },
            items: [
              { memberId: '10000000-0000-0000-0000-000000000003', name: 'Ada Lovelace', email: 'ada@example.invalid', status: 'Sent', reason: null, errorMessage: null, processedAt: '2026-12-25T10:00:02Z' },
              { memberId: '10000000-0000-0000-0000-000000000009', name: 'Grace Hopper', email: 'grace@example.invalid', status: 'Failed', reason: null, errorMessage: 'Zustellung fehlgeschlagen', processedAt: '2026-12-25T10:00:02Z' },
            ],
          }),
        })
        return
      }
      if (request.method() === 'GET' && path.endsWith(`/${retryId}`)) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            batch: {
              ...batchBase,
              memberInvitationBatchId: retryId,
              status: 'Completed',
              retryOfMemberInvitationBatchId: batchId,
              counts: { totalCount: 1, pendingCount: 0, sentCount: 1, failedCount: 0, skippedCount: 0 },
            },
            items: [
              { memberId: '10000000-0000-0000-0000-000000000009', name: 'Grace Hopper', email: 'grace@example.invalid', status: 'Sent', reason: null, errorMessage: null, processedAt: '2026-12-25T10:00:04Z' },
            ],
          }),
        })
        return
      }
      await route.continue()
    })

    await page.getByRole('checkbox', { name: 'Ada Lovelace auswählen' }).check()
    await page.getByRole('checkbox', { name: 'Grace Hopper auswählen' }).check()
    await page.getByRole('button', { name: 'Einladen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('button', { name: 'Einladungen senden (2)' }).click()
    await expect(dialog.getByText('Teilweise fehlgeschlagen', { exact: true })).toBeVisible()
    await expect(dialog).toContainText('Zustellung fehlgeschlagen')

    await dialog.getByRole('button', { name: 'Fehlgeschlagene erneut einladen' }).click()
    await expect(dialog).toContainText('nur die 1 fehlgeschlagenen Empfänger')
    await dialog.getByRole('button', { name: 'Erneut senden (1)' }).click()
    await expect(dialog.getByText('Abgeschlossen', { exact: true })).toBeVisible()
    await expect(dialog).toContainText('1 gesendet')
    expect(retryConfirmed).toBeTruthy()
  })
})
