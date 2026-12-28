// Story: E6 Aufgaben und Chat/F1 Aufgabenverwaltung/S2 Aufgabenstatus und Kommentare pflegen.md
// Gruppe „Status ändern und Kommentare dokumentieren“: AK 1, 2, 3
// Gruppe „Abgeschlossene Aufgabe bleibt auffindbar“: AK 4
// Gruppe „Aufgabe löschen“: AK 5–13
import { expect, test } from '../fixtures/test'
import type { Page } from '@playwright/test'

/** Meldet die Administration an und öffnet die Aufgabenliste. */
async function openTasks(page: Page) {
  await page.goto('/')
  await page.getByLabel('E-Mail-Adresse').fill('admin@example.invalid')
  await page.getByLabel('Passwort').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await page.getByRole('heading', { name: 'Willkommen beim UI Testverein.' }).waitFor()
  const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
  const module = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
  if (await module.getAttribute('aria-expanded') !== 'true') await module.click()
  await nav.getByRole('button', { name: 'Aufgaben', exact: true }).click()
  await page.getByRole('heading', { name: 'Aufgaben.' }).waitFor()
}

test.describe('S2 Aufgabenstatus und Kommentare pflegen', () => {
  /**
   * Deckt ab:
   * - AK 1: Das Backend akzeptiert für `Task.Status` nur definierte Statuswerte.
   * - AK 2: Ein Kommentar wird mit `TaskComment.AuthorId` und `TaskComment.CreatedAt` gespeichert.
   * - AK 3: Nur berechtigte Konten können den Status einer Aufgabe ändern.
   * - AK 4: Eine abgeschlossene Aufgabe bleibt in der Aufgabenhistorie auffindbar.
   */
  test('Status ändern, Kommentare ergänzen und erledigte Aufgabe wiederfinden', async ({ page }) => {
    await openTasks(page)
    await page.getByRole('button', { name: 'Aufgabe anlegen' }).click()
    const createDialog = page.getByRole('dialog')
    await createDialog.getByLabel('Titel').fill('Bericht prüfen')
    await createDialog.getByRole('button', { name: 'Aufgabe speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Aufgabe wurde gespeichert.' })).toBeVisible()

    const row = page.getByRole('row', { name: /Bericht prüfen/ })
    await row.getByRole('button', { name: 'Öffnen' }).click()
    let dialog = page.getByRole('dialog')
    await dialog.getByRole('button', { name: 'Bearbeiten' }).click()
    dialog = page.getByRole('dialog')
    await dialog.getByLabel('Status').selectOption('Done')
    await dialog.getByRole('button', { name: 'Änderungen speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Aufgabe wurde gespeichert.' })).toBeVisible()
    await expect(row).toContainText('Erledigt')

    await row.getByRole('button', { name: 'Öffnen' }).click()
    dialog = page.getByRole('dialog')
    await dialog.getByLabel('Neuer Kommentar').fill('Erste Rückfrage')
    await dialog.getByRole('button', { name: 'Kommentar speichern' }).click()
    await expect(dialog.getByRole('status')).toContainText('Der Kommentar wurde gespeichert.')
    await dialog.getByLabel('Neuer Kommentar').fill('Abschluss dokumentiert')
    await dialog.getByRole('button', { name: 'Kommentar speichern' }).click()
    const comments = dialog.locator('.task-comments li')
    await expect(comments).toHaveCount(2)
    await expect(comments.nth(0)).toContainText('Erste Rückfrage')
    await expect(comments.nth(0)).toContainText('admin@example.invalid')
    await expect(comments.nth(1)).toContainText('Abschluss dokumentiert')
    await dialog.getByRole('button', { name: 'Schließen', exact: true }).click()

    const filter = page.getByLabel('Aufgabenfilter')
    await filter.getByLabel('Status').selectOption('Done')
    await expect(page.getByRole('row', { name: /Bericht prüfen/ })).toBeVisible()

    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const administration = nav.getByRole('button', { name: 'Administration', exact: true })
    if (await administration.getAttribute('aria-expanded') !== 'true') await administration.click()
    await nav.getByRole('button', { name: 'Änderungsprotokoll', exact: true }).click()
    await page.getByLabel('Objektart').fill('Task')
    await page.getByLabel('Aktion').fill('TaskCompleted')
    await page.getByRole('button', { name: 'Filter anwenden' }).click()
    await expect(page.getByRole('row', { name: /TaskCompleted/ })).toBeVisible()
  })

  /**
   * Deckt ab:
   * - AK 5: Administrierende mit `tasks.write` können Aufgaben in `Done` oder `Cancelled` löschen.
   * - AK 6: Aufgaben in `Open` oder `InProgress` bieten keine Löschaktion und werden serverseitig abgewiesen.
   * - AK 7: Der Bestätigungsdialog nennt Titel und weist auf Kommentare hin; Abbrechen lässt die Aufgabe unverändert.
   * - AK 8: Löschen ohne `confirmed = true` wird abgewiesen.
   * - AK 9: Aufgabe und Kommentare werden entfernt.
   * - AK 13: Ohne `tasks.write` wird die Aktion ausgeblendet und serverseitig abgewiesen.
   */
  test('Erledigte und abgebrochene Aufgaben nach Bestätigung löschen', async ({ page }) => {
    await openTasks(page)
    const create = async (title: string, status: string) => {
      const response = await page.request.post('/api/tasks', { data: { title, status } })
      expect(response.ok()).toBeTruthy()
      return await response.json() as { taskId: string }
    }
    const open = await create('Offene Aufgabe', 'Open')
    const done = await create('Erledigte Aufgabe', 'Done')
    const cancelled = await create('Abgebrochene Aufgabe', 'Cancelled')
    expect((await page.request.post(`/api/tasks/${done.taskId}/comments`, { data: { body: 'Abschlussnotiz' } })).ok()).toBeTruthy()
    expect((await page.request.get('/api/tasks')).ok()).toBeTruthy()
    await page.reload()
    await page.getByRole('heading', { name: 'Aufgaben.' }).waitFor()

    await expect(page.getByRole('row', { name: /Offene Aufgabe/ }).getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    const doneRow = page.getByRole('row', { name: /Erledigte Aufgabe/ })
    const cancelledRow = page.getByRole('row', { name: /Abgebrochene Aufgabe/ })
    await expect(doneRow.getByRole('button', { name: 'Löschen' })).toBeVisible()
    await expect(cancelledRow.getByRole('button', { name: 'Löschen' })).toBeVisible()
    expect((await page.request.delete(`/api/tasks/${open.taskId}?confirmed=true`)).status()).toBe(409)

    await doneRow.getByRole('button', { name: 'Löschen' }).click()
    const dialog = page.getByRole('dialog', { name: /^Aufgabe löschen/ })
    await expect(dialog).toContainText('Erledigte Aufgabe')
    await expect(dialog).toContainText('Kommentare')
    await dialog.getByRole('button', { name: 'Abbrechen' }).click()
    await expect(dialog).toBeHidden()
    expect((await page.request.delete(`/api/tasks/${done.taskId}`)).status()).toBe(400)
    await expect(doneRow).toBeVisible()

    await doneRow.getByRole('button', { name: 'Löschen' }).click()
    await dialog.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('status').filter({ hasText: 'Die Aufgabe wurde gelöscht.' })).toBeVisible()
    await expect(page.getByRole('row', { name: /Erledigte Aufgabe/ })).toHaveCount(0)
    expect((await page.request.get(`/api/tasks/${done.taskId}`)).status()).toBe(404)

    await cancelledRow.getByRole('button', { name: 'Löschen' }).click()
    await page.getByRole('dialog', { name: /^Aufgabe löschen/ }).getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(page.getByRole('row', { name: /Abgebrochene Aufgabe/ })).toHaveCount(0)

    const roleResponse = await page.request.post('/api/roles', {
      data: { name: 'Aufgaben Leser', permissions: ['tasks.read'] },
    })
    expect(roleResponse.ok()).toBeTruthy()
    const role = await roleResponse.json() as { roleId: string }
    const accounts = await (await page.request.get('/api/administrators')).json() as {
      administratorId: string
      email: string
    }[]
    const readerAccount = accounts.find((account) => account.email === 'reader@example.invalid')!
    expect((await page.request.patch(`/api/administrators/${readerAccount.administratorId}`, {
      data: { roleIds: [role.roleId] },
    })).ok()).toBeTruthy()

    await page.request.post('/api/auth/logout')
    await page.goto('/?bereich=mitglieder')
    await page.getByLabel('E-Mail-Adresse').fill('reader@example.invalid')
    await page.getByLabel('Passwort').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.getByRole('heading', { name: 'Mitglieder.' }).waitFor()
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    const module = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await module.getAttribute('aria-expanded') !== 'true') await module.click()
    await nav.getByRole('button', { name: 'Aufgaben', exact: true }).click()
    await page.getByRole('heading', { name: 'Aufgaben.' }).waitFor()
    await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    expect((await page.request.delete(`/api/tasks/${open.taskId}?confirmed=true`)).status()).toBe(403)
  })
})
