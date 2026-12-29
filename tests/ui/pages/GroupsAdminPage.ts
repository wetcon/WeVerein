import { expect } from '@playwright/test'
import type { Locator, Page } from '@playwright/test'

/**
 * Kapselt Helfer für die Gruppenverwaltung mit dem Kartenmodell.
 * Jede Gruppe erscheint als Karte (`.admin-group-card`) mit Drei-Punkte-Menü.
 */
export class GroupsAdminPage {
  constructor(private readonly page: Page) {}

  /** Liefert die Karte der Gruppe mit dem angegebenen Namen. */
  card(name: string | RegExp): Locator {
    return this.page.locator('.admin-group-card').filter({ hasText: name })
  }

  /** Öffnet das Drei-Punkte-Menü der Gruppe, damit Bearbeiten oder Löschen erreichbar sind. */
  async openActions(name: string) {
    const card = this.card(name)
    await card.getByLabel(`Weitere Aktionen für ${name}`).click()
    return card
  }
}

/** Prüft, dass die Gruppenübersicht eine Karte je Gruppe zeigt. */
export async function expectGroupCard(page: Page, name: string | RegExp) {
  await expect(page.locator('.admin-group-card').filter({ hasText: name })).toBeVisible()
}