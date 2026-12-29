import { expect } from '@playwright/test'
import type { Locator, Page } from '@playwright/test'

/** Kapselt die Navigation zu Terminen und Sitzungen im Administrationsbereich. */
export class MeetingsAdminPage {
  constructor(private readonly page: Page) {}

  /** Öffnet die Terminliste über den Modulbereich in der Hauptnavigation. */
  async openEvents() {
    const nav = this.page.getByRole('navigation', { name: 'Hauptnavigation' })
    const module = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await module.getAttribute('aria-expanded') !== 'true') await module.click()
    await nav.getByRole('button', { name: 'Termine', exact: true }).click()
    await this.page.getByRole('heading', { name: 'Termine.' }).waitFor()
  }

  /** Öffnet die Sitzungsliste über den Modulbereich in der Hauptnavigation. */
  async openMeetings() {
    const nav = this.page.getByRole('navigation', { name: 'Hauptnavigation' })
    const module = nav.getByRole('button', { name: 'Termine, Sitzungen und Aufgaben', exact: true })
    if (await module.getAttribute('aria-expanded') !== 'true') await module.click()
    await nav.getByRole('button', { name: 'Sitzungen & Protokolle', exact: true }).click()
    await this.page.getByRole('heading', { name: 'Sitzungen & Protokolle.' }).waitFor()
  }

  /**
   * Prüft für ein Beginn-/Ende-Feldpaar, dass eine leere Endezeit auf die Beginnzeit plus
   * eine Stunde gesetzt wird und eine anschließend geänderte Endezeit erhalten bleibt.
   */
  async expectDefaultEndTime(start: Locator, end: Locator, startValue: string, expectedEnd: string) {
    await start.fill('2027-01-01T08:00')
    await expect(end).toHaveValue('2027-01-01T09:00')
    await end.fill('')
    await start.fill(startValue)
    await expect(end).toHaveValue(expectedEnd)
    await end.fill('2027-01-01T23:45')
    await start.fill(startValue)
    await expect(end).toHaveValue('2027-01-01T23:45')
  }
}
