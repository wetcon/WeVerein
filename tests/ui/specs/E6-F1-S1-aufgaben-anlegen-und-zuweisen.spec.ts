// Story: E6 Aufgaben und Chat/F1 Aufgabenverwaltung/S1 Aufgaben anlegen und zuweisen.md
// Gruppe „Aufgabe mit Zuständigkeit und Fälligkeit anlegen“: AK 1, 2, 3
// Gruppe „Aufgabenliste filtern“: AK 5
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

test.describe('S1 Aufgaben anlegen und zuweisen', () => {
  /**
   * Deckt ab:
   * - AK 1: Das Backend verlangt `Task.Title`.
   * - AK 2: Jede zugewiesene Person gehört zur Organisation.
   * - AK 3: Eine Aufgabe kann ein `Task.DueAt`-Datum besitzen.
   */
  test('Aufgabe mit Zuständigkeit und Fälligkeit anlegen', async ({ page }) => {
    await openTasks(page)
    await page.getByRole('button', { name: 'Aufgabe anlegen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Titel').fill('Jahresbericht vorbereiten')
    await dialog.getByLabel('Beschreibung').fill('Zahlen abstimmen')
    await dialog.getByLabel('Fälligkeit').fill('2027-03-15')
    await dialog.getByRole('checkbox', { name: 'admin@example.invalid' }).check()
    await dialog.getByRole('button', { name: 'Aufgabe speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Aufgabe wurde gespeichert.' })).toBeVisible()
    const row = page.getByRole('row', { name: /Jahresbericht vorbereiten/ })
    await expect(row).toContainText('Offen')
    await expect(row).toContainText('15.03.2027')
    await expect(row).toContainText('admin@example.invalid')
  })

  /**
   * Deckt ab:
   * - AK 5: Die Aufgabenliste kann nach `Task.Status`, Zuständigkeit und Fälligkeit gefiltert werden.
   */
  test('Aufgabenliste nach Status, Zuständigkeit und Fälligkeit filtern', async ({ page }) => {
    await openTasks(page)
    await page.getByRole('button', { name: 'Aufgabe anlegen' }).click()
    let dialog = page.getByRole('dialog')
    await dialog.getByLabel('Titel').fill('Jahresbericht vorbereiten')
    await dialog.getByLabel('Fälligkeit').fill('2027-03-15')
    await dialog.getByRole('checkbox', { name: 'admin@example.invalid' }).check()
    await dialog.getByRole('button', { name: 'Aufgabe speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Aufgabe wurde gespeichert.' })).toBeVisible()

    await page.getByRole('button', { name: 'Aufgabe anlegen' }).click()
    dialog = page.getByRole('dialog')
    await dialog.getByLabel('Titel').fill('Archiv prüfen')
    await dialog.getByLabel('Status').selectOption('Done')
    await dialog.getByLabel('Fälligkeit').fill('2027-04-01')
    await dialog.getByRole('button', { name: 'Aufgabe speichern' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Die Aufgabe wurde gespeichert.' })).toBeVisible()

    const filter = page.getByLabel('Aufgabenfilter')
    await filter.getByLabel('Status').selectOption('Done')
    await expect(page.getByRole('row', { name: /Archiv prüfen/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Jahresbericht vorbereiten/ })).toHaveCount(0)

    await page.getByRole('button', { name: 'Filter zurücksetzen' }).click()
    await filter.getByLabel('Zuständigkeit').selectOption({ label: 'admin@example.invalid' })
    await expect(page.getByRole('row', { name: /Jahresbericht vorbereiten/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Archiv prüfen/ })).toHaveCount(0)

    await filter.getByLabel('Zuständigkeit').selectOption('unassigned')
    await expect(page.getByRole('row', { name: /Archiv prüfen/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Jahresbericht vorbereiten/ })).toHaveCount(0)

    await page.getByRole('button', { name: 'Filter zurücksetzen' }).click()
    await filter.getByLabel('Fällig von').fill('2027-03-01')
    await filter.getByLabel('Fällig bis').fill('2027-03-31')
    await expect(page.getByRole('row', { name: /Jahresbericht vorbereiten/ })).toBeVisible()
    await expect(page.getByRole('row', { name: /Archiv prüfen/ })).toHaveCount(0)
  })
})
