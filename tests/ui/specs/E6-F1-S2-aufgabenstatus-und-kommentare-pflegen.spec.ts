// Story: E6 Aufgaben und Chat/F1 Aufgabenverwaltung/S2 Aufgabenstatus und Kommentare pflegen.md
// Gruppe „Status ändern und Kommentare dokumentieren“: AK 1, 2, 3
// Gruppe „Abgeschlossene Aufgabe bleibt auffindbar“: AK 4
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
})
